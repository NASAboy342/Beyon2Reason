namespace Beyon2Reason.Services;

/// <summary>
/// A coarse grid over the world that says which cells units cannot enter (obstacles). It is much coarser than the
/// <see cref="SpatialGrid"/> because flow fields are computed over it: 4096 / 32 = 128 × 128 cells.
/// It is only changed by the tick thread, and never while the parallel passes of a tick are running.
/// </summary>
public sealed class NavigationGrid
{
    public int ColumnCount { get; }
    public int RowCount { get; }
    public float CellSize { get; }

    /// <summary>False until the first obstacle is added, so the movement code can skip its obstacle checks.</summary>
    public bool HasObstacles { get; private set; }

    readonly bool[] _isCellBlocked;
    readonly float _inverseCellSize;

    public NavigationGrid(float worldWidth, float worldHeight, float cellSize)
    {
        CellSize = cellSize;
        _inverseCellSize = 1f / cellSize;
        ColumnCount = Math.Max(1, (int)MathF.Ceiling(worldWidth / cellSize));
        RowCount = Math.Max(1, (int)MathF.Ceiling(worldHeight / cellSize));
        _isCellBlocked = new bool[ColumnCount * RowCount];
    }

    public int CellCount => _isCellBlocked.Length;

    public int CellIndexAt(float positionX, float positionY)
    {
        int column = Math.Clamp((int)(positionX * _inverseCellSize), 0, ColumnCount - 1);
        int row = Math.Clamp((int)(positionY * _inverseCellSize), 0, RowCount - 1);
        return row * ColumnCount + column;
    }

    public bool IsCellBlocked(int cellIndex) => _isCellBlocked[cellIndex];

    public bool IsBlockedAt(float positionX, float positionY) => _isCellBlocked[CellIndexAt(positionX, positionY)];

    /// <summary>Blocks every cell that the circle touches.</summary>
    public void BlockCircle(float centerX, float centerY, float radius)
    {
        if (!(radius > 0))
            throw new ArgumentException("The radius of an obstacle must be greater than 0.", nameof(radius));

        int firstColumn = Math.Clamp((int)((centerX - radius) * _inverseCellSize), 0, ColumnCount - 1);
        int lastColumn = Math.Clamp((int)((centerX + radius) * _inverseCellSize), 0, ColumnCount - 1);
        int firstRow = Math.Clamp((int)((centerY - radius) * _inverseCellSize), 0, RowCount - 1);
        int lastRow = Math.Clamp((int)((centerY + radius) * _inverseCellSize), 0, RowCount - 1);

        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                // The point of the cell that is closest to the circle's center decides whether the circle touches the cell.
                float nearestPointX = Math.Clamp(centerX, column * CellSize, (column + 1) * CellSize);
                float nearestPointY = Math.Clamp(centerY, row * CellSize, (row + 1) * CellSize);
                float offsetX = centerX - nearestPointX;
                float offsetY = centerY - nearestPointY;
                if (offsetX * offsetX + offsetY * offsetY < radius * radius)
                {
                    _isCellBlocked[row * ColumnCount + column] = true;
                    HasObstacles = true;
                }
            }
        }
    }

    /// <summary>
    /// The open cell closest to the position (the cell itself when it is open), searched ring by ring around it.
    /// Returns -1 when every cell is blocked.
    /// </summary>
    public int FindNearestOpenCellIndex(float positionX, float positionY)
    {
        int centerCellIndex = CellIndexAt(positionX, positionY);
        if (!_isCellBlocked[centerCellIndex])
            return centerCellIndex;

        int centerColumn = centerCellIndex % ColumnCount;
        int centerRow = centerCellIndex / ColumnCount;
        int largestRing = Math.Max(ColumnCount, RowCount);

        for (int ring = 1; ring <= largestRing; ring++)
        {
            int bestCellIndex = -1;
            float bestSquaredDistance = float.MaxValue;

            for (int row = centerRow - ring; row <= centerRow + ring; row++)
            {
                for (int column = centerColumn - ring; column <= centerColumn + ring; column++)
                {
                    bool isOnTheRing = Math.Abs(row - centerRow) == ring || Math.Abs(column - centerColumn) == ring;
                    if (!isOnTheRing || row < 0 || row >= RowCount || column < 0 || column >= ColumnCount)
                        continue;

                    int cellIndex = row * ColumnCount + column;
                    if (_isCellBlocked[cellIndex])
                        continue;

                    float offsetX = (column + 0.5f) * CellSize - positionX;
                    float offsetY = (row + 0.5f) * CellSize - positionY;
                    float squaredDistance = offsetX * offsetX + offsetY * offsetY;
                    if (squaredDistance < bestSquaredDistance)
                    {
                        bestSquaredDistance = squaredDistance;
                        bestCellIndex = cellIndex;
                    }
                }
            }

            if (bestCellIndex >= 0)
                return bestCellIndex;
        }
        return -1;
    }
}
