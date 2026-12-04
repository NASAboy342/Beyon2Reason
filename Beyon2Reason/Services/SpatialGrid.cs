namespace Beyon2Reason.Services;

/// <summary>
/// A uniform grid rebuilt every tick with a counting sort. After <see cref="Build"/>, the units of one cell are
/// UnitIndicesSortedByCell[CellStartOffsets[cell] .. CellStartOffsets[cell + 1]).
/// There are no per-cell lists and nothing is allocated once the arrays have grown.
/// </summary>
public sealed class SpatialGrid
{
    public int ColumnCount { get; }
    public int RowCount { get; }
    public float CellSize { get; }
    public int[] CellStartOffsets { get; }

    /// <summary>How many units the last <see cref="Build"/> put in the grid (dead slots are left out).</summary>
    public int SortedUnitCount => CellStartOffsets[CellStartOffsets.Length - 1];
    public int[] UnitIndicesSortedByCell = Array.Empty<int>();

    /// <summary>
    /// Only filled when <see cref="Build"/> got the teams: the position and team of every unit in the same cell-sorted order, as they
    /// were when the grid was built. A search over a cell then reads these arrays one after the other instead of jumping through the
    /// per-unit arrays.
    /// </summary>
    public float[] SortedPositionX = Array.Empty<float>();
    public float[] SortedPositionY = Array.Empty<float>();
    public byte[] SortedTeam = Array.Empty<byte>();
    public int[] CellIndexOfUnit = Array.Empty<int>();

    readonly float _inverseCellSize;
    readonly int[] _nextFreeSlotInCell;

    public SpatialGrid(float worldWidth, float worldHeight, float cellSize)
    {
        CellSize = cellSize;
        _inverseCellSize = 1f / cellSize;
        ColumnCount = Math.Max(1, (int)MathF.Ceiling(worldWidth / cellSize));
        RowCount = Math.Max(1, (int)MathF.Ceiling(worldHeight / cellSize));
        CellStartOffsets = new int[ColumnCount * RowCount + 1];
        _nextFreeSlotInCell = new int[ColumnCount * RowCount];
    }

    /// <summary>The cell that contains the position. Positions outside the world are put in the nearest edge cell.</summary>
    public int CellIndexAt(float positionX, float positionY)
    {
        int column = Math.Clamp((int)(positionX * _inverseCellSize), 0, ColumnCount - 1);
        int row = Math.Clamp((int)(positionY * _inverseCellSize), 0, RowCount - 1);
        return row * ColumnCount + column;
    }

    /// <param name="isAlive">When given, units whose entry is 0 are left out of the grid (dead slots).</param>
    /// <param name="teams">When given, the sorted copies of position and team are filled too (used by the target search).</param>
    public void Build(float[] positionsX, float[] positionsY, int unitCount, byte[]? isAlive = null, byte[]? teams = null)
    {
        if (UnitIndicesSortedByCell.Length < unitCount)
        {
            UnitIndicesSortedByCell = new int[unitCount];
            CellIndexOfUnit = new int[unitCount];
            if (teams is not null)
            {
                SortedPositionX = new float[unitCount];
                SortedPositionY = new float[unitCount];
                SortedTeam = new byte[unitCount];
            }
        }

        Array.Clear(CellStartOffsets);
        var cellIndexOfUnit = CellIndexOfUnit;
        var cellStartOffsets = CellStartOffsets;

        // Step 1: count how many units are in each cell.
        for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
        {
            if (isAlive is not null && isAlive[unitIndex] == 0)
                continue;

            int cellIndex = CellIndexAt(positionsX[unitIndex], positionsY[unitIndex]);
            cellIndexOfUnit[unitIndex] = cellIndex;
            cellStartOffsets[cellIndex + 1]++;
        }

        // Step 2: add the counts up, so each cell knows where its units start.
        for (int cellIndex = 0; cellIndex < _nextFreeSlotInCell.Length; cellIndex++)
            cellStartOffsets[cellIndex + 1] += cellStartOffsets[cellIndex];

        // Step 3: put every unit into the next free slot of its cell.
        Array.Copy(cellStartOffsets, _nextFreeSlotInCell, _nextFreeSlotInCell.Length);
        var unitIndicesSortedByCell = UnitIndicesSortedByCell;
        for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
        {
            if (isAlive is not null && isAlive[unitIndex] == 0)
                continue;

            int slot = _nextFreeSlotInCell[cellIndexOfUnit[unitIndex]]++;
            unitIndicesSortedByCell[slot] = unitIndex;
            if (teams is not null)
            {
                SortedPositionX[slot] = positionsX[unitIndex];
                SortedPositionY[slot] = positionsY[unitIndex];
                SortedTeam[slot] = teams[unitIndex];
            }
        }
    }
}
