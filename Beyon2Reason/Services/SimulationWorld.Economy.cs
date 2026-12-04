using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// The economy of the <see cref="SimulationWorld"/>: for each team (256 slots) a metal and an energy stock, the storage that caps them,
/// and the income of the completed units. Income is registered when a unit is completed (not recomputed every tick), so a tick
/// costs one pass over the teams plus the construction work. Stock and rates are doubles, the per-unit data stays single precision.
/// Everything here runs serially on the tick thread, so it is deterministic whatever the degree of parallelism.
/// Without game rules the storage is unlimited; without a unit definition catalog there is no economy at all.
/// </summary>
public sealed partial class SimulationWorld
{
    public const int TeamSlotCount = 256;

    /// <summary>An extractor snaps to a free metal spot at most this far from where it was placed.</summary>
    const float MetalSpotSnapDistance = 48f;

    UnitDefinition[] _unitDefinitions = Array.Empty<UnitDefinition>();
    GameRules? _gameRules;
    int[] _metalSpotOccupant = Array.Empty<int>();

    readonly double[] _metalStock = new double[TeamSlotCount];
    readonly double[] _energyStock = new double[TeamSlotCount];
    readonly double[] _metalStorage = new double[TeamSlotCount];
    readonly double[] _energyStorage = new double[TeamSlotCount];
    readonly double[] _metalIncomePerSecond = new double[TeamSlotCount];
    readonly double[] _energyIncomePerSecond = new double[TeamSlotCount];
    readonly double[] _energyUpkeepPerSecond = new double[TeamSlotCount];
    readonly bool[] _teamHasEconomy = new bool[TeamSlotCount];
    readonly List<int>?[] _convertersOfTeam = new List<int>?[TeamSlotCount];

    void InitializeEconomy(IUnitDefinitionCatalog? unitDefinitionCatalog, GameRules? gameRules)
    {
        _unitDefinitions = unitDefinitionCatalog?.UnitDefinitions.ToArray() ?? Array.Empty<UnitDefinition>();
        _gameRules = gameRules;
        _metalSpotOccupant = new int[gameRules?.MetalSpots.Count ?? 0];
        Array.Fill(_metalSpotOccupant, -1);

        double baseMetalStorage = gameRules?.BaseStorage.Metal ?? double.PositiveInfinity;
        double baseEnergyStorage = gameRules?.BaseStorage.Energy ?? double.PositiveInfinity;
        Array.Fill(_metalStorage, baseMetalStorage);
        Array.Fill(_energyStorage, baseEnergyStorage);

        InitializeConstruction();
    }

    // ---- reading the economy ----

    public double GetMetalStock(int team) => _metalStock[team];
    public double GetEnergyStock(int team) => _energyStock[team];
    public double GetMetalStorage(int team) => _metalStorage[team];
    public double GetEnergyStorage(int team) => _energyStorage[team];

    /// <summary>Metal made per second by the completed units of the team (without the converters).</summary>
    public double GetMetalIncomePerSecond(int team) => _metalIncomePerSecond[team];

    /// <summary>Energy made per second, before the upkeep is taken off.</summary>
    public double GetEnergyIncomePerSecond(int team) => _energyIncomePerSecond[team];

    public double GetEnergyUpkeepPerSecond(int team) => _energyUpkeepPerSecond[team];

    /// <summary>The numbers of teams 0 to teamCount - 1, for the economy readout of the UI.</summary>
    public TeamEconomyReport[] GetTeamEconomyReports(int teamCount)
    {
        var reports = new TeamEconomyReport[Math.Clamp(teamCount, 0, TeamSlotCount)];
        for (int team = 0; team < reports.Length; team++)
        {
            reports[team] = new TeamEconomyReport(
                team,
                _metalStock[team],
                _energyStock[team],
                _metalStorage[team],
                _energyStorage[team],
                _metalIncomePerSecond[team],
                _energyIncomePerSecond[team],
                _energyUpkeepPerSecond[team],
                _killCountOfTeam[team],
                _dominanceOfTeam[team],
                _respawnIsPendingOfTeam[team] ? Math.Max(0, _respawnSecondsLeftOfTeam[team]) : 0,
                _metalSpotsHeldOfTeam[team]);
        }
        return reports;
    }

    /// <summary>Sets the stock of a team (used when a game starts). The stock is cut to the storage at the end of the next tick.</summary>
    public void SetResources(int team, double metal, double energy)
    {
        if (team < 0 || team >= TeamSlotCount)
            throw new ArgumentException($"The team must be between 0 and {TeamSlotCount - 1}.", nameof(team));
        if (!(metal >= 0) || !(energy >= 0))
            throw new ArgumentException("Resources cannot be negative.", nameof(metal));

        _metalStock[team] = metal;
        _energyStock[team] = energy;
        _teamHasEconomy[team] = true;
    }

    /// <summary>
    /// Spawns the Commander of every team at its start position and gives the teams their starting resources.
    /// Call it once, between ticks. Needs the unit definitions and the game rules.
    /// </summary>
    public void StartGame()
    {
        if (_gameRules is null || _unitDefinitions.Length == 0)
            throw new InvalidOperationException("Starting a game needs the unit definitions and the game rules.");

        int commanderTypeIndex = Array.FindIndex(_unitDefinitions, unitDefinition => unitDefinition.Kind == UnitKind.Commander);
        foreach (var teamStart in _gameRules.TeamStarts)
        {
            SetResources(teamStart.TeamIndex, _gameRules.StartingResources.Metal, _gameRules.StartingResources.Energy);
            AddUnit(commanderTypeIndex, teamStart.TeamIndex, teamStart.PositionX, teamStart.PositionY);
        }
    }

    // ---- registering finished units ----

    /// <summary>A unit has been completed: from now on its income, upkeep and storage count for its team.</summary>
    void RegisterCompletedUnit(int unitIndex)
    {
        var unitDefinition = _unitDefinitions[_unitTypeIndex[unitIndex]];
        int team = _team[unitIndex];
        _teamHasEconomy[team] = true;

        _metalIncomePerSecond[team] += unitDefinition.MetalIncomePerSecond;
        _energyIncomePerSecond[team] += unitDefinition.EnergyIncomePerSecond;
        _energyUpkeepPerSecond[team] += unitDefinition.EnergyUpkeepPerSecond;
        _metalStorage[team] += unitDefinition.MetalStorage;
        _energyStorage[team] += unitDefinition.EnergyStorage;

        if (unitDefinition.MetalSpotMultiplier > 0)
            RegisterExtractor(unitIndex, unitDefinition, team);

        if (unitDefinition.ConvertsEnergyToMetal is not null)
            (_convertersOfTeam[team] ??= new List<int>()).Add(unitIndex);

        if (IsNanoTurret(unitDefinition))
            _nanoTurrets.Add(unitIndex);
    }

    /// <summary>A building that cannot build anything itself but has build power: it helps whatever is being built around it.</summary>
    static bool IsNanoTurret(UnitDefinition unitDefinition) =>
        unitDefinition.Kind == UnitKind.Building && unitDefinition.BuildPower > 0 && unitDefinition.BuildList.Count == 0;

    /// <summary>The opposite of <see cref="RegisterCompletedUnit"/>, for a unit that died: its income, upkeep and storage no longer count.</summary>
    void UnregisterCompletedUnit(int unitIndex)
    {
        var unitDefinition = _unitDefinitions[_unitTypeIndex[unitIndex]];
        int team = _team[unitIndex];

        _metalIncomePerSecond[team] -= unitDefinition.MetalIncomePerSecond;
        _energyIncomePerSecond[team] -= unitDefinition.EnergyIncomePerSecond;
        _energyUpkeepPerSecond[team] -= unitDefinition.EnergyUpkeepPerSecond;
        _metalStorage[team] -= unitDefinition.MetalStorage;
        _energyStorage[team] -= unitDefinition.EnergyStorage;

        int metalSpotIndex = _metalSpotOfUnit[unitIndex];
        if (unitDefinition.MetalSpotMultiplier > 0 && metalSpotIndex >= 0)
        {
            _metalIncomePerSecond[team] -= _gameRules!.MetalSpots[metalSpotIndex].MetalPerSecond * unitDefinition.MetalSpotMultiplier;
            _metalSpotsHeldOfTeam[team]--;
        }

        _convertersOfTeam[team]?.Remove(unitIndex);
        if (IsNanoTurret(unitDefinition))
            _nanoTurrets.Remove(unitIndex);
        FreeMetalSpotOf(unitIndex);
    }

    /// <summary>The metal spot reserved or used by this unit becomes free again.</summary>
    void FreeMetalSpotOf(int unitIndex)
    {
        int metalSpotIndex = _metalSpotOfUnit[unitIndex];
        if (metalSpotIndex < 0)
            return;

        _metalSpotOccupant[metalSpotIndex] = -1;
        _metalSpotOfUnit[unitIndex] = -1;
    }

    /// <summary>An extractor produces what its metal spot gives times its multiplier. One that is not on a free metal spot produces nothing.</summary>
    void RegisterExtractor(int unitIndex, UnitDefinition unitDefinition, int team)
    {
        int metalSpotIndex = _metalSpotOfUnit[unitIndex];
        if (metalSpotIndex < 0)
        {
            metalSpotIndex = FindFreeMetalSpot(_positionX[unitIndex], _positionY[unitIndex]);
            if (metalSpotIndex < 0)
                return;
            _metalSpotOccupant[metalSpotIndex] = unitIndex;
            _metalSpotOfUnit[unitIndex] = metalSpotIndex;
        }
        _metalIncomePerSecond[team] += _gameRules!.MetalSpots[metalSpotIndex].MetalPerSecond * unitDefinition.MetalSpotMultiplier;
        _metalSpotsHeldOfTeam[team]++;
    }

    /// <summary>The metal spot without an extractor (or reserved site) that is nearest to a point, however far away. False when every spot is taken.</summary>
    public bool TryFindNearestFreeMetalSpot(float positionX, float positionY, out float spotX, out float spotY)
    {
        spotX = spotY = 0f;
        float bestSquaredDistance = float.MaxValue;
        bool found = false;
        for (int metalSpotIndex = 0; metalSpotIndex < _metalSpotOccupant.Length; metalSpotIndex++)
        {
            if (_metalSpotOccupant[metalSpotIndex] >= 0)
                continue;

            var metalSpot = _gameRules!.MetalSpots[metalSpotIndex];
            float offsetX = metalSpot.PositionX - positionX;
            float offsetY = metalSpot.PositionY - positionY;
            float squaredDistance = offsetX * offsetX + offsetY * offsetY;
            if (squaredDistance < bestSquaredDistance)
            {
                bestSquaredDistance = squaredDistance;
                spotX = metalSpot.PositionX;
                spotY = metalSpot.PositionY;
                found = true;
            }
        }
        return found;
    }

    /// <summary>The nearest metal spot without an extractor (or a reserved site) within the snap distance, or -1.</summary>
    int FindFreeMetalSpot(float positionX, float positionY)
    {
        int bestMetalSpotIndex = -1;
        float bestSquaredDistance = MetalSpotSnapDistance * MetalSpotSnapDistance;

        for (int metalSpotIndex = 0; metalSpotIndex < _metalSpotOccupant.Length; metalSpotIndex++)
        {
            if (_metalSpotOccupant[metalSpotIndex] >= 0)
                continue;

            var metalSpot = _gameRules!.MetalSpots[metalSpotIndex];
            float offsetX = metalSpot.PositionX - positionX;
            float offsetY = metalSpot.PositionY - positionY;
            float squaredDistance = offsetX * offsetX + offsetY * offsetY;
            if (squaredDistance <= bestSquaredDistance)
            {
                bestSquaredDistance = squaredDistance;
                bestMetalSpotIndex = metalSpotIndex;
            }
        }
        return bestMetalSpotIndex;
    }

    // ---- the tick ----

    /// <summary>Runs after the units moved: income comes in, builders and factories spend, converters use what is left, storage caps the stock.</summary>
    void AdvanceEconomyAndConstruction(float secondsPerTick)
    {
        if (_unitDefinitions.Length == 0)
            return;

        double secondsInThisTick = secondsPerTick;
        AddIncomeOfOneTick(secondsInThisTick);
        AdvanceConstruction(secondsInThisTick);
        RunConverters(secondsInThisTick);
        CutStockToStorage();
    }

    void AddIncomeOfOneTick(double secondsInThisTick)
    {
        for (int team = 0; team < TeamSlotCount; team++)
        {
            if (!_teamHasEconomy[team])
                continue;

            _metalStock[team] += _metalIncomePerSecond[team] * secondsInThisTick;

            // Upkeep that the income cannot pay drains the stock down to zero. Extractors do not shut down yet (a stub).
            double netEnergy = (_energyIncomePerSecond[team] - _energyUpkeepPerSecond[team]) * secondsInThisTick;
            _energyStock[team] = Math.Max(0, _energyStock[team] + netEnergy);
        }
    }

    /// <summary>
    /// A converter runs for the whole tick or not at all: it needs a full tick of energy in the stock. Because it runs after
    /// construction, builders get the energy first and the converters use what is left (a design choice, a stub for a threshold setting).
    /// </summary>
    void RunConverters(double secondsInThisTick)
    {
        for (int team = 0; team < TeamSlotCount; team++)
        {
            var converters = _convertersOfTeam[team];
            if (converters is null)
                continue;

            foreach (int converterIndex in converters)
            {
                var conversion = _unitDefinitions[_unitTypeIndex[converterIndex]].ConvertsEnergyToMetal!;
                double energyNeeded = conversion.EnergyPerSecond * secondsInThisTick;
                if (_energyStock[team] < energyNeeded)
                    continue;

                _energyStock[team] -= energyNeeded;
                _metalStock[team] += conversion.MetalPerSecond * secondsInThisTick;
            }
        }
    }

    /// <summary>What does not fit in the storage is lost (sharing it with allies is a stub).</summary>
    void CutStockToStorage()
    {
        for (int team = 0; team < TeamSlotCount; team++)
        {
            if (!_teamHasEconomy[team])
                continue;

            _metalStock[team] = Math.Min(_metalStock[team], _metalStorage[team]);
            _energyStock[team] = Math.Min(_energyStock[team], _energyStorage[team]);
        }
    }
}
