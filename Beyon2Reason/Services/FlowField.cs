namespace Beyon2Reason.Services;

/// <summary>
/// For one destination, tells every navigation cell which of the 8 directions leads there along the cheapest path around the obstacles.
/// It is computed once (Dijkstra from the destination outwards) and then shared by every unit that was ordered to that destination,
/// so the cost of a group order does not grow with the size of the group: each unit only reads one byte per tick.
/// </summary>
public sealed class FlowField
{
    public const byte NoDirection = 255;

    const int StraightStepCost = 10;
    const int DiagonalStepCost = 14; // about 10 × square root of 2

    // The 8 directions, clockwise from east. The odd ones are diagonals.
    static readonly int[] ColumnStep = { 1, 1, 0, -1, -1, -1, 0, 1 };
    static readonly int[] RowStep = { 0, 1, 1, 1, 0, -1, -1, -1 };

    /// <summary>The unit vector of every direction, indexed by the byte stored in <see cref="DirectionOfCell"/>.</summary>
    public static readonly float[] DirectionX = new float[8];
    public static readonly float[] DirectionY = new float[8];

    static FlowField()
    {
        for (int direction = 0; direction < 8; direction++)
        {
            float length = MathF.Sqrt(ColumnStep[direction] * ColumnStep[direction] + RowStep[direction] * RowStep[direction]);
            DirectionX[direction] = ColumnStep[direction] / length;
            DirectionY[direction] = RowStep[direction] / length;
        }
    }

    /// <summary>For every cell: the direction (0 to 7) to walk, or <see cref="NoDirection"/> for the destination and for cells that cannot reach it.</summary>
    public byte[] DirectionOfCell { get; }

    public int DestinationCellIndex { get; private set; } = -1;

    /// <summary>The tick in which this field was last asked for; the oldest one is thrown away when all slots are taken.</summary>
    public long LastUsedTick { get; set; }

    readonly int[] _costOfCell;
    readonly PriorityQueue<int, int> _frontier = new();

    public FlowField(NavigationGrid navigationGrid)
    {
        DirectionOfCell = new byte[navigationGrid.CellCount];
        _costOfCell = new int[navigationGrid.CellCount];
    }

    /// <summary>Computes the field for a destination cell (which must be open). Also called again after the obstacles changed.</summary>
    public void Rebuild(NavigationGrid navigationGrid, int destinationCellIndex)
    {
        DestinationCellIndex = destinationCellIndex;
        Array.Fill(_costOfCell, int.MaxValue);
        _frontier.Clear();

        _costOfCell[destinationCellIndex] = 0;
        _frontier.Enqueue(destinationCellIndex, 0);

        while (_frontier.TryDequeue(out int cellIndex, out int cost))
        {
            if (cost > _costOfCell[cellIndex])
                continue; // an older, more expensive entry for a cell that was already reached more cheaply

            int column = cellIndex % navigationGrid.ColumnCount;
            int row = cellIndex / navigationGrid.ColumnCount;
            for (int direction = 0; direction < 8; direction++)
            {
                if (!CanStep(navigationGrid, column, row, direction))
                    continue;

                int neighbourCellIndex = (row + RowStep[direction]) * navigationGrid.ColumnCount + column + ColumnStep[direction];
                int newCost = cost + (direction % 2 == 0 ? StraightStepCost : DiagonalStepCost);
                if (newCost < _costOfCell[neighbourCellIndex])
                {
                    _costOfCell[neighbourCellIndex] = newCost;
                    _frontier.Enqueue(neighbourCellIndex, newCost);
                }
            }
        }

        for (int cellIndex = 0; cellIndex < DirectionOfCell.Length; cellIndex++)
            DirectionOfCell[cellIndex] = ChooseDirection(navigationGrid, cellIndex);
    }

    /// <summary>A step must end in an open cell, and a diagonal step may not cut the corner of a blocked cell.</summary>
    static bool CanStep(NavigationGrid navigationGrid, int column, int row, int direction)
    {
        int newColumn = column + ColumnStep[direction];
        int newRow = row + RowStep[direction];
        if (newColumn < 0 || newColumn >= navigationGrid.ColumnCount || newRow < 0 || newRow >= navigationGrid.RowCount)
            return false;
        if (navigationGrid.IsCellBlocked(newRow * navigationGrid.ColumnCount + newColumn))
            return false;

        bool isDiagonal = direction % 2 == 1;
        if (isDiagonal)
        {
            bool sideCellIsBlocked = navigationGrid.IsCellBlocked(row * navigationGrid.ColumnCount + newColumn);
            bool otherSideCellIsBlocked = navigationGrid.IsCellBlocked(newRow * navigationGrid.ColumnCount + column);
            if (sideCellIsBlocked || otherSideCellIsBlocked)
                return false;
        }
        return true;
    }

    /// <summary>The neighbour with the lowest cost wins; on a tie the first direction in the list wins, so the result never varies.</summary>
    byte ChooseDirection(NavigationGrid navigationGrid, int cellIndex)
    {
        if (cellIndex == DestinationCellIndex)
            return NoDirection;

        bool cellIsBlocked = navigationGrid.IsCellBlocked(cellIndex);
        if (!cellIsBlocked && _costOfCell[cellIndex] == int.MaxValue)
            return NoDirection; // an open cell that is walled off from the destination

        int column = cellIndex % navigationGrid.ColumnCount;
        int row = cellIndex / navigationGrid.ColumnCount;
        byte bestDirection = NoDirection;
        int bestCost = int.MaxValue;

        for (int direction = 0; direction < 8; direction++)
        {
            // A unit that was pushed into a blocked cell may leave it in any direction; from an open cell only legal steps count.
            bool canMove = cellIsBlocked ? IsOpenCellInside(navigationGrid, column + ColumnStep[direction], row + RowStep[direction])
                                         : CanStep(navigationGrid, column, row, direction);
            if (!canMove)
                continue;

            int neighbourCost = _costOfCell[(row + RowStep[direction]) * navigationGrid.ColumnCount + column + ColumnStep[direction]];
            if (neighbourCost < bestCost)
            {
                bestCost = neighbourCost;
                bestDirection = (byte)direction;
            }
        }
        return bestDirection;
    }

    static bool IsOpenCellInside(NavigationGrid navigationGrid, int column, int row) =>
        column >= 0 && column < navigationGrid.ColumnCount && row >= 0 && row < navigationGrid.RowCount
        && !navigationGrid.IsCellBlocked(row * navigationGrid.ColumnCount + column);
}
