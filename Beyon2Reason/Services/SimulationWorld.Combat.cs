using System.Diagnostics;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Combat of the <see cref="SimulationWorld"/>, switched on with the combatEnabled constructor argument.
/// Each tick (after movement and construction):
///   1. every few ticks a coarse grid of the living units is rebuilt;
///   2. in parallel, every armed unit counts down its reload and, staggered over 10 ticks, looks for the nearest enemy in range
///      (it only writes its own target, so the result does not depend on the threads);
///   3. serially, in unit index order, units that are reloaded and have a target fire a projectile;
///   4. serially, projectiles fly towards their target's current position and hit, which applies the damage;
///   5. units at 0 health die, in index order: their economy is unregistered, their slot is freed for reuse, and a wreck remains.
/// A unit has one weapon (the first one of its type; more are a stub). All teams are enemies of each other. There is no friendly fire.
/// Units do not chase: they only shoot what comes within range (attack orders are a stub). A dead Commander is just a dead unit
/// for now: respawn, bounty and Dominance come with milestone M5.
/// </summary>
public sealed partial class SimulationWorld
{
    const float TargetGridCellSize = 64f;
    const int TicksBetweenTargetGridRebuilds = 5;
    const int TicksBetweenTargetScans = 10;
    const int NoTarget = -1;
    const int MaximumWreckCount = 10_000;

    /// <summary>A projectile may fly this many times the time it needs for the weapon's range, then it is gone.</summary>
    const float ProjectileLifetimeFactor = 3f;

    struct Projectile
    {
        public float PositionX;
        public float PositionY;
        public float AimX;
        public float AimY;
        public float Damage;
        public float SplashRadius;
        public float Speed;
        public int TargetUnit;
        public int TargetGeneration;
        public int TicksLeft;
        public byte Team;
        public ushort ShooterTypeIndex;
    }

    bool _combatEnabled;
    SpatialGrid? _targetGrid;
    Action<int> _acquireTargetsOfOneChunk = _ => { };

    byte[] _isAlive = Array.Empty<byte>();
    byte[] _isDying = Array.Empty<byte>();
    float[] _health = Array.Empty<float>();
    float[] _weaponCooldownSeconds = Array.Empty<float>();
    int[] _targetUnit = Array.Empty<int>();
    int[] _targetGeneration = Array.Empty<int>();
    int[] _generation = Array.Empty<int>();
    byte[] _killerTeamOfUnit = Array.Empty<byte>();

    int _deadUnitCount;
    int _siteCount;
    readonly Stack<int> _freeSlots = new();
    readonly List<int> _unitsDyingThisTick = new();
    readonly int[] _killCountOfTeam = new int[TeamSlotCount];

    bool[] _typeHasWeapon = Array.Empty<bool>();
    float[] _weaponDamageOfType = Array.Empty<float>();
    float[] _weaponRangeOfType = Array.Empty<float>();
    float[] _weaponReloadSecondsOfType = Array.Empty<float>();
    float[] _weaponSplashRadiusOfType = Array.Empty<float>();
    float[] _weaponProjectileSpeedOfType = Array.Empty<float>();
    float[] _radiusOfType = Array.Empty<float>();
    float[] _maximumHealthOfType = Array.Empty<float>();
    float _largestUnitRadius;

    Projectile[] _projectiles = new Projectile[256];
    int _projectileCount;

    /// <summary>
    /// The most projectiles in the air at once. A shot that would be one more is not fired (its reload still counts), so a huge
    /// battle cannot grow this list, and the serial projectile pass, without limit.
    /// </summary>
    public int MaximumProjectileCount { get; set; } = 200_000;

    /// <summary>How many shots were dropped because of <see cref="MaximumProjectileCount"/>.</summary>
    public long DroppedShotCount { get; private set; }

    float _wreckMetalFraction;
    readonly float[] _wreckPositionX = new float[MaximumWreckCount];
    readonly float[] _wreckPositionY = new float[MaximumWreckCount];
    readonly float[] _wreckMetal = new float[MaximumWreckCount];
    int _wreckCount;
    int _wreckCursor;

    void InitializeCombat(bool combatEnabled)
    {
        _combatEnabled = combatEnabled;

        int typeCount = _unitDefinitions.Length;
        _typeHasWeapon = new bool[typeCount];
        _weaponDamageOfType = new float[typeCount];
        _weaponRangeOfType = new float[typeCount];
        _weaponReloadSecondsOfType = new float[typeCount];
        _weaponSplashRadiusOfType = new float[typeCount];
        _weaponProjectileSpeedOfType = new float[typeCount];
        _radiusOfType = new float[typeCount];
        _maximumHealthOfType = new float[typeCount];

        for (int typeIndex = 0; typeIndex < typeCount; typeIndex++)
        {
            var unitDefinition = _unitDefinitions[typeIndex];
            _radiusOfType[typeIndex] = unitDefinition.Radius;
            _maximumHealthOfType[typeIndex] = unitDefinition.Health;
            _largestUnitRadius = Math.Max(_largestUnitRadius, unitDefinition.Radius);
            if (unitDefinition.Weapons.Count == 0)
                continue;

            var weapon = unitDefinition.Weapons[0]; // one weapon per unit for now
            _typeHasWeapon[typeIndex] = true;
            _weaponDamageOfType[typeIndex] = weapon.Damage;
            _weaponRangeOfType[typeIndex] = weapon.Range;
            _weaponReloadSecondsOfType[typeIndex] = weapon.ReloadSeconds;
            _weaponSplashRadiusOfType[typeIndex] = weapon.SplashRadius;
            _weaponProjectileSpeedOfType[typeIndex] = weapon.ProjectileSpeed;
        }

        _wreckMetalFraction = _gameRules?.WreckMetalFraction ?? 0f;
        if (combatEnabled)
        {
            _targetGrid = new SpatialGrid(Width, Height, TargetGridCellSize);
            _acquireTargetsOfOneChunk = AcquireTargetsInChunk;
        }
    }

    void GrowCombatArraysTo(int newCapacity)
    {
        Array.Resize(ref _isAlive, newCapacity);
        Array.Resize(ref _isDying, newCapacity);
        Array.Resize(ref _health, newCapacity);
        Array.Resize(ref _weaponCooldownSeconds, newCapacity);
        Array.Resize(ref _targetUnit, newCapacity);
        Array.Resize(ref _targetGeneration, newCapacity);
        Array.Resize(ref _generation, newCapacity);
        Array.Resize(ref _killerTeamOfUnit, newCapacity);
    }

    /// <summary>Makes the slot a fresh living unit of its current type (the generation is kept, it only grows when a unit dies).</summary>
    void ResetCombatState(int unitIndex)
    {
        _isAlive[unitIndex] = 1;
        _isDying[unitIndex] = 0;
        _health[unitIndex] = _unitDefinitions.Length > 0 ? _unitDefinitions[_unitTypeIndex[unitIndex]].Health : 1f;
        _weaponCooldownSeconds[unitIndex] = 0f;
        _targetUnit[unitIndex] = NoTarget;
        _targetGeneration[unitIndex] = 0;
    }

    // ---- reading the combat state ----

    public bool IsAlive(int unitIndex) => unitIndex >= 0 && unitIndex < UnitCount && _isAlive[unitIndex] != 0;
    public float GetHealth(int unitIndex) => _health[unitIndex];

    /// <summary>Grows by one each time a unit dies in this slot, so an old reference to the slot can be told from the new unit.</summary>
    public int GetGeneration(int unitIndex) => _generation[unitIndex];

    public int GetTargetUnit(int unitIndex) => _targetUnit[unitIndex];
    public int GetKillCount(int team) => _killCountOfTeam[team];
    public int DeadUnitCount => _deadUnitCount;
    public int ProjectileCount => _projectileCount;
    public int WreckCount => _wreckCount;
    public float GetWreckPositionX(int wreckIndex) => _wreckPositionX[wreckIndex];
    public float GetWreckPositionY(int wreckIndex) => _wreckPositionY[wreckIndex];
    public float GetWreckMetal(int wreckIndex) => _wreckMetal[wreckIndex];

    // ---- the tick ----

    void AdvanceCombat(float secondsPerTick)
    {
        if (!_combatEnabled)
            return;

        var timings = Timings;
        long mark = timings is null ? 0 : Stopwatch.GetTimestamp();

        if (TickNumber % TicksBetweenTargetGridRebuilds == 0)
            _targetGrid!.Build(_positionX, _positionY, UnitCount, _deadUnitCount > 0 ? _isAlive : null, _team);
        if (timings is not null) timings.TargetGridBuild += TakeMark(ref mark);

        int chunkCount = (UnitCount + UnitsPerChunk - 1) / UnitsPerChunk;
        Parallel.For(0, chunkCount, _parallelOptions, _acquireTargetsOfOneChunk);
        if (timings is not null) timings.TargetSearch += TakeMark(ref mark);
        FireWeapons();
        if (timings is not null) timings.Firing += TakeMark(ref mark);
        AdvanceProjectiles(secondsPerTick);
        if (timings is not null) timings.Projectiles += TakeMark(ref mark);
        KillTheUnitsAtZeroHealth();
        if (timings is not null) timings.Deaths += TakeMark(ref mark);
    }

    /// <summary>Parallel pass: reload countdown and target search. Only the unit's own entries are written.</summary>
    void AcquireTargetsInChunk(int chunkIndex)
    {
        // Tried and dropped: walking this pass in the cell order of the coarse grid (like the separation pass) did not make it faster
        // (35.5 ms either way at 200 000 units on one thread: the cost is the scan itself, not cache misses), and units born since the last
        // grid rebuild were skipped. Plain index order it is.
        int firstUnitIndex = chunkIndex * UnitsPerChunk;
        int endUnitIndex = Math.Min(UnitCount, firstUnitIndex + UnitsPerChunk);
        float secondsPerTick = _secondsPerTick;
        uint tickNumber = (uint)TickNumber;

        for (int unitIndex = firstUnitIndex; unitIndex < endUnitIndex; unitIndex++)
        {
            if (_isAlive[unitIndex] == 0 || _buildProgress[unitIndex] < 1f)
                continue;
            int typeIndex = _unitTypeIndex[unitIndex];
            if (!_typeHasWeapon[typeIndex])
                continue;

            if (_weaponCooldownSeconds[unitIndex] > 0f)
                _weaponCooldownSeconds[unitIndex] -= secondsPerTick;

            float range = _weaponRangeOfType[typeIndex];
            if (_targetUnit[unitIndex] != NoTarget && !IsValidTarget(unitIndex, _targetUnit[unitIndex], range))
                _targetUnit[unitIndex] = NoTarget;

            bool isTimeToLookForATarget = (tickNumber + (uint)unitIndex) % TicksBetweenTargetScans == 0;
            if (_targetUnit[unitIndex] == NoTarget && isTimeToLookForATarget)
            {
                int nearestEnemyIndex = FindNearestEnemy(unitIndex, range);
                if (nearestEnemyIndex != NoTarget)
                {
                    _targetUnit[unitIndex] = nearestEnemyIndex;
                    _targetGeneration[unitIndex] = _generation[nearestEnemyIndex];
                }
            }
        }
    }

    /// <summary>The target is still the same unit (generation), alive, and within range.</summary>
    bool IsValidTarget(int unitIndex, int targetIndex, float range)
    {
        if (targetIndex >= UnitCount || _isAlive[targetIndex] == 0 || _generation[targetIndex] != _targetGeneration[unitIndex])
            return false;

        float offsetX = _positionX[targetIndex] - _positionX[unitIndex];
        float offsetY = _positionY[targetIndex] - _positionY[unitIndex];
        return offsetX * offsetX + offsetY * offsetY <= range * range;
    }

    /// <summary>
    /// The nearest living unit of another team within range (ties go to the lower index), searched ring by ring around the unit's cell
    /// of the coarse grid. The search stops as soon as no cell of the next ring can hold anything nearer than what was found.
    /// </summary>
    int FindNearestEnemy(int unitIndex, float range)
    {
        var grid = _targetGrid!;
        float ownPositionX = _positionX[unitIndex];
        float ownPositionY = _positionY[unitIndex];
        byte ownTeam = _team[unitIndex];

        int ownCellIndex = grid.CellIndexAt(ownPositionX, ownPositionY);
        int ownColumn = ownCellIndex % grid.ColumnCount;
        int ownRow = ownCellIndex / grid.ColumnCount;
        int largestRing = (int)(range / grid.CellSize) + 1;

        float bestSquaredDistance = range * range;
        int bestUnitIndex = NoTarget;
        var sortedTeam = grid.SortedTeam;
        var sortedPositionX = grid.SortedPositionX;
        var sortedPositionY = grid.SortedPositionY;
        var unitIndices = grid.UnitIndicesSortedByCell;

        for (int ring = 0; ring <= largestRing; ring++)
        {
            int firstRow = Math.Max(ownRow - ring, 0);
            int lastRow = Math.Min(ownRow + ring, grid.RowCount - 1);
            for (int row = firstRow; row <= lastRow; row++)
            {
                // The top and bottom rows of the ring are walked completely, the rows in between only at their two ends.
                bool isEdgeRow = row == ownRow - ring || row == ownRow + ring;
                int columnStep = isEdgeRow ? 1 : 2 * ring;
                for (int column = ownColumn - ring; column <= ownColumn + ring; column += columnStep)
                {
                    if (column < 0 || column >= grid.ColumnCount)
                        continue;

                    int cellIndex = row * grid.ColumnCount + column;
                    for (int sortedIndex = grid.CellStartOffsets[cellIndex]; sortedIndex < grid.CellStartOffsets[cellIndex + 1]; sortedIndex++)
                    {
                        // The cheap tests use the sorted copies (position and team as of the last grid build, read in a row);
                        // only a unit that would become the new best is looked at in the per-unit arrays.
                        if (sortedTeam[sortedIndex] == ownTeam)
                            continue;

                        float offsetX = sortedPositionX[sortedIndex] - ownPositionX;
                        float offsetY = sortedPositionY[sortedIndex] - ownPositionY;
                        float squaredDistance = offsetX * offsetX + offsetY * offsetY;
                        if (squaredDistance > bestSquaredDistance)
                            continue;

                        int otherUnitIndex = unitIndices[sortedIndex];
                        if (bestUnitIndex != NoTarget && squaredDistance == bestSquaredDistance && otherUnitIndex > bestUnitIndex)
                            continue;
                        if (otherUnitIndex >= UnitCount || _isAlive[otherUnitIndex] == 0 || _team[otherUnitIndex] == ownTeam)
                            continue; // dead (or the slot was reused) since the grid was built

                        bestSquaredDistance = squaredDistance;
                        bestUnitIndex = otherUnitIndex;
                    }
                }
            }

            float distanceReachedSoFar = ring * grid.CellSize;
            if (bestUnitIndex != NoTarget && bestSquaredDistance <= distanceReachedSoFar * distanceReachedSoFar)
                break;
        }
        return bestUnitIndex;
    }

    /// <summary>Serial, in unit index order, so the projectiles are always created in the same order.</summary>
    void FireWeapons()
    {
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            if (_isAlive[unitIndex] == 0 || _buildProgress[unitIndex] < 1f)
                continue;
            int typeIndex = _unitTypeIndex[unitIndex];
            if (!_typeHasWeapon[typeIndex] || _weaponCooldownSeconds[unitIndex] > 0f || _targetUnit[unitIndex] == NoTarget)
                continue;

            if (!IsValidTarget(unitIndex, _targetUnit[unitIndex], _weaponRangeOfType[typeIndex]))
            {
                _targetUnit[unitIndex] = NoTarget;
                continue;
            }

            SpawnProjectile(unitIndex, typeIndex);
            _weaponCooldownSeconds[unitIndex] = _weaponReloadSecondsOfType[typeIndex];
        }
    }

    void SpawnProjectile(int shooterIndex, int typeIndex)
    {
        if (_projectileCount >= MaximumProjectileCount)
        {
            DroppedShotCount++;
            return;
        }
        if (_projectileCount == _projectiles.Length)
            Array.Resize(ref _projectiles, _projectiles.Length * 2);

        int targetIndex = _targetUnit[shooterIndex];
        float speed = _weaponProjectileSpeedOfType[typeIndex];
        float flightSecondsForTheFullRange = _weaponRangeOfType[typeIndex] / speed;

        _projectiles[_projectileCount++] = new Projectile
        {
            PositionX = _positionX[shooterIndex],
            PositionY = _positionY[shooterIndex],
            AimX = _positionX[targetIndex],
            AimY = _positionY[targetIndex],
            Damage = _weaponDamageOfType[typeIndex],
            SplashRadius = _weaponSplashRadiusOfType[typeIndex],
            Speed = speed,
            TargetUnit = targetIndex,
            TargetGeneration = _generation[targetIndex],
            TicksLeft = (int)MathF.Ceiling(flightSecondsForTheFullRange * ProjectileLifetimeFactor / _secondsPerTick) + 2,
            Team = _team[shooterIndex],
            ShooterTypeIndex = _unitTypeIndex[shooterIndex],
        };
        RecordMuzzleFlash(shooterIndex, targetIndex);
    }

    /// <summary>
    /// Projectiles home on the target's current position. One that reaches it (within one step plus the target's radius) hits.
    /// When the target died on the way, the projectile flies on to where it was last seen and explodes there.
    /// </summary>
    void AdvanceProjectiles(float secondsPerTick)
    {
        int keptCount = 0;
        for (int projectileIndex = 0; projectileIndex < _projectileCount; projectileIndex++)
        {
            var projectile = _projectiles[projectileIndex];
            bool targetIsAlive = IsAlive(projectile.TargetUnit) && _generation[projectile.TargetUnit] == projectile.TargetGeneration;
            if (targetIsAlive)
            {
                projectile.AimX = _positionX[projectile.TargetUnit];
                projectile.AimY = _positionY[projectile.TargetUnit];
            }

            float offsetX = projectile.AimX - projectile.PositionX;
            float offsetY = projectile.AimY - projectile.PositionY;
            float distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
            float step = projectile.Speed * secondsPerTick;
            float reach = step + (targetIsAlive ? _radiusOfType[_unitTypeIndex[projectile.TargetUnit]] : 0f);

            if (distance <= reach)
            {
                HitAt(projectile, targetIsAlive);
                continue;
            }

            projectile.PositionX += offsetX / distance * step;
            projectile.PositionY += offsetY / distance * step;
            projectile.TicksLeft--;
            if (projectile.TicksLeft > 0)
                _projectiles[keptCount++] = projectile;
        }
        _projectileCount = keptCount;
    }

    void HitAt(Projectile projectile, bool targetIsAlive)
    {
        RecordImpact(projectile);
        if (projectile.SplashRadius <= 0f)
        {
            if (targetIsAlive)
                DamageUnit(projectile.TargetUnit, projectile.Damage, projectile.Team);
            return;
        }

        DamageEveryEnemyAround(projectile);
    }

    /// <summary>Full damage to every unit of another team whose edge is within the splash radius of the impact point (no falloff: a stub).</summary>
    void DamageEveryEnemyAround(Projectile projectile)
    {
        int impactCellIndex = _spatialGrid.CellIndexAt(projectile.AimX, projectile.AimY);
        int impactColumn = impactCellIndex % _spatialGrid.ColumnCount;
        int impactRow = impactCellIndex / _spatialGrid.ColumnCount;
        int cellsAround = (int)((projectile.SplashRadius + _largestUnitRadius) / _spatialGrid.CellSize) + 1;

        for (int row = Math.Max(impactRow - cellsAround, 0); row <= Math.Min(impactRow + cellsAround, _spatialGrid.RowCount - 1); row++)
        {
            for (int column = Math.Max(impactColumn - cellsAround, 0); column <= Math.Min(impactColumn + cellsAround, _spatialGrid.ColumnCount - 1); column++)
            {
                int cellIndex = row * _spatialGrid.ColumnCount + column;
                for (int sortedIndex = _spatialGrid.CellStartOffsets[cellIndex]; sortedIndex < _spatialGrid.CellStartOffsets[cellIndex + 1]; sortedIndex++)
                {
                    int unitIndex = _spatialGrid.UnitIndicesSortedByCell[sortedIndex];
                    if (unitIndex >= UnitCount || _isAlive[unitIndex] == 0 || _team[unitIndex] == projectile.Team)
                        continue;

                    float offsetX = _positionX[unitIndex] - projectile.AimX;
                    float offsetY = _positionY[unitIndex] - projectile.AimY;
                    float reach = projectile.SplashRadius + _radiusOfType[_unitTypeIndex[unitIndex]];
                    if (offsetX * offsetX + offsetY * offsetY <= reach * reach)
                        DamageUnit(unitIndex, projectile.Damage, projectile.Team);
                }
            }
        }
    }

    void DamageUnit(int unitIndex, float damage, byte attackerTeam)
    {
        _health[unitIndex] -= damage;
        if (_health[unitIndex] > 0f || _isDying[unitIndex] != 0)
            return;

        // The first projectile to bring it to zero gets the kill; the unit really dies at the end of the tick.
        _isDying[unitIndex] = 1;
        _killerTeamOfUnit[unitIndex] = attackerTeam;
        _unitsDyingThisTick.Add(unitIndex);
    }

    void KillTheUnitsAtZeroHealth()
    {
        if (_unitsDyingThisTick.Count == 0)
            return;

        _unitsDyingThisTick.Sort(); // ascending index, whatever order the damage came in
        foreach (int unitIndex in _unitsDyingThisTick)
            KillUnit(unitIndex);
        _unitsDyingThisTick.Clear();
    }

    void KillUnit(int unitIndex)
    {
        var unitDefinition = _unitDefinitions[_unitTypeIndex[unitIndex]];
        bool wasCompleted = _buildProgress[unitIndex] >= 1f;

        OnUnitKilled(unitIndex, _killerTeamOfUnit[unitIndex], unitDefinition, wasCompleted);
        RecordDeath(unitIndex, unitDefinition);

        if (wasCompleted)
        {
            UnregisterCompletedUnit(unitIndex);
            CreateWreck(_positionX[unitIndex], _positionY[unitIndex], unitDefinition.MetalCost * _wreckMetalFraction);
        }
        else
        {
            _siteCount--;
            _siteIndices.Remove(unitIndex);
            FreeMetalSpotOf(unitIndex);
        }

        _killCountOfTeam[_killerTeamOfUnit[unitIndex]]++;
        _productionQueueOfFactory.Remove(unitIndex);
        if (_isActiveBuilder[unitIndex] != 0)
            _activeBuilders.Remove(unitIndex);
        if (_isActiveFactory[unitIndex] != 0)
            _activeFactories.Remove(unitIndex);

        ClearOrder(unitIndex);
        ResetConstructionState(unitIndex);
        _velocityX[unitIndex] = 0;
        _velocityY[unitIndex] = 0;
        _health[unitIndex] = 0f;
        _isAlive[unitIndex] = 0;
        _isDying[unitIndex] = 0;
        _targetUnit[unitIndex] = NoTarget;
        _generation[unitIndex]++;
        _deadUnitCount++;
        _freeSlots.Push(unitIndex);
    }

    /// <summary>The newest wrecks are kept; once there are 10 000 the oldest one is overwritten. Reclaiming them is a stub.</summary>
    void CreateWreck(float positionX, float positionY, float metal)
    {
        if (metal <= 0f)
            return;

        _wreckPositionX[_wreckCursor] = positionX;
        _wreckPositionY[_wreckCursor] = positionY;
        _wreckMetal[_wreckCursor] = metal;
        _wreckCursor = (_wreckCursor + 1) % MaximumWreckCount;
        _wreckCount = Math.Min(_wreckCount + 1, MaximumWreckCount);
    }
}
