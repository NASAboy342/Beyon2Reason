using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Building and unit production. A structure that is being built is a unit with a build progress below 1 (a "site"); it does
/// nothing until it is completed. Builders (units with build power) work on a site while they are within build range of it;
/// factories work on the front of their production queue. The work of one tick is "build power / build time × seconds" of progress
/// and costs that fraction of the metal and energy cost. When a team cannot pay, every worker of that team is slowed by the same
/// factor: the smaller of (metal in stock / metal asked for) and (energy in stock / energy asked for). Stock never goes negative.
/// </summary>
public sealed partial class SimulationWorld
{
    const int NoBuildTarget = -1;
    const int MaximumProductionQueueLength = 100;

    /// <summary>Progress this close to 1 counts as finished (floating point sums never hit 1 exactly).</summary>
    const float ProgressTolerance = 1e-5f;

    float[] _buildProgress = Array.Empty<float>();
    int[] _buildTarget = Array.Empty<int>();
    byte[] _isActiveBuilder = Array.Empty<byte>();
    byte[] _isActiveFactory = Array.Empty<byte>();
    float[] _productionProgress = Array.Empty<float>();
    int[] _metalSpotOfUnit = Array.Empty<int>();
    float[] _progressRequestOfUnit = Array.Empty<float>();

    bool[][] _canBuild = Array.Empty<bool[]>();
    readonly List<int> _activeBuilders = new();
    readonly List<int> _siteIndices = new();    // every building site that is not finished yet
    readonly List<int> _nanoTurrets = new();    // finished units that only help build (building, build power, nothing to build themselves)

    /// <summary>A nano turret looks for a site to help with this often (every this many ticks) while it is idle.</summary>
    const int TicksBetweenNanoTurretScans = 10;
    readonly List<int> _activeFactories = new();
    readonly List<int> _unitsAskingForProgress = new();
    readonly Dictionary<int, Queue<int>> _productionQueueOfFactory = new();
    readonly double[] _metalAskedForByTeam = new double[TeamSlotCount];
    readonly double[] _energyAskedForByTeam = new double[TeamSlotCount];
    readonly double[] _satisfactionOfTeam = new double[TeamSlotCount];

    void InitializeConstruction()
    {
        Array.Fill(_satisfactionOfTeam, 1.0); // nothing asked yet means nothing is missing
        _canBuild = new bool[_unitDefinitions.Length][];
        for (int builderTypeIndex = 0; builderTypeIndex < _unitDefinitions.Length; builderTypeIndex++)
        {
            _canBuild[builderTypeIndex] = new bool[_unitDefinitions.Length];
            foreach (string buildIdentifier in _unitDefinitions[builderTypeIndex].BuildList)
            {
                int targetTypeIndex = Array.FindIndex(_unitDefinitions,
                    unitDefinition => string.Equals(unitDefinition.Identifier, buildIdentifier, StringComparison.OrdinalIgnoreCase));
                _canBuild[builderTypeIndex][targetTypeIndex] = true;
            }
        }
    }

    void GrowConstructionArraysTo(int newCapacity)
    {
        Array.Resize(ref _buildProgress, newCapacity);
        Array.Resize(ref _buildTarget, newCapacity);
        Array.Resize(ref _isActiveBuilder, newCapacity);
        Array.Resize(ref _isActiveFactory, newCapacity);
        Array.Resize(ref _productionProgress, newCapacity);
        Array.Resize(ref _metalSpotOfUnit, newCapacity);
        Array.Resize(ref _progressRequestOfUnit, newCapacity);
    }

    void ResetConstructionState(int unitIndex)
    {
        _buildProgress[unitIndex] = 1f;
        _buildTarget[unitIndex] = NoBuildTarget;
        _isActiveBuilder[unitIndex] = 0;
        _isActiveFactory[unitIndex] = 0;
        _productionProgress[unitIndex] = 0f;
        _metalSpotOfUnit[unitIndex] = -1;
        _progressRequestOfUnit[unitIndex] = 0f;
    }

    public float GetBuildProgress(int unitIndex) => _buildProgress[unitIndex];

    /// <summary>The unit this builder is working on, or -1.</summary>
    public int GetBuildTarget(int unitIndex) => _buildTarget[unitIndex];

    public int GetProductionQueueLength(int factoryIndex) =>
        _productionQueueOfFactory.TryGetValue(factoryIndex, out var queue) ? queue.Count : 0;

    public float GetProductionProgress(int factoryIndex) => _productionProgress[factoryIndex];

    // ---- orders ----

    /// <summary>
    /// Places a structure and sends the builders to it. <paramref name="builderIndices"/> null means every unit; only completed
    /// units of one team (the first valid builder's team) that can build this type take part. An extractor snaps to a free metal spot.
    /// </summary>
    public OrderRejection TryIssueBuildOrder(
        IReadOnlyList<int>? builderIndices,
        int unitTypeIndex,
        float positionX,
        float positionY,
        out int siteUnitIndex)
    {
        siteUnitIndex = -1;
        if (unitTypeIndex < 0 || unitTypeIndex >= _unitDefinitions.Length)
            return OrderRejection.UnknownUnitType;
        if (!IsInsideWorld(positionX, positionY))
            return OrderRejection.OutsideWorld;

        var builders = CollectBuilders(builderIndices, builderIndex => _canBuild[_unitTypeIndex[builderIndex]][unitTypeIndex]
                                                                      && _unitDefinitions[_unitTypeIndex[builderIndex]].Kind != UnitKind.Factory);
        if (builders.Count == 0)
            return OrderRejection.NoBuilderCanDoIt;

        int metalSpotIndex = -1;
        if (_unitDefinitions[unitTypeIndex].MetalSpotMultiplier > 0)
        {
            metalSpotIndex = FindFreeMetalSpot(positionX, positionY);
            if (metalSpotIndex < 0)
                return OrderRejection.NotOnFreeMetalSpot;
            positionX = _gameRules!.MetalSpots[metalSpotIndex].PositionX;
            positionY = _gameRules.MetalSpots[metalSpotIndex].PositionY;
        }

        siteUnitIndex = AddUnitWithProgress(unitTypeIndex, _team[builders[0]], positionX, positionY, 0f);
        if (metalSpotIndex >= 0)
        {
            _metalSpotOccupant[metalSpotIndex] = siteUnitIndex; // reserved from now on, so nobody else builds there
            _metalSpotOfUnit[siteUnitIndex] = metalSpotIndex;
        }

        SendBuildersToTheSite(builders, siteUnitIndex);
        return OrderRejection.None;
    }

    /// <summary>Sends builders to help with a structure that is being built.</summary>
    public OrderRejection TryIssueAssistOrder(IReadOnlyList<int>? builderIndices, int targetUnitIndex)
    {
        if (!IsAlive(targetUnitIndex))
            return OrderRejection.UnitDoesNotExist;
        if (_buildProgress[targetUnitIndex] >= 1f)
            return OrderRejection.TargetIsNotUnderConstruction;

        int targetTeam = _team[targetUnitIndex];
        var builders = CollectBuilders(builderIndices, builderIndex => _team[builderIndex] == targetTeam
                                                                      && _unitDefinitions[_unitTypeIndex[builderIndex]].Kind != UnitKind.Factory);
        if (builders.Count == 0)
            return OrderRejection.NoBuilderCanDoIt;

        SendBuildersToTheSite(builders, targetUnitIndex);
        return OrderRejection.None;
    }

    /// <summary>Adds units of one type to the end of a factory's queue.</summary>
    public OrderRejection TryEnqueueProduction(int factoryIndex, int unitTypeIndex, int count)
    {
        if (!IsAlive(factoryIndex))
            return OrderRejection.UnitDoesNotExist;
        if (_unitDefinitions.Length == 0 || _unitDefinitions[_unitTypeIndex[factoryIndex]].Kind != UnitKind.Factory || _buildProgress[factoryIndex] < 1f)
            return OrderRejection.NotAFactory;
        if (unitTypeIndex < 0 || unitTypeIndex >= _unitDefinitions.Length)
            return OrderRejection.UnknownUnitType;
        if (!_canBuild[_unitTypeIndex[factoryIndex]][unitTypeIndex])
            return OrderRejection.FactoryCannotBuildThat;
        if (count < 1)
            return OrderRejection.InvalidCount;

        if (!_productionQueueOfFactory.TryGetValue(factoryIndex, out var queue))
        {
            queue = new Queue<int>();
            _productionQueueOfFactory[factoryIndex] = queue;
        }
        if (queue.Count + count > MaximumProductionQueueLength)
            return OrderRejection.QueueIsFull;

        for (int repeat = 0; repeat < count; repeat++)
            queue.Enqueue(unitTypeIndex);

        if (_isActiveFactory[factoryIndex] == 0)
        {
            _isActiveFactory[factoryIndex] = 1;
            _activeFactories.Add(factoryIndex);
        }
        return OrderRejection.None;
    }

    bool IsInsideWorld(float positionX, float positionY) =>
        positionX >= 0 && positionX < Width && positionY >= 0 && positionY < Height;

    /// <summary>The completed units (all units when the list is null) that are eligible, and belong to the team of the first of them.</summary>
    List<int> CollectBuilders(IReadOnlyList<int>? builderIndices, Func<int, bool> isEligible)
    {
        var builders = new List<int>();
        int team = -1;

        void ConsiderUnit(int unitIndex)
        {
            if (!IsAlive(unitIndex) || _buildProgress[unitIndex] < 1f)
                return;
            if (_unitDefinitions[_unitTypeIndex[unitIndex]].BuildPower <= 0 || !isEligible(unitIndex))
                return;
            if (team >= 0 && _team[unitIndex] != team)
                return;

            team = _team[unitIndex];
            builders.Add(unitIndex);
        }

        if (builderIndices is null)
        {
            for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
                ConsiderUnit(unitIndex);
        }
        else
        {
            foreach (int unitIndex in builderIndices)
                ConsiderUnit(unitIndex);
        }
        return builders;
    }

    /// <summary>Mobile builders walk to the site (the flow field of M1); every builder works on it once it is within build range.</summary>
    void SendBuildersToTheSite(List<int> builders, int siteUnitIndex)
    {
        IssueMoveOrder(builders, _positionX[siteUnitIndex], _positionY[siteUnitIndex]);
        foreach (int builderIndex in builders)
        {
            _buildTarget[builderIndex] = siteUnitIndex;
            if (_isActiveBuilder[builderIndex] == 0)
            {
                _isActiveBuilder[builderIndex] = 1;
                _activeBuilders.Add(builderIndex);
            }
        }
    }

    // ---- the work of one tick ----

    void AdvanceConstruction(double secondsInThisTick)
    {
        if (_nanoTurrets.Count > 0 && _siteIndices.Count > 0 && TickNumber % TicksBetweenNanoTurretScans == 0)
            SendIdleNanoTurretsToSites();

        _unitsAskingForProgress.Clear();
        AskForProgressOfBuilders(secondsInThisTick);
        AskForProgressOfFactories(secondsInThisTick);
        if (_unitsAskingForProgress.Count == 0)
            return;

        WorkOutWhatEachTeamCanPay();
        GrantProgress();
    }

    void AskForProgressOfBuilders(double secondsInThisTick)
    {
        int keptCount = 0;
        for (int position = 0; position < _activeBuilders.Count; position++)
        {
            int builderIndex = _activeBuilders[position];
            int siteIndex = _buildTarget[builderIndex];
            bool hasWork = _isAlive[builderIndex] != 0 && IsAlive(siteIndex) && _buildProgress[siteIndex] < 1f;
            if (!hasWork)
            {
                _buildTarget[builderIndex] = NoBuildTarget;
                _isActiveBuilder[builderIndex] = 0;
                continue;
            }

            _activeBuilders[keptCount++] = builderIndex;
            if (!IsWithinBuildRange(builderIndex, siteIndex))
                continue;

            double progressPerSecond = _unitDefinitions[_unitTypeIndex[builderIndex]].BuildPower / _unitDefinitions[_unitTypeIndex[siteIndex]].BuildTime;
            AskForProgress(siteIndex, (float)(progressPerSecond * secondsInThisTick));
        }
        _activeBuilders.RemoveRange(keptCount, _activeBuilders.Count - keptCount);
    }

    void AskForProgressOfFactories(double secondsInThisTick)
    {
        int keptCount = 0;
        for (int position = 0; position < _activeFactories.Count; position++)
        {
            int factoryIndex = _activeFactories[position];
            if (_isAlive[factoryIndex] == 0 || !_productionQueueOfFactory.TryGetValue(factoryIndex, out var queue) || queue.Count == 0)
            {
                _isActiveFactory[factoryIndex] = 0;
                continue;
            }

            _activeFactories[keptCount++] = factoryIndex;
            double progressPerSecond = _unitDefinitions[_unitTypeIndex[factoryIndex]].BuildPower / _unitDefinitions[queue.Peek()].BuildTime;
            AskForProgress(factoryIndex, (float)(progressPerSecond * secondsInThisTick));
        }
        _activeFactories.RemoveRange(keptCount, _activeFactories.Count - keptCount);
    }

    void AskForProgress(int unitIndex, float progress)
    {
        // A site and a factory are different units, so "unitIndex" is either a site being built or a factory producing, never both.
        if (_progressRequestOfUnit[unitIndex] == 0f)
            _unitsAskingForProgress.Add(unitIndex);
        _progressRequestOfUnit[unitIndex] += progress;
    }

    /// <summary>
    /// A nano turret that has nothing to do helps the nearest site of its own team within its build range (plus the site's radius).
    /// Nobody has to order it: that is what a nano turret is for. It stays on the site until it is finished (or destroyed).
    /// </summary>
    void SendIdleNanoTurretsToSites()
    {
        foreach (int turretIndex in _nanoTurrets)
        {
            int currentTarget = _buildTarget[turretIndex];
            if (currentTarget >= 0 && IsAlive(currentTarget) && _buildProgress[currentTarget] < 1f)
                continue;

            int nearestSite = FindNearestSiteInReach(turretIndex);
            if (nearestSite < 0)
                continue;

            _buildTarget[turretIndex] = nearestSite;
            if (_isActiveBuilder[turretIndex] == 0)
            {
                _isActiveBuilder[turretIndex] = 1;
                _activeBuilders.Add(turretIndex);
            }
        }
    }

    int FindNearestSiteInReach(int builderIndex)
    {
        int nearestSite = -1;
        float nearestSquaredDistance = float.MaxValue;
        foreach (int siteIndex in _siteIndices)
        {
            if (_team[siteIndex] != _team[builderIndex] || !IsWithinBuildRange(builderIndex, siteIndex))
                continue;

            float offsetX = _positionX[builderIndex] - _positionX[siteIndex];
            float offsetY = _positionY[builderIndex] - _positionY[siteIndex];
            float squaredDistance = offsetX * offsetX + offsetY * offsetY;
            if (squaredDistance < nearestSquaredDistance)
            {
                nearestSquaredDistance = squaredDistance;
                nearestSite = siteIndex;
            }
        }
        return nearestSite;
    }

    /// <summary>The unit type being made and how much of it is still missing, for a site or for the front of a factory's queue.</summary>
    UnitDefinition GetWorkItem(int unitIndex, out float missingProgress)
    {
        if (_buildProgress[unitIndex] < 1f)
        {
            missingProgress = 1f - _buildProgress[unitIndex];
            return _unitDefinitions[_unitTypeIndex[unitIndex]];
        }

        missingProgress = 1f - _productionProgress[unitIndex];
        return _unitDefinitions[_productionQueueOfFactory[unitIndex].Peek()];
    }

    void WorkOutWhatEachTeamCanPay()
    {
        Array.Clear(_metalAskedForByTeam);
        Array.Clear(_energyAskedForByTeam);

        foreach (int unitIndex in _unitsAskingForProgress)
        {
            var workItem = GetWorkItem(unitIndex, out float missingProgress);
            float progress = Math.Min(_progressRequestOfUnit[unitIndex], missingProgress); // several builders may ask for more than is left
            _progressRequestOfUnit[unitIndex] = progress;

            int team = _team[unitIndex];
            _metalAskedForByTeam[team] += progress * workItem.MetalCost;
            _energyAskedForByTeam[team] += progress * workItem.EnergyCost;
        }

        for (int team = 0; team < TeamSlotCount; team++)
        {
            double metalSatisfaction = _metalAskedForByTeam[team] <= 0 ? 1 : Math.Min(1, _metalStock[team] / _metalAskedForByTeam[team]);
            double energySatisfaction = _energyAskedForByTeam[team] <= 0 ? 1 : Math.Min(1, _energyStock[team] / _energyAskedForByTeam[team]);
            _satisfactionOfTeam[team] = Math.Min(metalSatisfaction, energySatisfaction);
        }
    }

    void GrantProgress()
    {
        // Finished units are created while this loop runs, which may reallocate the per-unit arrays: always read them through the fields.
        for (int position = 0; position < _unitsAskingForProgress.Count; position++)
        {
            int unitIndex = _unitsAskingForProgress[position];
            var workItem = GetWorkItem(unitIndex, out float missingProgress);
            int team = _team[unitIndex];

            float grantedProgress = (float)(_progressRequestOfUnit[unitIndex] * _satisfactionOfTeam[team]);
            bool finishes = grantedProgress >= missingProgress - ProgressTolerance;
            if (finishes)
                grantedProgress = missingProgress;

            _metalStock[team] = Math.Max(0, _metalStock[team] - grantedProgress * workItem.MetalCost);
            _energyStock[team] = Math.Max(0, _energyStock[team] - grantedProgress * workItem.EnergyCost);
            _progressRequestOfUnit[unitIndex] = 0f;

            bool isSite = _buildProgress[unitIndex] < 1f;
            if (isSite)
            {
                _buildProgress[unitIndex] = finishes ? 1f : _buildProgress[unitIndex] + grantedProgress;
                if (finishes)
                {
                    _siteCount--;
                    _siteIndices.Remove(unitIndex);
                    RegisterCompletedUnit(unitIndex);
                }
            }
            else
            {
                _productionProgress[unitIndex] = finishes ? 0f : _productionProgress[unitIndex] + grantedProgress;
                if (finishes)
                    SpawnProducedUnit(unitIndex);
            }
        }
    }

    /// <summary>The factory's first queued unit is finished: it appears just below the factory (rally points are a stub).</summary>
    void SpawnProducedUnit(int factoryIndex)
    {
        int unitTypeIndex = _productionQueueOfFactory[factoryIndex].Dequeue();
        float factoryRadius = _unitDefinitions[_unitTypeIndex[factoryIndex]].Radius;
        float unitRadius = _unitDefinitions[unitTypeIndex].Radius;

        float spawnX = Math.Clamp(_positionX[factoryIndex], 0f, Width - 0.01f);
        float spawnY = Math.Clamp(_positionY[factoryIndex] + factoryRadius + unitRadius + 4f, 0f, Height - 0.01f);
        AddUnitWithProgress(unitTypeIndex, _team[factoryIndex], spawnX, spawnY, 1f);
    }

    bool IsWithinBuildRange(int builderIndex, int siteIndex)
    {
        float reach = _unitDefinitions[_unitTypeIndex[builderIndex]].BuildRange + _unitDefinitions[_unitTypeIndex[siteIndex]].Radius;
        float offsetX = _positionX[builderIndex] - _positionX[siteIndex];
        float offsetY = _positionY[builderIndex] - _positionY[siteIndex];
        return offsetX * offsetX + offsetY * offsetY <= reach * reach;
    }
}
