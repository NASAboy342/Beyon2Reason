using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class SpatialGridTests
{
    static (float[] PositionsX, float[] PositionsY) CreateRandomPositions(int unitCount, float worldSize, int randomSeed)
    {
        var random = new Random(randomSeed);
        var positionsX = new float[unitCount];
        var positionsY = new float[unitCount];
        for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
        {
            positionsX[unitIndex] = (float)random.NextDouble() * worldSize;
            positionsY[unitIndex] = (float)random.NextDouble() * worldSize;
        }
        return (positionsX, positionsY);
    }

    static float SquaredDistance(float[] positionsX, float[] positionsY, int firstUnitIndex, int secondUnitIndex)
    {
        float offsetX = positionsX[firstUnitIndex] - positionsX[secondUnitIndex];
        float offsetY = positionsY[firstUnitIndex] - positionsY[secondUnitIndex];
        return offsetX * offsetX + offsetY * offsetY;
    }

    [Test]
    public void Build_PutsEveryUnitInExactlyOneCell_AndInTheCellThatContainsIt()
    {
        var (positionsX, positionsY) = CreateRandomPositions(5000, 512f, 1);
        var grid = new SpatialGrid(512f, 512f, 16f);

        grid.Build(positionsX, positionsY, positionsX.Length);

        Assert.That(grid.CellStartOffsets[^1], Is.EqualTo(positionsX.Length));
        var unitWasListed = new bool[positionsX.Length];
        for (int cellIndex = 0; cellIndex < grid.ColumnCount * grid.RowCount; cellIndex++)
        {
            for (int sortedIndex = grid.CellStartOffsets[cellIndex]; sortedIndex < grid.CellStartOffsets[cellIndex + 1]; sortedIndex++)
            {
                int unitIndex = grid.UnitIndicesSortedByCell[sortedIndex];
                Assert.That(unitWasListed[unitIndex], Is.False, $"unit {unitIndex} is listed twice");
                unitWasListed[unitIndex] = true;
                Assert.That(grid.CellIndexAt(positionsX[unitIndex], positionsY[unitIndex]), Is.EqualTo(cellIndex));
            }
        }
        Assert.That(unitWasListed, Has.All.True);
    }

    [Test]
    public void SearchingTheNeighbourCells_FindsTheSameUnitsAsComparingEveryPair()
    {
        const float radius = 16f;
        var (positionsX, positionsY) = CreateRandomPositions(2000, 256f, 2); // dense: about 30 units in every block of 3 x 3 cells
        var grid = new SpatialGrid(256f, 256f, 16f);
        grid.Build(positionsX, positionsY, positionsX.Length);

        for (int unitIndex = 0; unitIndex < positionsX.Length; unitIndex += 37)
        {
            var unitsFoundByComparingEveryPair = new HashSet<int>();
            for (int otherUnitIndex = 0; otherUnitIndex < positionsX.Length; otherUnitIndex++)
            {
                if (otherUnitIndex != unitIndex && SquaredDistance(positionsX, positionsY, unitIndex, otherUnitIndex) < radius * radius)
                    unitsFoundByComparingEveryPair.Add(otherUnitIndex);
            }

            var unitsFoundThroughTheGrid = new HashSet<int>();
            int ownCellIndex = grid.CellIndexAt(positionsX[unitIndex], positionsY[unitIndex]);
            int ownColumn = ownCellIndex % grid.ColumnCount;
            int ownRow = ownCellIndex / grid.ColumnCount;
            for (int row = Math.Max(ownRow - 1, 0); row <= Math.Min(ownRow + 1, grid.RowCount - 1); row++)
            {
                for (int column = Math.Max(ownColumn - 1, 0); column <= Math.Min(ownColumn + 1, grid.ColumnCount - 1); column++)
                {
                    int neighbourCellIndex = row * grid.ColumnCount + column;
                    for (int sortedIndex = grid.CellStartOffsets[neighbourCellIndex]; sortedIndex < grid.CellStartOffsets[neighbourCellIndex + 1]; sortedIndex++)
                    {
                        int otherUnitIndex = grid.UnitIndicesSortedByCell[sortedIndex];
                        if (otherUnitIndex != unitIndex && SquaredDistance(positionsX, positionsY, unitIndex, otherUnitIndex) < radius * radius)
                            unitsFoundThroughTheGrid.Add(otherUnitIndex);
                    }
                }
            }

            Assert.That(unitsFoundThroughTheGrid, Is.EquivalentTo(unitsFoundByComparingEveryPair), $"neighbours of unit {unitIndex}");
        }
    }

    [Test]
    public void Build_PutsPositionsOutsideTheWorldInTheNearestEdgeCell()
    {
        var grid = new SpatialGrid(64f, 64f, 16f);
        var positionsX = new[] { -5f, 70f, 63.99f };
        var positionsY = new[] { 10f, 10f, 90f };

        Assert.DoesNotThrow(() => grid.Build(positionsX, positionsY, 3));

        Assert.That(grid.CellStartOffsets[^1], Is.EqualTo(3));
    }
}
