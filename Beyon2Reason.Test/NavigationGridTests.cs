using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class NavigationGridTests
{
    [Test]
    public void TheGrid_CoversTheWorldWithCellsOfTheGivenSize()
    {
        var navigationGrid = new NavigationGrid(4096f, 2048f, 32f);

        Assert.That(navigationGrid.ColumnCount, Is.EqualTo(128));
        Assert.That(navigationGrid.RowCount, Is.EqualTo(64));
        Assert.That(navigationGrid.CellCount, Is.EqualTo(128 * 64));
        Assert.That(navigationGrid.HasObstacles, Is.False);
    }

    [Test]
    public void CellIndexAt_PutsPositionsOutsideTheWorldInTheNearestEdgeCell()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);

        Assert.That(navigationGrid.CellIndexAt(-50f, -50f), Is.EqualTo(0));
        Assert.That(navigationGrid.CellIndexAt(5000f, 5000f), Is.EqualTo(10 * 10 - 1));
        Assert.That(navigationGrid.CellIndexAt(40f, 70f), Is.EqualTo(2 * 10 + 1));
    }

    [Test]
    public void BlockCircle_BlocksTheCellsItTouchesAndNoOthers()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);

        navigationGrid.BlockCircle(160f, 160f, 10f); // around the corner shared by four cells

        Assert.That(navigationGrid.HasObstacles, Is.True);
        Assert.That(navigationGrid.IsBlockedAt(150f, 150f), Is.True);
        Assert.That(navigationGrid.IsBlockedAt(170f, 170f), Is.True);
        Assert.That(navigationGrid.IsBlockedAt(120f, 150f), Is.False);
        Assert.That(navigationGrid.IsBlockedAt(200f, 200f), Is.False);
    }

    [Test]
    public void BlockCircle_WithARadiusThatIsNotPositive_ThrowsArgumentException()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);

        Assert.Throws<ArgumentException>(() => navigationGrid.BlockCircle(100f, 100f, 0f));
        Assert.Throws<ArgumentException>(() => navigationGrid.BlockCircle(100f, 100f, -3f));
    }

    [Test]
    public void FindNearestOpenCellIndex_OfAnOpenCell_IsThatCell()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);

        Assert.That(navigationGrid.FindNearestOpenCellIndex(100f, 100f), Is.EqualTo(navigationGrid.CellIndexAt(100f, 100f)));
    }

    [Test]
    public void FindNearestOpenCellIndex_InsideAnObstacle_ReturnsAnOpenCellNextToIt()
    {
        var navigationGrid = new NavigationGrid(320f, 320f, 32f);
        navigationGrid.BlockCircle(160f, 160f, 70f);

        int cellIndex = navigationGrid.FindNearestOpenCellIndex(160f, 160f);

        Assert.That(cellIndex, Is.GreaterThanOrEqualTo(0));
        Assert.That(navigationGrid.IsCellBlocked(cellIndex), Is.False);
    }

    [Test]
    public void FindNearestOpenCellIndex_WhenEverythingIsBlocked_ReturnsMinusOne()
    {
        var navigationGrid = new NavigationGrid(64f, 64f, 32f);
        navigationGrid.BlockCircle(32f, 32f, 200f);

        Assert.That(navigationGrid.FindNearestOpenCellIndex(10f, 10f), Is.EqualTo(-1));
    }
}
