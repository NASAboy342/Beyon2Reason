using Beyon2Reason.Enums;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>The scale pass: spawning huge armies, the projectile budget, the tick phase timings and the sorted copies of the grid.</summary>
public class SimulationScaleTests
{
    // ---- SpawnArmies ----

    [Test]
    public void SpawnArmies_GivesEveryTeamTheSameNumberOfUnits_InAMixOfThreeTypes()
    {
        var world = CreateWithCombat();

        int added = world.SpawnArmies(2000, 1);

        Assert.That(added, Is.EqualTo(4000));
        Assert.That(world.UnitCount, Is.EqualTo(4000));
        foreach (int team in new[] { 0, 1 })
        {
            var types = Enumerable.Range(0, world.UnitCount).Where(unitIndex => world.GetTeam(unitIndex) == team).Select(world.GetUnitTypeIndex).ToList();
            Assert.That(types, Has.Count.EqualTo(2000));
            Assert.That(types.Count(typeIndex => typeIndex == TypeIndex("raider")) / 2000.0, Is.EqualTo(0.60).Within(0.04));
            Assert.That(types.Count(typeIndex => typeIndex == TypeIndex("assaultTank")) / 2000.0, Is.EqualTo(0.25).Within(0.04));
            Assert.That(types.Count(typeIndex => typeIndex == TypeIndex("artilleryTank")) / 2000.0, Is.EqualTo(0.15).Within(0.04));
        }
    }

    [Test]
    public void SpawnArmies_PutsEachArmyOnItsOwnSide_AndOrdersItToTheOtherStart()
    {
        var world = CreateWithCombat();

        world.SpawnArmies(1000, 1);

        for (int unitIndex = 0; unitIndex < world.UnitCount; unitIndex++)
        {
            bool isLeftArmy = world.GetTeam(unitIndex) == 0;
            Assert.That(world.GetPositionX(unitIndex), isLeftArmy ? Is.LessThan(2048f) : Is.GreaterThan(2048f));
            Assert.That(world.GetOrderKind(unitIndex), Is.EqualTo(OrderKind.Move));
        }
        Assert.That(world.FlowFieldCount, Is.EqualTo(2), "one flow field per army");
    }

    [Test]
    public void TheArmies_WalkTowardsEachOther_AndFight()
    {
        var world = CreateWithCombat();
        world.SpawnArmies(600, 3);
        double averageXBefore = Enumerable.Range(0, world.UnitCount).Where(unitIndex => world.GetTeam(unitIndex) == 0).Average(world.GetPositionX);

        Advance(world, 30 * 25);

        double averageXAfter = Enumerable.Range(0, world.UnitCount).Where(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 0).Average(world.GetPositionX);
        Assert.That(averageXAfter, Is.GreaterThan(averageXBefore + 500), "the left army marched right");
        Assert.That(world.GetKillCount(0) + world.GetKillCount(1), Is.GreaterThan(50), "and the armies met");
    }

    [Test]
    public void SpawnArmies_IsDeterministic_ForASeed_OnOneThreadAndOnEight()
    {
        ulong RunWith(int maximumDegreeOfParallelism, uint seed)
        {
            var world = CreateWithCombat(maximumDegreeOfParallelism);
            world.SpawnArmies(1500, seed);
            Advance(world, 600);
            return world.ComputeStateHash();
        }

        Assert.That(RunWith(8, 5), Is.EqualTo(RunWith(1, 5)));
        Assert.That(RunWith(1, 6), Is.Not.EqualTo(RunWith(1, 5)));
    }

    [Test]
    public void SpawnArmies_NeedsTheRulesAndAPositiveCount()
    {
        Assert.Throws<InvalidOperationException>(() => Create(withRules: false).SpawnArmies(10, 1));
        Assert.Throws<ArgumentException>(() => CreateWithCombat().SpawnArmies(0, 1));
    }

    // ---- the projectile budget ----

    [Test]
    public void AtMostTheBudgetOfProjectilesIsInTheAir_AndTheRestOfTheShotsAreCounted()
    {
        var world = CreateWithCombat();
        world.MaximumProjectileCount = 3;
        for (int raiderNumber = 0; raiderNumber < 40; raiderNumber++)
        {
            world.AddUnit(TypeIndex("raider"), 0, 1000f + raiderNumber % 10 * 6f, 1000f + raiderNumber / 10 * 6f);
            world.AddUnit(TypeIndex("raider"), 1, 1100f + raiderNumber % 10 * 6f, 1000f + raiderNumber / 10 * 6f);
        }

        int mostInTheAir = 0;
        for (int tick = 0; tick < 120; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            mostInTheAir = Math.Max(mostInTheAir, world.ProjectileCount);
        }

        Assert.That(mostInTheAir, Is.LessThanOrEqualTo(3));
        Assert.That(world.DroppedShotCount, Is.GreaterThan(0));
    }

    [Test]
    public void WithTheDefaultBudget_NoShotIsDropped_InANormalFight()
    {
        var world = CreateWithCombat();
        world.SpawnArmies(500, 1);

        Advance(world, 30 * 40);

        Assert.That(world.MaximumProjectileCount, Is.EqualTo(200_000));
        Assert.That(world.DroppedShotCount, Is.EqualTo(0));
    }

    // ---- timings ----

    [Test]
    public void TheTickPhaseTimings_CountTicksAndPhases_OnlyWhenSwitchedOn()
    {
        var world = CreateWithCombat();
        world.SpawnArmies(500, 1);
        Assert.That(world.Timings, Is.Null);
        Advance(world, 5); // off: nothing is measured, nothing breaks

        var timings = new TickPhaseTimings();
        world.Timings = timings;
        Advance(world, 20);

        Assert.That(timings.TickCount, Is.EqualTo(20));
        Assert.That(timings.SpatialGridBuild, Is.GreaterThan(0));
        Assert.That(timings.Separation, Is.GreaterThan(0));
        Assert.That(timings.Movement, Is.GreaterThan(0));
        Assert.That(timings.TargetSearch, Is.GreaterThan(0));
        Assert.That(timings.AverageMilliseconds(timings.Separation), Is.GreaterThan(0));

        timings.Reset();
        Assert.That(timings.TickCount, Is.EqualTo(0));
        Assert.That(timings.Separation, Is.EqualTo(0));
    }

    // ---- the sorted copies in the grid ----

    [Test]
    public void TheGrid_CanKeepSortedCopiesOfPositionAndTeam_InTheSameOrderAsTheUnitIndices()
    {
        var grid = new SpatialGrid(256f, 256f, 64f);
        float[] positionsX = { 10f, 200f, 70f, 12f, 130f };
        float[] positionsY = { 10f, 200f, 20f, 15f, 130f };
        byte[] teams = { 0, 1, 1, 0, 1 };
        byte[] isAlive = { 1, 1, 1, 0, 1 }; // unit 3 is dead

        grid.Build(positionsX, positionsY, 5, isAlive, teams);

        Assert.That(grid.SortedUnitCount, Is.EqualTo(4));
        for (int sortedIndex = 0; sortedIndex < grid.SortedUnitCount; sortedIndex++)
        {
            int unitIndex = grid.UnitIndicesSortedByCell[sortedIndex];
            Assert.That(unitIndex, Is.Not.EqualTo(3), "a dead unit is not in the grid");
            Assert.That(grid.SortedPositionX[sortedIndex], Is.EqualTo(positionsX[unitIndex]));
            Assert.That(grid.SortedPositionY[sortedIndex], Is.EqualTo(positionsY[unitIndex]));
            Assert.That(grid.SortedTeam[sortedIndex], Is.EqualTo(teams[unitIndex]));
        }
    }

    [Test]
    public void WithoutTeams_TheGridKeepsNoSortedCopies()
    {
        var grid = new SpatialGrid(256f, 256f, 64f);

        grid.Build(new[] { 10f, 20f }, new[] { 10f, 20f }, 2);

        Assert.That(grid.SortedPositionX, Is.Empty);
        Assert.That(grid.SortedTeam, Is.Empty);
        Assert.That(grid.SortedUnitCount, Is.EqualTo(2));
    }
}
