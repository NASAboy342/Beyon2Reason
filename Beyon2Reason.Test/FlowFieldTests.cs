using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class FlowFieldTests
{
    const byte East = 0;
    const byte West = 4;
    const byte North = 6;

    static (NavigationGrid Grid, FlowField Field) Build(NavigationGrid navigationGrid, int destinationColumn, int destinationRow)
    {
        var flowField = new FlowField(navigationGrid);
        flowField.Rebuild(navigationGrid, destinationRow * navigationGrid.ColumnCount + destinationColumn);
        return (navigationGrid, flowField);
    }

    [Test]
    public void OnOpenGround_EveryCellPointsTowardsTheDestination()
    {
        var (grid, flowField) = Build(new NavigationGrid(320f, 320f, 32f), 5, 5);

        Assert.That(flowField.DirectionOfCell[5 * 10 + 5], Is.EqualTo(FlowField.NoDirection), "the destination itself");
        Assert.That(flowField.DirectionOfCell[5 * 10 + 2], Is.EqualTo(East), "a cell west of it walks east");
        Assert.That(flowField.DirectionOfCell[5 * 10 + 8], Is.EqualTo(West));
        Assert.That(flowField.DirectionOfCell[9 * 10 + 5], Is.EqualTo(North));
        Assert.That(flowField.DirectionOfCell[0], Is.EqualTo(1), "the top left corner walks diagonally south-east");
        Assert.That(grid.CellCount, Is.EqualTo(100));
    }

    [Test]
    public void FollowingTheDirections_FromAnyCell_ReachesTheDestination()
    {
        var (grid, flowField) = Build(new NavigationGrid(640f, 640f, 32f), 17, 3);

        for (int startCell = 0; startCell < grid.CellCount; startCell += 7)
        {
            int cell = startCell;
            int steps = 0;
            while (cell != flowField.DestinationCellIndex)
            {
                byte direction = flowField.DirectionOfCell[cell];
                Assert.That(direction, Is.Not.EqualTo(FlowField.NoDirection), $"cell {cell} has nowhere to go");
                cell += ((int)MathF.Round(FlowField.DirectionY[direction])) * grid.ColumnCount + (int)MathF.Round(FlowField.DirectionX[direction]);
                Assert.That(++steps, Is.LessThan(100), "the path loops");
            }
        }
    }

    [Test]
    public void AWall_MakesTheFieldGoAroundIt()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        for (int wallRow = 1; wallRow < 10; wallRow++)
            navigationGrid.BlockCircle(5 * 32f + 16f, wallRow * 32f + 16f, 5f); // a wall down column 5 from row 1 to row 9, open only in row 0
        var (grid, flowField) = Build(navigationGrid, 8, 5);

        // From the west side of the wall the way leads up to the opening in row 0 first, not straight east.
        int westOfTheWall = 5 * 10 + 2;
        Assert.That(flowField.DirectionOfCell[westOfTheWall], Is.Not.EqualTo(East));
        int cell = westOfTheWall;
        bool passedThroughTheOpening = false;
        for (int step = 0; step < 100 && cell != flowField.DestinationCellIndex; step++)
        {
            byte direction = flowField.DirectionOfCell[cell];
            Assert.That(direction, Is.Not.EqualTo(FlowField.NoDirection));
            cell += ((int)MathF.Round(FlowField.DirectionY[direction])) * grid.ColumnCount + (int)MathF.Round(FlowField.DirectionX[direction]);
            Assert.That(grid.IsCellBlocked(cell), Is.False, "the path walks into the wall");
            if (cell / grid.ColumnCount == 0 && cell % grid.ColumnCount == 5)
                passedThroughTheOpening = true;
        }
        Assert.That(cell, Is.EqualTo(flowField.DestinationCellIndex));
        Assert.That(passedThroughTheOpening, Is.True);
    }

    [Test]
    public void ADiagonalStep_NeverCutsTheCornerOfABlockedCell()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        navigationGrid.BlockCircle(5 * 32f + 16f, 4 * 32f + 16f, 5f); // blocks cell (5, 4) only
        var (_, flowField) = Build(navigationGrid, 6, 4);

        // Cell (5, 5) lies diagonally below-left of (6, 4)... the diagonal north-east step would cut the corner of the blocked cell (5, 4).
        byte direction = flowField.DirectionOfCell[5 * 10 + 5];

        Assert.That(direction, Is.Not.EqualTo(7), "north-east passes the blocked corner");
    }

    [Test]
    public void ACellWalledOffFromTheDestination_HasNoDirection()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        for (float wallY = 0f; wallY < 320f; wallY += 16f)
            navigationGrid.BlockCircle(160f, wallY, 20f); // a full wall across column 5
        var (_, flowField) = Build(navigationGrid, 8, 5);

        Assert.That(flowField.DirectionOfCell[5 * 10 + 1], Is.EqualTo(FlowField.NoDirection));
    }

    [Test]
    public void ACellInsideAnObstacle_PointsOutOfIt()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        navigationGrid.BlockCircle(5 * 32f + 16f, 5 * 32f + 16f, 5f); // only cell (5, 5)
        var (_, flowField) = Build(navigationGrid, 9, 5);

        byte direction = flowField.DirectionOfCell[5 * 10 + 5];

        Assert.That(direction, Is.Not.EqualTo(FlowField.NoDirection));
        Assert.That(FlowField.DirectionX[direction], Is.GreaterThan(0f), "towards the destination in the east");
    }

    [Test]
    public void TheDirectionVectors_AreUnitLength()
    {
        for (int direction = 0; direction < 8; direction++)
        {
            float length = MathF.Sqrt(FlowField.DirectionX[direction] * FlowField.DirectionX[direction] + FlowField.DirectionY[direction] * FlowField.DirectionY[direction]);
            Assert.That(length, Is.EqualTo(1f).Within(1e-5f));
        }
    }

    [Test]
    public void Rebuild_ForADifferentDestination_ReplacesTheDirections()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        var flowField = new FlowField(navigationGrid);

        flowField.Rebuild(navigationGrid, 5 * 10 + 8);
        byte directionTowardsTheEast = flowField.DirectionOfCell[5 * 10 + 2];
        flowField.Rebuild(navigationGrid, 5 * 10 + 0);

        Assert.That(directionTowardsTheEast, Is.EqualTo(East));
        Assert.That(flowField.DirectionOfCell[5 * 10 + 2], Is.EqualTo(West));
    }
}
