using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class SimulationOrdersTests
{
    const float SecondsPerTick = 1f / 30f;

    static readonly IUnitDefinitionCatalog Catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
    static readonly int RaiderTypeIndex = Catalog.GetIndexOfIdentifier("raider");
    static readonly int SolarCollectorTypeIndex = Catalog.GetIndexOfIdentifier("solarCollector");

    static SimulationWorld CreateGameWorld(float worldSize = 1024f, int maximumDegreeOfParallelism = -1) =>
        new(1, 0, worldSize, worldSize, maximumDegreeOfParallelism, Catalog, IdleBehavior.Stand);

    static void AddScatteredRaiders(SimulationWorld world, int unitCount, float worldSize, int randomSeed)
    {
        var random = new Random(randomSeed);
        for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
            world.AddUnit(RaiderTypeIndex, 0, (float)random.NextDouble() * (worldSize - 1), (float)random.NextDouble() * (worldSize - 1));
    }

    static void Advance(SimulationWorld world, int tickCount)
    {
        for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            world.AdvanceOneTick(SecondsPerTick);
    }

    static float DistanceBetween(float firstX, float firstY, float secondX, float secondY) =>
        MathF.Sqrt((firstX - secondX) * (firstX - secondX) + (firstY - secondY) * (firstY - secondY));

    // ---- unit types ----

    [Test]
    public void AddUnit_StoresTheTypeTheTeamAndThePosition()
    {
        var world = CreateGameWorld();

        int unitIndex = world.AddUnit(RaiderTypeIndex, 3, 100f, 200f);

        Assert.That(unitIndex, Is.EqualTo(0));
        Assert.That(world.UnitCount, Is.EqualTo(1));
        Assert.That(world.GetUnitTypeIndex(unitIndex), Is.EqualTo(RaiderTypeIndex));
        Assert.That(world.GetTeam(unitIndex), Is.EqualTo(3));
        Assert.That((world.GetPositionX(unitIndex), world.GetPositionY(unitIndex)), Is.EqualTo((100f, 200f)));
        Assert.That(world.UnitTypeCount, Is.EqualTo(Catalog.Count));
    }

    [Test]
    public void AddUnit_WithBadArguments_ThrowsArgumentException()
    {
        var world = CreateGameWorld();

        Assert.Throws<ArgumentException>(() => world.AddUnit(-1, 0, 10f, 10f));
        Assert.Throws<ArgumentException>(() => world.AddUnit(Catalog.Count, 0, 10f, 10f));
        Assert.Throws<ArgumentException>(() => world.AddUnit(RaiderTypeIndex, 256, 10f, 10f));
        Assert.Throws<ArgumentException>(() => world.AddUnit(RaiderTypeIndex, 0, -1f, 10f));
        Assert.Throws<ArgumentException>(() => world.AddUnit(RaiderTypeIndex, 0, 10f, 1024f));
    }

    [Test]
    public void TheSnapshot_CarriesTheTeamInTheLowBitsAndTheUnitTypeInBitsEightToTwentyThree()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 2, 100f, 100f);
        world.AddUnit(SolarCollectorTypeIndex, 1, 300f, 300f);
        var buffer = new byte[SnapshotLayout.TotalSizeInBytes(2)];

        world.WriteSnapshot(buffer, 0, SimulationFlags.None, 30);

        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(buffer.AsSpan(SnapshotLayout.HeaderBytes));
        Assert.That(unitRecords[0].TeamAndSpareBits & 0xFF, Is.EqualTo(2u));
        Assert.That(unitRecords[0].TeamAndSpareBits >> SnapshotLayout.UnitTypeShift, Is.EqualTo((uint)RaiderTypeIndex));
        Assert.That(unitRecords[1].TeamAndSpareBits & 0xFF, Is.EqualTo(1u));
        Assert.That(unitRecords[1].TeamAndSpareBits >> SnapshotLayout.UnitTypeShift, Is.EqualTo((uint)SolarCollectorTypeIndex));
    }

    [Test]
    public void WithoutACatalog_TheWorldHasOneGenericType()
    {
        var world = new SimulationWorld(1, 10, 512f, 512f);

        Assert.That(world.UnitTypeCount, Is.EqualTo(1));
        Assert.That(world.GetUnitTypeIndex(0), Is.EqualTo(0));
    }

    // ---- idle behaviour ----

    [Test]
    public void InStandMode_UnitsWithoutAnOrderStayWhereTheyAre()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 500f, 500f);

        Advance(world, 120);

        Assert.That((world.GetPositionX(0), world.GetPositionY(0)), Is.EqualTo((500f, 500f)));
    }

    // ---- one unit ----

    [Test]
    public void AMoveOrder_WalksTheUnitToTheDestination_AndItStopsThere()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 100f);

        int unitsOrdered = world.IssueMoveOrder(null, 700f, 500f);
        Advance(world, 300); // a raider walks 100 units per second, the distance is about 640

        Assert.That(unitsOrdered, Is.EqualTo(1));
        Assert.That(world.GetOrderKind(0), Is.EqualTo(OrderKind.Move));
        Assert.That(world.IsSettled(0), Is.True);
        Assert.That(DistanceBetween(world.GetPositionX(0), world.GetPositionY(0), 700f, 500f), Is.LessThanOrEqualTo(SimulationWorld.ArrivalRadius + 1f));
    }

    [Test]
    public void AUnit_WalksAtTheSpeedOfItsType()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 500f);
        world.IssueMoveOrder(null, 900f, 500f);

        Advance(world, 30); // one second

        float distanceWalked = world.GetPositionX(0) - 100f;
        Assert.That(distanceWalked, Is.EqualTo(Catalog.GetByIdentifier("raider").Speed).Within(3f));
    }

    [Test]
    public void AnOrder_ToUnitsOfOtherTypes_MovesEachAtItsOwnSpeed()
    {
        var world = CreateGameWorld();
        int artilleryTypeIndex = Catalog.GetIndexOfIdentifier("artilleryTank");
        world.AddUnit(RaiderTypeIndex, 0, 100f, 300f);
        world.AddUnit(artilleryTypeIndex, 0, 100f, 700f);
        world.IssueMoveOrder(null, 900f, 500f);

        Advance(world, 30);

        float raiderProgress = world.GetPositionX(0) - 100f;
        float artilleryProgress = world.GetPositionX(1) - 100f;
        Assert.That(raiderProgress, Is.GreaterThan(artilleryProgress * 1.5f));
    }

    [Test]
    public void ABuilding_CannotBeOrderedToMove()
    {
        var world = CreateGameWorld();
        world.AddUnit(SolarCollectorTypeIndex, 0, 100f, 100f);

        int unitsOrdered = world.IssueMoveOrder(null, 700f, 500f);
        Advance(world, 30);

        Assert.That(unitsOrdered, Is.EqualTo(0));
        Assert.That(world.GetOrderKind(0), Is.EqualTo(OrderKind.None));
        Assert.That(world.GetPositionX(0), Is.EqualTo(100f));
    }

    [Test]
    public void OnlyTheListedUnits_GetTheOrder_AndMissingIndicesAreSkipped()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 100f);
        world.AddUnit(RaiderTypeIndex, 0, 200f, 100f);
        world.AddUnit(RaiderTypeIndex, 0, 300f, 100f);

        int unitsOrdered = world.IssueMoveOrder(new[] { 1, 99, -4 }, 700f, 500f);
        Advance(world, 30);

        Assert.That(unitsOrdered, Is.EqualTo(1));
        Assert.That(world.GetOrderKind(0), Is.EqualTo(OrderKind.None));
        Assert.That(world.GetOrderKind(1), Is.EqualTo(OrderKind.Move));
        Assert.That(world.GetPositionX(0), Is.EqualTo(100f));
        Assert.That(world.GetPositionY(1), Is.GreaterThan(100f));
    }

    [TestCase(-1f, 10f)]
    [TestCase(10f, 1024f)]
    [TestCase(float.NaN, 10f)]
    public void ADestinationOutsideTheWorld_ThrowsArgumentException(float destinationX, float destinationY)
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 100f);

        Assert.Throws<ArgumentException>(() => world.IssueMoveOrder(null, destinationX, destinationY));
    }

    [Test]
    public void ANewOrder_ReplacesTheOldOne_EvenForASettledUnit()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 100f);
        world.IssueMoveOrder(null, 300f, 100f);
        Advance(world, 150);
        Assert.That(world.IsSettled(0), Is.True);

        world.IssueMoveOrder(null, 300f, 600f);

        Assert.That(world.IsSettled(0), Is.False);
        Advance(world, 200);
        Assert.That(DistanceBetween(world.GetPositionX(0), world.GetPositionY(0), 300f, 600f), Is.LessThanOrEqualTo(SimulationWorld.ArrivalRadius + 1f));
    }

    // ---- obstacles ----

    [Test]
    public void AUnit_GoesAroundAWall_AndNeverEntersIt()
    {
        var world = CreateGameWorld();
        for (float wallY = 160f; wallY < 1024f; wallY += 24f)
            world.AddObstacle(512f, wallY, 20f); // a wall across the middle with an opening at the top
        world.AddUnit(RaiderTypeIndex, 0, 200f, 600f);
        world.IssueMoveOrder(null, 800f, 600f);

        for (int tickIndex = 0; tickIndex < 600; tickIndex++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            Assert.That(world.IsBlockedAt(world.GetPositionX(0), world.GetPositionY(0)), Is.False, $"inside the wall at tick {tickIndex}");
        }

        Assert.That(world.IsSettled(0), Is.True);
        Assert.That(DistanceBetween(world.GetPositionX(0), world.GetPositionY(0), 800f, 600f), Is.LessThanOrEqualTo(SimulationWorld.ArrivalRadius + 1f));
    }

    [Test]
    public void ADestinationInsideAnObstacle_BecomesTheNearestOpenPlace()
    {
        var world = CreateGameWorld();
        world.AddObstacle(600f, 600f, 80f);
        world.AddUnit(RaiderTypeIndex, 0, 100f, 600f);

        world.IssueMoveOrder(null, 600f, 600f);
        Advance(world, 400);

        Assert.That(world.IsBlockedAt(world.GetPositionX(0), world.GetPositionY(0)), Is.False);
        Assert.That(DistanceBetween(world.GetPositionX(0), world.GetPositionY(0), 600f, 600f), Is.LessThan(200f));
    }

    [Test]
    public void AnObstacleAddedWhileUnitsWalk_ChangesTheirWay()
    {
        var world = CreateGameWorld();
        world.AddUnit(RaiderTypeIndex, 0, 100f, 500f);
        world.IssueMoveOrder(null, 900f, 500f);
        Advance(world, 20);

        for (float wallY = 160f; wallY < 1024f; wallY += 24f)
            world.AddObstacle(512f, wallY, 20f);
        for (int tickIndex = 0; tickIndex < 700; tickIndex++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            Assert.That(world.IsBlockedAt(world.GetPositionX(0), world.GetPositionY(0)), Is.False);
        }

        Assert.That(DistanceBetween(world.GetPositionX(0), world.GetPositionY(0), 900f, 500f), Is.LessThanOrEqualTo(SimulationWorld.ArrivalRadius + 1f));
    }

    // ---- flow fields are shared ----

    [Test]
    public void AGroupOrder_BuildsOneFlowField_ForAllTheUnits()
    {
        var world = CreateGameWorld();
        AddScatteredRaiders(world, 500, 1024f, 3);

        world.IssueMoveOrder(null, 512f, 512f);

        Assert.That(world.FlowFieldCount, Is.EqualTo(1));
    }

    [Test]
    public void TheSameDestinationCell_ReusesTheFlowField_AndADifferentOneBuildsAnother()
    {
        var world = CreateGameWorld();
        AddScatteredRaiders(world, 10, 1024f, 3);

        world.IssueMoveOrder(new[] { 0, 1 }, 512f, 512f);
        world.IssueMoveOrder(new[] { 2, 3 }, 520f, 515f); // the same 32-unit cell
        Assert.That(world.FlowFieldCount, Is.EqualTo(1));

        world.IssueMoveOrder(new[] { 4 }, 100f, 900f);
        Assert.That(world.FlowFieldCount, Is.EqualTo(2));
    }

    [Test]
    public void MoreThanSixtyFourDestinations_DoNotThrow_TheOldestFieldIsDropped()
    {
        var world = CreateGameWorld(4096f);
        AddScatteredRaiders(world, 100, 4096f, 3);

        for (int destinationNumber = 0; destinationNumber < 70; destinationNumber++)
            world.IssueMoveOrder(new[] { destinationNumber }, 40f + destinationNumber * 50f, 2000f);
        Advance(world, 5);

        Assert.That(world.FlowFieldCount, Is.EqualTo(64));
    }

    // ---- a big group ----

    [Test]
    public void TenThousandUnits_MovingToOnePoint_AllArrive_WithoutPilingUp()
    {
        const int unitCount = 10_000;
        const float worldSize = 4096f;
        var world = CreateGameWorld(worldSize);
        AddScatteredRaiders(world, unitCount, worldSize, 5);

        world.IssueMoveOrder(null, 2048f, 2048f);
        Advance(world, 1200); // 40 seconds: the farthest unit is about 2900 units away and walks 100 per second

        int settledCount = Enumerable.Range(0, unitCount).Count(world.IsSettled);
        Assert.That(settledCount, Is.EqualTo(unitCount), "every unit should have stopped");

        // No pile: nobody stands closer than 4 units to another unit (units on top of each other would be at distance ~0).
        int unitsOnTopOfAnother = CountUnitsCloserThan(world, 4f);
        Assert.That(unitsOnTopOfAnother, Is.EqualTo(0));

        // The group gathered around the destination instead of staying where it started.
        float averageDistance = Enumerable.Range(0, unitCount)
            .Average(unitIndex => DistanceBetween(world.GetPositionX(unitIndex), world.GetPositionY(unitIndex), 2048f, 2048f));
        Assert.That(averageDistance, Is.LessThan(900f), "scattered over the world the average distance would be about 1560");
    }

    static int CountUnitsCloserThan(SimulationWorld world, float distance)
    {
        var spatialGrid = new SpatialGrid(world.Width, world.Height, SimulationWorld.CellSize);
        var positionsX = Enumerable.Range(0, world.UnitCount).Select(world.GetPositionX).ToArray();
        var positionsY = Enumerable.Range(0, world.UnitCount).Select(world.GetPositionY).ToArray();
        spatialGrid.Build(positionsX, positionsY, world.UnitCount);

        int count = 0;
        for (int unitIndex = 0; unitIndex < world.UnitCount; unitIndex++)
        {
            int column = spatialGrid.CellIndexOfUnit[unitIndex] % spatialGrid.ColumnCount;
            int row = spatialGrid.CellIndexOfUnit[unitIndex] / spatialGrid.ColumnCount;
            bool isTooClose = false;
            for (int neighbourRow = Math.Max(row - 1, 0); neighbourRow <= Math.Min(row + 1, spatialGrid.RowCount - 1) && !isTooClose; neighbourRow++)
            {
                for (int neighbourColumn = Math.Max(column - 1, 0); neighbourColumn <= Math.Min(column + 1, spatialGrid.ColumnCount - 1) && !isTooClose; neighbourColumn++)
                {
                    int cellIndex = neighbourRow * spatialGrid.ColumnCount + neighbourColumn;
                    for (int sortedIndex = spatialGrid.CellStartOffsets[cellIndex]; sortedIndex < spatialGrid.CellStartOffsets[cellIndex + 1]; sortedIndex++)
                    {
                        int otherUnitIndex = spatialGrid.UnitIndicesSortedByCell[sortedIndex];
                        if (otherUnitIndex != unitIndex && DistanceBetween(positionsX[unitIndex], positionsY[unitIndex], positionsX[otherUnitIndex], positionsY[otherUnitIndex]) < distance)
                        {
                            isTooClose = true;
                            break;
                        }
                    }
                }
            }
            if (isTooClose) count++;
        }
        return count;
    }

    // ---- determinism ----

    [Test]
    public void MoveOrders_GiveTheSameStateHash_OnOneThreadAndOnEight()
    {
        ulong RunWith(int maximumDegreeOfParallelism)
        {
            var world = CreateGameWorld(2048f, maximumDegreeOfParallelism);
            AddScatteredRaiders(world, 5000, 2048f, 11); // 5 chunks, so the parallel run really splits the work
            world.AddObstacle(1000f, 1000f, 150f);
            world.IssueMoveOrder(null, 1024f, 1024f);
            Advance(world, 400);
            world.IssueMoveOrder(new[] { 0, 1, 2, 3, 4, 100, 2000 }, 200f, 1800f);
            Advance(world, 200);
            return world.ComputeStateHash();
        }

        ulong hashOnOneThread = RunWith(1);
        ulong hashOnEightThreads = RunWith(8);

        Assert.That(hashOnEightThreads, Is.EqualTo(hashOnOneThread));
    }

    [Test]
    public void TheSameOrders_GiveTheSameStateHash_EveryTime()
    {
        ulong RunOnce()
        {
            var world = CreateGameWorld(1024f, 4);
            AddScatteredRaiders(world, 2000, 1024f, 2);
            world.IssueMoveOrder(null, 512f, 512f);
            Advance(world, 200);
            return world.ComputeStateHash();
        }

        ulong firstHash = RunOnce();
        ulong secondHash = RunOnce();

        Assert.That(secondHash, Is.EqualTo(firstHash));
    }
}
