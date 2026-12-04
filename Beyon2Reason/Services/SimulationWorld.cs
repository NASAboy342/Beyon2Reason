using System.Diagnostics;
using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// The simulation itself. It has no threads of its own and uses no ASP.NET types, so it can be tested and benchmarked alone.
/// Every unit wanders (it picks a new heading every few seconds, spread over the ticks) and is pushed away from
/// neighbours closer than <see cref="SeparationRadius"/>. The cost is dominated by the neighbour search, which is what we benchmark.
/// The same seed, unit count and number of ticks always give the same <see cref="ComputeStateHash"/>, whatever the degree of parallelism.
/// Units can also be given move orders and follow flow fields around obstacles (see SimulationWorld.Orders.cs); the idle behaviour
/// decides whether units without an order wander (stress test) or stand still (game).
/// </summary>
public sealed partial class SimulationWorld
{
    public const float CellSize = 16f;
    public const float SeparationRadius = 16f;

    const float SeparationSpeedAtZeroDistance = 80f; // world units per second
    const int TicksBetweenNewHeadings = 90;
    const int UnitsPerChunk = 1024;

    public float Width { get; }
    public float Height { get; }
    public int UnitCount { get; private set; }
    public long TickNumber { get; private set; }
    public uint Seed { get; private set; }

    float[] _positionX = Array.Empty<float>();
    float[] _positionY = Array.Empty<float>();
    float[] _velocityX = Array.Empty<float>();
    float[] _velocityY = Array.Empty<float>();
    float[] _separationVelocityX = Array.Empty<float>();
    float[] _separationVelocityY = Array.Empty<float>();
    byte[] _team = Array.Empty<byte>();

    readonly SpatialGrid _spatialGrid;
    readonly ParallelOptions _parallelOptions;
    readonly Action<int> _computeSeparationForOneChunk;
    readonly Action<int> _moveUnitsOfOneChunk;
    readonly Action<int> _writeUnitsOfOneChunkToSnapshot;
    float _secondsPerTick;
    byte[] _snapshotBeingWritten = Array.Empty<byte>();

    /// <param name="unitDefinitionCatalog">Gives the speed of every unit type. Without it the world has one generic type (index 0).</param>
    public SimulationWorld(
        uint seed,
        int unitCount,
        float width,
        float height,
        int maximumDegreeOfParallelism = -1,
        IUnitDefinitionCatalog? unitDefinitionCatalog = null,
        IdleBehavior idleBehavior = IdleBehavior.Wander,
        GameRules? gameRules = null,
        bool combatEnabled = false)
    {
        Width = width;
        Height = height;
        Seed = seed;
        _idleBehavior = idleBehavior;
        _speedOfUnitType = SpeedOfEveryUnitType(unitDefinitionCatalog);
        InitializeEconomy(unitDefinitionCatalog, gameRules);
        InitializeCombat(combatEnabled);
        InitializeEndlessLoop();
        _navigationGrid = new NavigationGrid(width, height, NavigationCellSize);
        _spatialGrid = new SpatialGrid(width, height, CellSize);
        _parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = maximumDegreeOfParallelism };

        // The delegates are created once, so no closure is allocated on every tick.
        _computeSeparationForOneChunk = ComputeSeparationForChunk;
        _moveUnitsOfOneChunk = MoveUnitsInChunk;
        _writeUnitsOfOneChunkToSnapshot = WriteUnitsOfChunkToSnapshot;

        SetUnitCount(unitCount);
    }

    /// <summary>Adds new units (spawned from the seed) or removes the last ones. The units that stay keep their state.</summary>
    public void SetUnitCount(int unitCount)
    {
        if (unitCount < 0)
            throw new ArgumentOutOfRangeException(nameof(unitCount));

        if (unitCount > _positionX.Length)
            GrowArraysToHold(unitCount);

        for (int unitIndex = UnitCount; unitIndex < unitCount; unitIndex++)
            SpawnUnit(unitIndex);

        UnitCount = unitCount;
    }

    /// <summary>Starts over with a new seed and the same number of units: every unit is spawned again.</summary>
    public void Reset(uint seed)
    {
        Seed = seed;
        TickNumber = 0;
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
            SpawnUnit(unitIndex);
    }

    void GrowArraysToHold(int unitCount)
    {
        int newCapacity = Math.Max(unitCount, Math.Min(_positionX.Length * 2, int.MaxValue / 2));
        Array.Resize(ref _positionX, newCapacity);
        Array.Resize(ref _positionY, newCapacity);
        Array.Resize(ref _velocityX, newCapacity);
        Array.Resize(ref _velocityY, newCapacity);
        Array.Resize(ref _separationVelocityX, newCapacity);
        Array.Resize(ref _separationVelocityY, newCapacity);
        Array.Resize(ref _team, newCapacity);
        GrowOrderArraysTo(newCapacity);
    }

    void SpawnUnit(int unitIndex)
    {
        uint unitNumber = (uint)unitIndex;
        _positionX[unitIndex] = SimulationRandom.ToFraction(SimulationRandom.HashValues(Seed, unitNumber, 1)) * (Width - 0.01f);
        _positionY[unitIndex] = SimulationRandom.ToFraction(SimulationRandom.HashValues(Seed, unitNumber, 2)) * (Height - 0.01f);
        _team[unitIndex] = (byte)(SimulationRandom.HashValues(Seed, unitNumber, 3) & 3);
        ChooseNewHeading(unitIndex, SimulationRandom.HashValues(Seed, unitNumber, 4));
        _separationVelocityX[unitIndex] = 0;
        _separationVelocityY[unitIndex] = 0;
        ClearOrderAndUnitType(unitIndex);
        if (_idleBehavior == IdleBehavior.Stand)
        {
            _velocityX[unitIndex] = 0;
            _velocityY[unitIndex] = 0;
        }
    }

    /// <summary>Gives the unit a random direction and a speed between 30 and 60 world units per second.</summary>
    void ChooseNewHeading(int unitIndex, uint randomValue)
    {
        float angle = SimulationRandom.ToFraction(randomValue) * (MathF.PI * 2f);
        float speed = 30f + ((randomValue & 0xFF) / 255f) * 30f;
        _velocityX[unitIndex] = MathF.Cos(angle) * speed;
        _velocityY[unitIndex] = MathF.Sin(angle) * speed;
    }

    /// <summary>When set, every tick adds how long its phases took (for benchmarks). Null (the default) measures nothing.</summary>
    public TickPhaseTimings? Timings { get; set; }

    /// <summary>The Stopwatch ticks since <paramref name="mark"/>; moves the mark to now.</summary>
    static long TakeMark(ref long mark)
    {
        long now = Stopwatch.GetTimestamp();
        long elapsed = now - mark;
        mark = now;
        return elapsed;
    }

    /// <summary>Moves the world forward by one tick.</summary>
    public void AdvanceOneTick(float secondsPerTick)
    {
        _secondsPerTick = secondsPerTick;
        ClearEffectEvents();
        int chunkCount = (UnitCount + UnitsPerChunk - 1) / UnitsPerChunk;

        var timings = Timings;
        long mark = timings is null ? 0 : Stopwatch.GetTimestamp();

        _spatialGrid.Build(_positionX, _positionY, UnitCount, _deadUnitCount > 0 ? _isAlive : null); // counting sort
        if (timings is not null) timings.SpatialGridBuild += TakeMark(ref mark);
        int separationChunkCount = (_spatialGrid.SortedUnitCount + UnitsPerChunk - 1) / UnitsPerChunk; // the units that are in the grid, in cell order
        Parallel.For(0, separationChunkCount, _parallelOptions, _computeSeparationForOneChunk);       // reads positions, writes separation
        if (timings is not null) timings.Separation += TakeMark(ref mark);
        Parallel.For(0, chunkCount, _parallelOptions, _moveUnitsOfOneChunk);                // writes positions
        if (timings is not null) timings.Movement += TakeMark(ref mark);
        AdvanceEconomyAndConstruction(secondsPerTick);                                      // one thread: income, building, production
        if (timings is not null) timings.EconomyAndConstruction += TakeMark(ref mark);
        AdvanceCombat(secondsPerTick);                                                      // targets (parallel), shots, projectiles, deaths (serial)
        mark = timings is null ? 0 : Stopwatch.GetTimestamp();
        AdvanceEndlessLoop(secondsPerTick);                                                 // Dominance, Commander respawn
        if (timings is not null) timings.EndlessLoop += TakeMark(ref mark);
        AdvanceFogOfWar();                                                                  // who sees what (every few ticks)
        if (timings is not null) timings.FogOfWar += TakeMark(ref mark);
        if (timings is not null)
            timings.TickCount++;
        TickNumber++;
    }

    void ComputeSeparationForChunk(int chunkIndex)
    {
        // A chunk is a run of the cell-sorted unit list, not of unit indices: neighbours then sit close together in memory.
        int firstOrderIndex = chunkIndex * UnitsPerChunk;
        int endOrderIndex = Math.Min(_spatialGrid.SortedUnitCount, firstOrderIndex + UnitsPerChunk);
        var positionX = _positionX;
        var positionY = _positionY;
        var separationVelocityX = _separationVelocityX;
        var separationVelocityY = _separationVelocityY;
        var cellStartOffsets = _spatialGrid.CellStartOffsets;
        var unitIndicesSortedByCell = _spatialGrid.UnitIndicesSortedByCell;
        var cellIndexOfUnit = _spatialGrid.CellIndexOfUnit;
        var orderKind = _orderKind;
        var isSettled = _isSettled;
        var flowFieldIndex = _flowFieldIndex;
        var touchesSettledUnitOfUnit = _touchesSettledUnit;
        var isAlive = _isAlive;
        bool checkAlive = _deadUnitCount > 0;
        int columnCount = _spatialGrid.ColumnCount;
        int rowCount = _spatialGrid.RowCount;
        const float squaredRadius = SeparationRadius * SeparationRadius;

        for (int orderIndex = firstOrderIndex; orderIndex < endOrderIndex; orderIndex++)
        {
            int unitIndex = unitIndicesSortedByCell[orderIndex];

            float ownPositionX = positionX[unitIndex];
            float ownPositionY = positionY[unitIndex];
            int ownCellIndex = cellIndexOfUnit[unitIndex];
            int ownColumn = ownCellIndex % columnCount;
            int ownRow = ownCellIndex / columnCount;

            // The neighbours are in the unit's own cell and the 8 cells around it.
            int firstColumn = Math.Max(ownColumn - 1, 0);
            int lastColumn = Math.Min(ownColumn + 1, columnCount - 1);
            int firstRow = Math.Max(ownRow - 1, 0);
            int lastRow = Math.Min(ownRow + 1, rowCount - 1);

            float pushX = 0;
            float pushY = 0;

            // A unit that is still walking to its destination stops as soon as it touches a unit of its group that already stopped.
            bool isStillWalking = orderKind[unitIndex] == OrderKind.Move && isSettled[unitIndex] == 0;
            byte ownFlowFieldIndex = flowFieldIndex[unitIndex];
            byte touchesSettledUnit = 0;

            for (int neighbourRow = firstRow; neighbourRow <= lastRow; neighbourRow++)
            {
                for (int neighbourColumn = firstColumn; neighbourColumn <= lastColumn; neighbourColumn++)
                {
                    int neighbourCellIndex = neighbourRow * columnCount + neighbourColumn;
                    int firstSortedIndex = cellStartOffsets[neighbourCellIndex];
                    int endSortedIndex = cellStartOffsets[neighbourCellIndex + 1];

                    for (int sortedIndex = firstSortedIndex; sortedIndex < endSortedIndex; sortedIndex++)
                    {
                        int otherUnitIndex = unitIndicesSortedByCell[sortedIndex];
                        if (otherUnitIndex == unitIndex)
                            continue;

                        float offsetFromOtherX = ownPositionX - positionX[otherUnitIndex];
                        float offsetFromOtherY = ownPositionY - positionY[otherUnitIndex];
                        float squaredDistance = offsetFromOtherX * offsetFromOtherX + offsetFromOtherY * offsetFromOtherY;
                        if (squaredDistance >= squaredRadius)
                            continue;

                        if (isStillWalking && isSettled[otherUnitIndex] != 0 && flowFieldIndex[otherUnitIndex] == ownFlowFieldIndex)
                            touchesSettledUnit = 1;

                        // Exactly on top of each other: there is no direction to push, so the lower index goes one way and the other goes the opposite way.
                        if (squaredDistance < 1e-8f)
                        {
                            pushX += unitIndex < otherUnitIndex ? 0.5f : -0.5f;
                            continue;
                        }

                        float distance = MathF.Sqrt(squaredDistance);
                        float pushForEachUnitOfOffset = (SeparationRadius - distance) / SeparationRadius / distance;
                        pushX += offsetFromOtherX * pushForEachUnitOfOffset;
                        pushY += offsetFromOtherY * pushForEachUnitOfOffset;
                    }
                }
            }

            separationVelocityX[unitIndex] = pushX * SeparationSpeedAtZeroDistance;
            separationVelocityY[unitIndex] = pushY * SeparationSpeedAtZeroDistance;
            touchesSettledUnitOfUnit[unitIndex] = touchesSettledUnit;
        }
    }

    void MoveUnitsInChunk(int chunkIndex)
    {
        int firstUnitIndex = chunkIndex * UnitsPerChunk;
        int endUnitIndex = Math.Min(UnitCount, firstUnitIndex + UnitsPerChunk);
        var positionX = _positionX;
        var positionY = _positionY;
        var velocityX = _velocityX;
        var velocityY = _velocityY;
        var separationVelocityX = _separationVelocityX;
        var separationVelocityY = _separationVelocityY;
        float secondsPerTick = _secondsPerTick;
        float maximumPositionX = Width - 0.01f;
        float maximumPositionY = Height - 0.01f;
        uint tickNumber = (uint)TickNumber;
        bool unitsWithoutOrderWander = _idleBehavior == IdleBehavior.Wander;
        bool hasObstacles = _navigationGrid.HasObstacles;
        bool checkAlive = _deadUnitCount > 0;

        for (int unitIndex = firstUnitIndex; unitIndex < endUnitIndex; unitIndex++)
        {
            if (checkAlive && _isAlive[unitIndex] == 0)
                continue;

            if (_orderKind[unitIndex] == OrderKind.Move)
            {
                SteerUnitAlongItsFlowField(unitIndex);
            }
            else if (unitsWithoutOrderWander && (tickNumber + (uint)unitIndex) % TicksBetweenNewHeadings == 0)
            {
                // Each unit picks a new heading once every TicksBetweenNewHeadings ticks, and the units are spread over the ticks.
                ChooseNewHeading(unitIndex, SimulationRandom.HashValues(Seed, (uint)unitIndex, tickNumber));
            }

            float newPositionX = positionX[unitIndex] + (velocityX[unitIndex] + separationVelocityX[unitIndex]) * secondsPerTick;
            float newPositionY = positionY[unitIndex] + (velocityY[unitIndex] + separationVelocityY[unitIndex]) * secondsPerTick;

            // At the edge of the world the unit stays inside and turns around.
            if (newPositionX < 0f)
            {
                newPositionX = 0f;
                velocityX[unitIndex] = MathF.Abs(velocityX[unitIndex]);
            }
            else if (newPositionX > maximumPositionX)
            {
                newPositionX = maximumPositionX;
                velocityX[unitIndex] = -MathF.Abs(velocityX[unitIndex]);
            }

            if (newPositionY < 0f)
            {
                newPositionY = 0f;
                velocityY[unitIndex] = MathF.Abs(velocityY[unitIndex]);
            }
            else if (newPositionY > maximumPositionY)
            {
                newPositionY = maximumPositionY;
                velocityY[unitIndex] = -MathF.Abs(velocityY[unitIndex]);
            }

            if (hasObstacles)
                KeepOutOfObstacles(positionX[unitIndex], positionY[unitIndex], ref newPositionX, ref newPositionY);

            positionX[unitIndex] = newPositionX;
            positionY[unitIndex] = newPositionY;
        }
    }

    /// <summary>
    /// Writes the header and all units into <paramref name="destination"/>, which must hold at least SnapshotLayout.TotalSizeInBytes(UnitCount) bytes.
    /// Returns the number of bytes written.
    /// </summary>
    public int WriteSnapshot(byte[] destination, uint lastTickDurationMicroseconds, SimulationFlags flags, int ticksPerSecond)
    {
        int sizeInBytes = SnapshotLayout.TotalSizeInBytes(UnitCount);
        if (destination.Length < sizeInBytes)
            throw new ArgumentException("The destination is too small for the snapshot.", nameof(destination));

        var header = new SnapshotHeader
        {
            Magic = SnapshotLayout.Magic,
            TickNumber = (uint)TickNumber,
            UnitCount = (uint)UnitCount,
            LastTickDurationMicroseconds = lastTickDurationMicroseconds,
            WorldWidth = Width,
            WorldHeight = Height,
            TicksPerSecond = (uint)ticksPerSecond,
            Flags = (uint)flags,
        };
        MemoryMarshal.Write(destination.AsSpan(0, SnapshotLayout.HeaderBytes), in header);

        _snapshotBeingWritten = destination;
        int chunkCount = (UnitCount + UnitsPerChunk - 1) / UnitsPerChunk;
        Parallel.For(0, chunkCount, _parallelOptions, _writeUnitsOfOneChunkToSnapshot);
        _snapshotBeingWritten = Array.Empty<byte>();
        return sizeInBytes;
    }

    void WriteUnitsOfChunkToSnapshot(int chunkIndex)
    {
        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(
            _snapshotBeingWritten.AsSpan(SnapshotLayout.HeaderBytes, UnitCount * SnapshotLayout.UnitBytes));
        int firstUnitIndex = chunkIndex * UnitsPerChunk;
        int endUnitIndex = Math.Min(UnitCount, firstUnitIndex + UnitsPerChunk);

        bool markDeadAndSites = _deadUnitCount > 0 || _siteCount > 0;
        bool showHealth = _combatEnabled;
        var visibilityMap = _visibilityMap;
        int viewerTeam = _fogViewerTeam;

        for (int unitIndex = firstUnitIndex; unitIndex < endUnitIndex; unitIndex++)
        {
            uint teamAndType = _team[unitIndex] | ((uint)_unitTypeIndex[unitIndex] << SnapshotLayout.UnitTypeShift);

            // Bits 24 to 29: health of a finished unit, progress of a site, 0 for a dead slot; full when combat is off.
            uint fractionSteps = SnapshotLayout.FractionSteps;
            if (markDeadAndSites && _isAlive[unitIndex] == 0)
            {
                teamAndType |= SnapshotLayout.DeadFlag;
                fractionSteps = 0;
            }
            else if (markDeadAndSites && _buildProgress[unitIndex] < 1f)
            {
                teamAndType |= SnapshotLayout.UnderConstructionFlag;
                fractionSteps = SnapshotLayout.EncodeFraction(_buildProgress[unitIndex]);
            }
            else if (showHealth)
            {
                float maximumHealth = _maximumHealthOfType[_unitTypeIndex[unitIndex]];
                fractionSteps = SnapshotLayout.EncodeFraction(maximumHealth > 0f ? _health[unitIndex] / maximumHealth : 1f);
            }
            teamAndType |= fractionSteps << SnapshotLayout.FractionShift;

            float positionX = _positionX[unitIndex];
            float positionY = _positionY[unitIndex];

            // Fog of war: an enemy the viewer cannot see is left out, one that only radar detects becomes an anonymous dot.
            bool isEnemyOfTheViewer = visibilityMap is not null && _team[unitIndex] != viewerTeam && (_deadUnitCount == 0 || _isAlive[unitIndex] != 0);
            if (isEnemyOfTheViewer)
            {
                byte fogState = visibilityMap!.StateAt(viewerTeam, positionX, positionY);
                if (fogState == VisibilityMap.Radar)
                {
                    teamAndType = _team[unitIndex] | SnapshotLayout.RadarDotFlag | (SnapshotLayout.FractionSteps << SnapshotLayout.FractionShift);
                }
                else if (fogState != VisibilityMap.Visible)
                {
                    teamAndType = SnapshotLayout.HiddenFlag;
                    positionX = 0f;
                    positionY = 0f;
                }
            }

            unitRecords[unitIndex].PositionX = positionX;
            unitRecords[unitIndex].PositionY = positionY;
            unitRecords[unitIndex].TeamAndSpareBits = teamAndType;
        }
    }

    /// <summary>A fingerprint of all positions (FNV-1a over their bits). Equal fingerprints mean equal worlds; used to check determinism.</summary>
    public ulong ComputeStateHash()
    {
        ulong hash = 14695981039346656037UL;
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            hash = (hash ^ BitConverter.SingleToUInt32Bits(_positionX[unitIndex])) * 1099511628211UL;
            hash = (hash ^ BitConverter.SingleToUInt32Bits(_positionY[unitIndex])) * 1099511628211UL;
            if (_combatEnabled)
            {
                hash = (hash ^ BitConverter.SingleToUInt32Bits(_health[unitIndex])) * 1099511628211UL;
                hash = (hash ^ _isAlive[unitIndex]) * 1099511628211UL;
            }
        }
        return hash;
    }

    // Read access, used by the tests.
    public float GetPositionX(int unitIndex) => _positionX[unitIndex];
    public float GetPositionY(int unitIndex) => _positionY[unitIndex];
    public byte GetTeam(int unitIndex) => _team[unitIndex];
    public float GetSeparationVelocityX(int unitIndex) => _separationVelocityX[unitIndex];
    public float GetSeparationVelocityY(int unitIndex) => _separationVelocityY[unitIndex];
}
