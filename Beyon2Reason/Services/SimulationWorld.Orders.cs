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

    /// <summary>A unit with its own formation slot stops this close to it (a little wider: its neighbours' slots are close by).</summary>
    public const float FormationArrivalRadius = 8f;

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
    byte[] _hasFormationSlot = Array.Empty<byte>(); // 1: the destination is this unit's own place in a drawn formation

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
        Array.Resize(ref _hasFormationSlot, newCapacity);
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
        _hasFormationSlot[unitIndex] = 0;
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

    /// <summary>
    /// Orders units to walk to a drawn formation: every unit gets its own place (slot). The units all follow one flow field to the middle
    /// of the formation (so they find their way around obstacles together); once the straight way to its own slot is open, a unit walks
    /// straight to it and stops exactly there. Units and slots are paired by sorting both along the long side of the formation, so
    /// units do not cross each other on the way. With more units than slots the slots are reused (units share a place); with more slots
    /// than units an evenly spread part of them is used. Returns how many units received the order.
    /// </summary>
    /// <exception cref="ArgumentException">There are no slots, the lists differ in length, or a slot is outside the world.</exception>
    public int IssueFormationOrder(IReadOnlyList<int> unitIndices, IReadOnlyList<float> slotPositionsX, IReadOnlyList<float> slotPositionsY)
    {
        if (slotPositionsX.Count == 0 || slotPositionsX.Count != slotPositionsY.Count)
            throw new ArgumentException("A formation needs at least one slot, with an x and a y for each.", nameof(slotPositionsX));
        for (int slotIndex = 0; slotIndex < slotPositionsX.Count; slotIndex++)
        {
            if (!(slotPositionsX[slotIndex] >= 0 && slotPositionsX[slotIndex] < Width && slotPositionsY[slotIndex] >= 0 && slotPositionsY[slotIndex] < Height))
                throw new ArgumentException("Every slot of the formation must be inside the world.", nameof(slotPositionsX));
        }

        var orderedUnits = unitIndices
            .Where(unitIndex => unitIndex >= 0 && unitIndex < UnitCount && _isAlive[unitIndex] != 0 && _speedOfUnitType[_unitTypeIndex[unitIndex]] > 0)
            .Distinct()
            .ToList();
        if (orderedUnits.Count == 0)
            return 0;

        var slots = ChooseSlotsForUnitCount(slotPositionsX, slotPositionsY, orderedUnits.Count);
        float centerX = slots.Average(slot => slot.X);
        float centerY = slots.Average(slot => slot.Y);
        int destinationCellIndex = _navigationGrid.FindNearestOpenCellIndex(centerX, centerY);
        if (destinationCellIndex < 0)
            return 0;
        byte flowFieldIndex = FindOrBuildFlowField(destinationCellIndex);

        PairUnitsWithSlots(orderedUnits, slots, out var pairedSlots);
        for (int position = 0; position < orderedUnits.Count; position++)
        {
            int unitIndex = orderedUnits[position];
            GiveMoveOrder(unitIndex, pairedSlots[position].X, pairedSlots[position].Y, flowFieldIndex);
            _hasFormationSlot[unitIndex] = 1;
        }
        return orderedUnits.Count;
    }

    /// <summary>One slot per unit: evenly spread part of the slots when there are more, the slots used again in turn when there are fewer.</summary>
    static List<(float X, float Y)> ChooseSlotsForUnitCount(IReadOnlyList<float> slotPositionsX, IReadOnlyList<float> slotPositionsY, int unitCount)
    {
        var chosenSlots = new List<(float X, float Y)>(unitCount);
        int slotCount = slotPositionsX.Count;
        for (int position = 0; position < unitCount; position++)
        {
            int slotIndex = slotCount >= unitCount ? (int)((long)position * slotCount / unitCount) : position % slotCount;
            chosenSlots.Add((slotPositionsX[slotIndex], slotPositionsY[slotIndex]));
        }
        return chosenSlots;
    }

    /// <summary>
    /// Sorts the units and the slots along the long side of the slots (then along the short side) and pairs them in that order.
    /// The order is fully determined by positions and unit indices.
    /// </summary>
    void PairUnitsWithSlots(List<int> orderedUnits, List<(float X, float Y)> slots, out List<(float X, float Y)> pairedSlots)
    {
        float meanX = slots.Average(slot => slot.X);
        float meanY = slots.Average(slot => slot.Y);
        float varianceX = slots.Average(slot => (slot.X - meanX) * (slot.X - meanX));
        float varianceY = slots.Average(slot => (slot.Y - meanY) * (slot.Y - meanY));
        float covariance = slots.Average(slot => (slot.X - meanX) * (slot.Y - meanY));
        float angle = 0.5f * MathF.Atan2(2f * covariance, varianceX - varianceY); // the long side of the formation
        float longSideX = MathF.Cos(angle);
        float longSideY = MathF.Sin(angle);

        float LongCoordinate(float x, float y) => x * longSideX + y * longSideY;
        float ShortCoordinate(float x, float y) => -x * longSideY + y * longSideX;

        var unitsInOrder = orderedUnits
            .OrderBy(unitIndex => LongCoordinate(_positionX[unitIndex], _positionY[unitIndex]))
            .ThenBy(unitIndex => ShortCoordinate(_positionX[unitIndex], _positionY[unitIndex]))
            .ThenBy(unitIndex => unitIndex)
            .ToList();
        pairedSlots = slots
            .OrderBy(slot => LongCoordinate(slot.X, slot.Y))
            .ThenBy(slot => ShortCoordinate(slot.X, slot.Y))
            .ToList();

        orderedUnits.Clear();
        orderedUnits.AddRange(unitsInOrder);
    }

    /// <summary>The way straight to the unit's own destination crosses no obstacle (checked at a few points; without obstacles it always is).</summary>
    bool IsStraightLineOpen(int unitIndex)
    {
        if (!_navigationGrid.HasObstacles)
            return true;

        for (int step = 1; step <= 4; step++)
        {
            float fraction = step / 4f;
            float pointX = _positionX[unitIndex] + (_orderDestinationX[unitIndex] - _positionX[unitIndex]) * fraction;
            float pointY = _positionY[unitIndex] + (_orderDestinationY[unitIndex] - _positionY[unitIndex]) * fraction;
            if (_navigationGrid.IsBlockedAt(pointX, pointY))
                return false;
        }
        return true;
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
        _hasFormationSlot[unitIndex] = 0;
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

        bool hasFormationSlot = _hasFormationSlot[unitIndex] != 0;
        float arrivalRadius = hasFormationSlot ? FormationArrivalRadius : ArrivalRadius;
        bool hasArrived = squaredDistanceToDestination <= arrivalRadius * arrivalRadius;
        // A unit with its own formation slot walks to exactly that slot; "touching a settled neighbour" must not stop it early.
        bool hasReachedTheEndOfTheQueue = !hasFormationSlot && _touchesSettledUnit[unitIndex] != 0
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

        if (cellIndex == flowField.DestinationCellIndex || (hasFormationSlot && IsStraightLineOpen(unitIndex)))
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
    public bool HasFormationSlot(int unitIndex) => _hasFormationSlot[unitIndex] != 0;
    public bool IsSettled(int unitIndex) => _isSettled[unitIndex] != 0;
    public int GetUnitTypeIndex(int unitIndex) => _unitTypeIndex[unitIndex];
    public bool IsBlockedAt(float positionX, float positionY) => _navigationGrid.IsBlockedAt(positionX, positionY);
}
