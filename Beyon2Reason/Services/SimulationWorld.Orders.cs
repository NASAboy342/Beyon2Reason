using Beyon2Reason.Enums;

namespace Beyon2Reason.Services;

/// <summary>
/// Unit types, move orders and obstacles of the <see cref="SimulationWorld"/>.
/// A group order builds one <see cref="FlowField"/> that all the ordered units share. Each tick a walking unit reads the direction
/// of the cell it stands in and walks that way at the speed of its unit type. A unit stops (becomes "settled") when it is within
/// <see cref="ArrivalRadius"/> of its destination, or when it touches a unit of its own group that already stopped: the group
/// therefore fills the area around the destination from the inside out instead of piling up on one point.
/// All order changes happen on the tick thread between ticks; during a tick every unit only writes its own entries.
/// </summary>
public sealed partial class SimulationWorld
{
    /// <summary>A unit this close to its destination has arrived.</summary>
    public const float ArrivalRadius = 6f;

    const float NavigationCellSize = 32f;
    const int MaximumFlowFieldCount = 64;
    const byte NoFlowField = 255;

    // The group of one order settles in a disc around the destination. Each unit needs about this much room, and units only
    // stop by touching a settled neighbour inside a disc a bit wider than the area the group needs. Without that limit the
    // "touching a settled unit" rule would spread through the whole starting scatter and freeze units far from the destination.
    const float RoomForOneSettledUnit = 220f; // square world units, a little under the area of a circle of the separation radius
    const float SettleZoneFactor = 1.0f;

    readonly IdleBehavior _idleBehavior;
    readonly float[] _speedOfUnitType;
    readonly NavigationGrid _navigationGrid;
    readonly FlowField?[] _flowFields = new FlowField?[MaximumFlowFieldCount];
    readonly float[] _settleDistanceSquaredOfFlowField = new float[MaximumFlowFieldCount];

    ushort[] _unitTypeIndex = Array.Empty<ushort>();
    OrderKind[] _orderKind = Array.Empty<OrderKind>();
    float[] _orderDestinationX = Array.Empty<float>();
    float[] _orderDestinationY = Array.Empty<float>();
    byte[] _flowFieldIndex = Array.Empty<byte>();
    byte[] _isSettled = Array.Empty<byte>();
    byte[] _touchesSettledUnit = Array.Empty<byte>();

    /// <summary>One speed per unit type, in the order of the catalog. Without a catalog there is one generic type that walks at 54 units per second.</summary>
    static float[] SpeedOfEveryUnitType(IUnitDefinitionCatalog? unitDefinitionCatalog)
    {
        if (unitDefinitionCatalog is null)
            return new[] { 54f };
        return unitDefinitionCatalog.UnitDefinitions.Select(unitDefinition => unitDefinition.Speed).ToArray();
    }

    public int UnitTypeCount => _speedOfUnitType.Length;

    /// <summary>How many different destinations currently have a flow field.</summary>
    public int FlowFieldCount => _flowFields.Count(flowField => flowField is not null);

    void GrowOrderArraysTo(int newCapacity)
    {
        Array.Resize(ref _unitTypeIndex, newCapacity);
        Array.Resize(ref _orderKind, newCapacity);
        Array.Resize(ref _orderDestinationX, newCapacity);
        Array.Resize(ref _orderDestinationY, newCapacity);
        Array.Resize(ref _flowFieldIndex, newCapacity);
        Array.Resize(ref _isSettled, newCapacity);
        Array.Resize(ref _touchesSettledUnit, newCapacity);
        GrowConstructionArraysTo(newCapacity);
        GrowCombatArraysTo(newCapacity);
    }

    void ClearOrderAndUnitType(int unitIndex)
    {
        _unitTypeIndex[unitIndex] = 0;
        ClearOrder(unitIndex);
        ResetConstructionState(unitIndex);
        ResetCombatState(unitIndex);
    }

    void ClearOrder(int unitIndex)
    {
        _orderKind[unitIndex] = OrderKind.None;
        _flowFieldIndex[unitIndex] = NoFlowField;
        _isSettled[unitIndex] = 0;
        _touchesSettledUnit[unitIndex] = 0;
    }

    /// <summary>Adds one completed unit of the given type at the end of the list and returns its index. Call it between ticks, like every change.</summary>
    public int AddUnit(int unitTypeIndex, int team, float positionX, float positionY)
    {
        if (unitTypeIndex < 0 || unitTypeIndex >= _speedOfUnitType.Length)
            throw new ArgumentException($"There is no unit type with index {unitTypeIndex}.", nameof(unitTypeIndex));
        if (team < 0 || team > 255)
            throw new ArgumentException("The team must be between 0 and 255.", nameof(team));
        if (!(positionX >= 0 && positionX < Width && positionY >= 0 && positionY < Height))
            throw new ArgumentException("The position must be inside the world.", nameof(positionX));

        return AddUnitWithProgress(unitTypeIndex, team, positionX, positionY, 1f);
    }

    /// <summary>The unit is completed when the build progress is 1 (its income and storage then count); below 1 it is a building site.</summary>
    int AddUnitWithProgress(int unitTypeIndex, int team, float positionX, float positionY, float buildProgress)
    {
        // A slot of a dead unit is reused first (last dead, first reused), otherwise the list grows by one.
        bool reusesDeadSlot = _freeSlots.Count > 0;
        int unitIndex = reusesDeadSlot ? _freeSlots.Pop() : UnitCount;
        if (!reusesDeadSlot && unitIndex >= _positionX.Length)
            GrowArraysToHold(unitIndex + 1);

        _positionX[unitIndex] = positionX;
        _positionY[unitIndex] = positionY;
        _velocityX[unitIndex] = 0;
        _velocityY[unitIndex] = 0;
        _separationVelocityX[unitIndex] = 0;
        _separationVelocityY[unitIndex] = 0;
        _team[unitIndex] = (byte)team;
        ClearOrder(unitIndex);
        ResetConstructionState(unitIndex);
        _unitTypeIndex[unitIndex] = (ushort)unitTypeIndex;
        _buildProgress[unitIndex] = buildProgress;
        ResetCombatState(unitIndex);
        if (buildProgress < 1f)
        {
            _siteCount++;
            _siteIndices.Add(unitIndex);
        }
        if (reusesDeadSlot)
            _deadUnitCount--;
        else
            UnitCount++;
        if (buildProgress >= 1f && _unitDefinitions.Length > 0)
            RegisterCompletedUnit(unitIndex);
        return unitIndex;
    }

    /// <summary>
    /// Orders units to walk to a point. <paramref name="unitIndices"/> null means every unit. Indices that do not exist (any more) and
    /// units that cannot move (buildings) are skipped. A destination inside an obstacle becomes the nearest open point.
    /// Returns how many units received the order.
    /// </summary>
    /// <exception cref="ArgumentException">The destination is outside the world.</exception>
    public int IssueMoveOrder(IReadOnlyList<int>? unitIndices, float destinationX, float destinationY)
    {
        if (!(destinationX >= 0 && destinationX < Width && destinationY >= 0 && destinationY < Height))
            throw new ArgumentException("The destination must be inside the world.", nameof(destinationX));

        int destinationCellIndex = _navigationGrid.FindNearestOpenCellIndex(destinationX, destinationY);
        if (destinationCellIndex < 0)
            return 0; // the whole world is blocked

        byte flowFieldIndex = FindOrBuildFlowField(destinationCellIndex);

        int unitsOrdered = 0;
        if (unitIndices is null)
        {
            for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
                unitsOrdered += GiveMoveOrder(unitIndex, destinationX, destinationY, flowFieldIndex);
        }
        else
        {
            foreach (int unitIndex in unitIndices)
            {
                if (unitIndex >= 0 && unitIndex < UnitCount)
                    unitsOrdered += GiveMoveOrder(unitIndex, destinationX, destinationY, flowFieldIndex);
            }
        }

        UpdateSettleDistanceOfFlowField(flowFieldIndex);
        return unitsOrdered;
    }

    /// <summary>The size of the settle zone follows from how many units walk to this field's destination.</summary>
    void UpdateSettleDistanceOfFlowField(byte flowFieldIndex)
    {
        int groupSize = 0;
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            if (_orderKind[unitIndex] == OrderKind.Move && _flowFieldIndex[unitIndex] == flowFieldIndex)
                groupSize++;
        }

        float groupRadius = MathF.Sqrt(groupSize * RoomForOneSettledUnit / MathF.PI);
        float settleDistance = ArrivalRadius + SettleZoneFactor * groupRadius;
        _settleDistanceSquaredOfFlowField[flowFieldIndex] = settleDistance * settleDistance;
    }

    int GiveMoveOrder(int unitIndex, float destinationX, float destinationY, byte flowFieldIndex)
    {
        if (_isAlive[unitIndex] == 0 || _speedOfUnitType[_unitTypeIndex[unitIndex]] <= 0)
            return 0;

        _buildTarget[unitIndex] = NoBuildTarget; // walking somewhere else ends any building work
        _orderKind[unitIndex] = OrderKind.Move;
        _orderDestinationX[unitIndex] = destinationX;
        _orderDestinationY[unitIndex] = destinationY;
        _flowFieldIndex[unitIndex] = flowFieldIndex;
        _isSettled[unitIndex] = 0;
        _touchesSettledUnit[unitIndex] = 0;
        return 1;
    }

    /// <summary>Makes every cell touched by the circle impassable, and recomputes the flow fields that units are using.</summary>
    public void AddObstacle(float centerX, float centerY, float radius)
    {
        _navigationGrid.BlockCircle(centerX, centerY, radius);

        for (int fieldIndex = 0; fieldIndex < _flowFields.Length; fieldIndex++)
        {
            var flowField = _flowFields[fieldIndex];
            if (flowField is null)
                continue;

            int destinationCellIndex = _navigationGrid.FindNearestOpenCellIndex(
                (flowField.DestinationCellIndex % _navigationGrid.ColumnCount + 0.5f) * NavigationCellSize,
                (flowField.DestinationCellIndex / _navigationGrid.ColumnCount + 0.5f) * NavigationCellSize);
            if (destinationCellIndex < 0)
                continue;
            flowField.Rebuild(_navigationGrid, destinationCellIndex);
        }
    }

    byte FindOrBuildFlowField(int destinationCellIndex)
    {
        for (int fieldIndex = 0; fieldIndex < _flowFields.Length; fieldIndex++)
        {
            if (_flowFields[fieldIndex]?.DestinationCellIndex == destinationCellIndex)
            {
                _flowFields[fieldIndex]!.LastUsedTick = TickNumber;
                return (byte)fieldIndex;
            }
        }

        int freeSlotIndex = FindFreeFlowFieldSlot();
        var flowField = _flowFields[freeSlotIndex] ?? new FlowField(_navigationGrid);
        flowField.Rebuild(_navigationGrid, destinationCellIndex);
        flowField.LastUsedTick = TickNumber;
        _flowFields[freeSlotIndex] = flowField;
        return (byte)freeSlotIndex;
    }

    /// <summary>
    /// An empty slot, or the slot of a field that no unit uses any more. When all 64 fields are in use the one asked for longest ago
    /// is dropped and its units stop (a stub: the game will rarely need 64 different destinations at once).
    /// </summary>
    int FindFreeFlowFieldSlot()
    {
        for (int fieldIndex = 0; fieldIndex < _flowFields.Length; fieldIndex++)
        {
            if (_flowFields[fieldIndex] is null)
                return fieldIndex;
        }

        var fieldIsUsed = new bool[_flowFields.Length];
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            if (_orderKind[unitIndex] == OrderKind.Move)
                fieldIsUsed[_flowFieldIndex[unitIndex]] = true;
        }
        for (int fieldIndex = 0; fieldIndex < _flowFields.Length; fieldIndex++)
        {
            if (!fieldIsUsed[fieldIndex])
                return fieldIndex;
        }

        int oldestFieldIndex = 0;
        for (int fieldIndex = 1; fieldIndex < _flowFields.Length; fieldIndex++)
        {
            if (_flowFields[fieldIndex]!.LastUsedTick < _flowFields[oldestFieldIndex]!.LastUsedTick)
                oldestFieldIndex = fieldIndex;
        }
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            if (_orderKind[unitIndex] == OrderKind.Move && _flowFieldIndex[unitIndex] == oldestFieldIndex)
            {
                ClearOrder(unitIndex);
                _velocityX[unitIndex] = 0;
                _velocityY[unitIndex] = 0;
            }
        }
        return oldestFieldIndex;
    }

    /// <summary>Sets the unit's walking velocity for this tick, or settles it. Runs in the parallel move pass and only writes this unit's own entries.</summary>
    void SteerUnitAlongItsFlowField(int unitIndex)
    {
        if (_isSettled[unitIndex] != 0)
        {
            _velocityX[unitIndex] = 0;
            _velocityY[unitIndex] = 0;
            return;
        }

        float offsetToDestinationX = _orderDestinationX[unitIndex] - _positionX[unitIndex];
        float offsetToDestinationY = _orderDestinationY[unitIndex] - _positionY[unitIndex];
        float squaredDistanceToDestination = offsetToDestinationX * offsetToDestinationX + offsetToDestinationY * offsetToDestinationY;

        bool hasArrived = squaredDistanceToDestination <= ArrivalRadius * ArrivalRadius;
        bool hasReachedTheEndOfTheQueue = _touchesSettledUnit[unitIndex] != 0
            && squaredDistanceToDestination <= _settleDistanceSquaredOfFlowField[_flowFieldIndex[unitIndex]];
        if (hasArrived || hasReachedTheEndOfTheQueue)
        {
            _isSettled[unitIndex] = 1;
            _velocityX[unitIndex] = 0;
            _velocityY[unitIndex] = 0;
            return;
        }

        float speed = _speedOfUnitType[_unitTypeIndex[unitIndex]];
        var flowField = _flowFields[_flowFieldIndex[unitIndex]]!;
        int cellIndex = _navigationGrid.CellIndexAt(_positionX[unitIndex], _positionY[unitIndex]);
        byte direction = flowField.DirectionOfCell[cellIndex];

        if (cellIndex == flowField.DestinationCellIndex)
        {
            // In the destination cell the unit walks straight to its own point.
            float distance = MathF.Sqrt(squaredDistanceToDestination);
            _velocityX[unitIndex] = offsetToDestinationX / distance * speed;
            _velocityY[unitIndex] = offsetToDestinationY / distance * speed;
        }
        else if (direction == FlowField.NoDirection)
        {
            // This cell cannot reach the destination (walled off): the unit waits.
            _velocityX[unitIndex] = 0;
            _velocityY[unitIndex] = 0;
        }
        else
        {
            _velocityX[unitIndex] = FlowField.DirectionX[direction] * speed;
            _velocityY[unitIndex] = FlowField.DirectionY[direction] * speed;
        }
    }

    /// <summary>A unit may not walk into a blocked cell: it slides along the obstacle (one axis at a time) or stays where it is.</summary>
    void KeepOutOfObstacles(float oldPositionX, float oldPositionY, ref float newPositionX, ref float newPositionY)
    {
        if (!_navigationGrid.IsBlockedAt(newPositionX, newPositionY))
            return;
        if (_navigationGrid.IsBlockedAt(oldPositionX, oldPositionY))
            return; // already inside (pushed in or an obstacle appeared on it): let it walk out

        if (!_navigationGrid.IsBlockedAt(newPositionX, oldPositionY))
            newPositionY = oldPositionY;
        else if (!_navigationGrid.IsBlockedAt(oldPositionX, newPositionY))
            newPositionX = oldPositionX;
        else
        {
            newPositionX = oldPositionX;
            newPositionY = oldPositionY;
        }
    }

    // Read access, used by the tests.
    public OrderKind GetOrderKind(int unitIndex) => _orderKind[unitIndex];
    public float GetOrderDestinationX(int unitIndex) => _orderDestinationX[unitIndex];
    public float GetOrderDestinationY(int unitIndex) => _orderDestinationY[unitIndex];
    public bool IsSettled(int unitIndex) => _isSettled[unitIndex] != 0;
    public int GetUnitTypeIndex(int unitIndex) => _unitTypeIndex[unitIndex];
    public bool IsBlockedAt(float positionX, float positionY) => _navigationGrid.IsBlockedAt(positionX, positionY);
}
