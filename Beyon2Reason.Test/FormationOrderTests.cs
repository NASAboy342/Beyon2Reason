using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>A drawn formation: every unit walks to its own place, the pairing is crossing-free, and the result is the same on any thread count.</summary>
public class FormationOrderTests
{
    static int Raider => TypeIndex("raider");

    static (float[] X, float[] Y) HorizontalLine(int count, float startX, float y, float spacing) =>
        (Enumerable.Range(0, count).Select(index => startX + index * spacing).ToArray(), Enumerable.Repeat(y, count).ToArray());

    static List<int> AddRaiderColumn(SimulationWorld world, int count, float x, float startY, float spacing = 20f)
    {
        var unitIndices = new List<int>();
        for (int index = 0; index < count; index++)
            unitIndices.Add(world.AddUnit(Raider, 0, x, startY + index * spacing));
        return unitIndices;
    }

    [Test]
    public void EveryUnit_StopsAtItsOwnPlaceOfTheDrawnLine()
    {
        var world = Create();
        var unitIndices = AddRaiderColumn(world, 10, 300f, 300f);
        var (slotX, slotY) = HorizontalLine(10, 800f, 900f, 30f);

        int ordered = world.IssueFormationOrder(unitIndices, slotX, slotY);
        Advance(world, 900);

        Assert.That(ordered, Is.EqualTo(10));
        foreach (int unitIndex in unitIndices)
        {
            Assert.That(world.IsSettled(unitIndex), Is.True, $"unit {unitIndex} settled");
            Assert.That(world.HasFormationSlot(unitIndex), Is.True);
            float nearestSlotDistance = Enumerable.Range(0, 10).Min(slotIndex =>
                MathF.Sqrt(MathF.Pow(world.GetPositionX(unitIndex) - slotX[slotIndex], 2) + MathF.Pow(world.GetPositionY(unitIndex) - slotY[slotIndex], 2)));
            Assert.That(nearestSlotDistance, Is.LessThanOrEqualTo(SimulationWorld.FormationArrivalRadius + 0.5f), "each unit stands on a place of the line");
        }
    }

    [Test]
    public void TheUnitsTakeEachPlaceOnlyOnce_SoTheyEndUpSpreadAlongTheLine()
    {
        var world = Create();
        var unitIndices = AddRaiderColumn(world, 12, 300f, 300f);
        var (slotX, slotY) = HorizontalLine(12, 800f, 900f, 30f);

        world.IssueFormationOrder(unitIndices, slotX, slotY);
        Advance(world, 1000);

        var finalXPositions = unitIndices.Select(unitIndex => world.GetPositionX(unitIndex)).OrderBy(x => x).ToList();
        for (int index = 1; index < finalXPositions.Count; index++)
            Assert.That(finalXPositions[index] - finalXPositions[index - 1], Is.GreaterThan(20f), "neighbours in the line are a full spacing apart");
    }

    [Test]
    public void UnitsAreMatchedWithoutCrossing_TheLeftmostUnitTakesTheLeftmostPlace()
    {
        var world = Create();
        int leftUnit = world.AddUnit(Raider, 0, 400f, 500f);
        int rightUnit = world.AddUnit(Raider, 0, 600f, 500f);

        world.IssueFormationOrder(new[] { rightUnit, leftUnit }, new[] { 500f, 560f }, new[] { 1000f, 1000f });

        Assert.That(world.GetOrderDestinationX(leftUnit), Is.EqualTo(500f));
        Assert.That(world.GetOrderDestinationX(rightUnit), Is.EqualTo(560f));
    }

    [Test]
    public void WithMorePlacesThanUnits_AnEvenlySpreadPartIsUsed_AndWithFewerPlacesPlacesAreShared()
    {
        var world = Create();
        var unitIndices = AddRaiderColumn(world, 2, 300f, 300f);

        world.IssueFormationOrder(unitIndices, new[] { 100f, 200f, 300f, 400f }, new[] { 900f, 900f, 900f, 900f });
        float[] destinations = unitIndices.Select(unitIndex => world.GetOrderDestinationX(unitIndex)).OrderBy(x => x).ToArray();
        Assert.That(destinations, Is.EqualTo(new[] { 100f, 300f }), "every second place");

        world.IssueFormationOrder(unitIndices, new[] { 700f }, new[] { 900f });
        Assert.That(unitIndices.Select(unitIndex => world.GetOrderDestinationX(unitIndex)), Is.All.EqualTo(700f), "one place is shared by both");
    }

    [Test]
    public void ABuildingAndADeadAndAnUnknownUnit_AreSkipped()
    {
        var world = CreateWithCombat();
        int raider = world.AddUnit(Raider, 0, 300f, 300f);
        int solar = world.AddUnit(TypeIndex("solarCollector"), 0, 400f, 400f);

        int ordered = world.IssueFormationOrder(new[] { raider, solar, 999, -1 }, new[] { 800f }, new[] { 800f });

        Assert.That(ordered, Is.EqualTo(1));
        Assert.That(world.GetOrderKind(solar), Is.EqualTo(Beyon2Reason.Enums.OrderKind.None));
    }

    [Test]
    public void NoPlaces_ADifferentNumberOfXAndY_OrAPlaceOutsideTheWorld_IsRefused()
    {
        var world = Create();
        int raider = world.AddUnit(Raider, 0, 300f, 300f);

        Assert.Throws<ArgumentException>(() => world.IssueFormationOrder(new[] { raider }, Array.Empty<float>(), Array.Empty<float>()));
        Assert.Throws<ArgumentException>(() => world.IssueFormationOrder(new[] { raider }, new[] { 1f, 2f }, new[] { 1f }));
        Assert.Throws<ArgumentException>(() => world.IssueFormationOrder(new[] { raider }, new[] { -5f }, new[] { 10f }));
        Assert.Throws<ArgumentException>(() => world.IssueFormationOrder(new[] { raider }, new[] { 10f }, new[] { Rules.MapHeight + 1f }));
    }

    [Test]
    public void ANewPlainMoveOrder_EndsTheFormationSlot()
    {
        var world = Create();
        int raider = world.AddUnit(Raider, 0, 300f, 300f);
        world.IssueFormationOrder(new[] { raider }, new[] { 800f }, new[] { 800f });

        world.IssueMoveOrder(new[] { raider }, 100f, 100f);

        Assert.That(world.HasFormationSlot(raider), Is.False);
    }

    [Test]
    public void AFormationAroundAnObstacle_StillArrives()
    {
        var world = Create();
        world.AddObstacle(600f, 600f, 150f);
        var unitIndices = AddRaiderColumn(world, 6, 300f, 450f);
        var (slotX, slotY) = HorizontalLine(6, 800f, 800f, 30f);

        world.IssueFormationOrder(unitIndices, slotX, slotY);
        Advance(world, 1500);

        Assert.That(unitIndices.Count(unitIndex => world.IsSettled(unitIndex)), Is.EqualTo(6));
    }

    [Test]
    public void TheFormation_IsTheSameOnOneAndOnEightThreads()
    {
        ulong Run(int threads)
        {
            var world = Create(threads);
            var unitIndices = AddRaiderColumn(world, 200, 300f, 300f, spacing: 6f);
            var (slotX, slotY) = HorizontalLine(200, 400f, 1200f, 14f);
            world.IssueFormationOrder(unitIndices, slotX, slotY);
            Advance(world, 600);
            return world.ComputeStateHash();
        }

        Assert.That(Run(8), Is.EqualTo(Run(1)));
    }
}
