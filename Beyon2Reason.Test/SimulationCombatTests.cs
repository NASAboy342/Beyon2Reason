using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// Scripted numbers: a raider has 300 health and a laser of 25 damage, range 220, reload 0.8 s, projectile speed 800.
/// A solar collector has 380 health. An artillery tank has 260 health and a mortar of 140 damage, splash 60, range 700, reload 3 s,
/// projectile speed 350. Units scan for targets every 10 ticks (staggered by index) and fire when reloaded. One second is 30 ticks.
/// </summary>
public class SimulationCombatTests
{
    static int Raider => TypeIndex("raider");
    static int Solar => TypeIndex("solarCollector");
    static int Artillery => TypeIndex("artilleryTank");

    static int TicksUntilDead(SimulationWorld world, int unitIndex, int maximumTicks)
    {
        for (int tick = 1; tick <= maximumTicks; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            if (!world.IsAlive(unitIndex))
                return tick;
        }
        return int.MaxValue;
    }

    // ---- switching combat on ----

    [Test]
    public void WithCombatOff_ArmedUnitsDoNotShoot()
    {
        var world = Create(); // combat is off by default
        world.AddUnit(Raider, 0, 500f, 500f);
        world.AddUnit(Raider, 1, 600f, 500f);

        Advance(world, 300);

        Assert.That(world.GetHealth(0), Is.EqualTo(300f));
        Assert.That(world.GetHealth(1), Is.EqualTo(300f));
        Assert.That(world.ProjectileCount, Is.EqualTo(0));
    }

    [Test]
    public void ANewUnit_HasTheHealthOfItsType_AndIsAlive()
    {
        var world = CreateWithCombat();

        int raiderIndex = world.AddUnit(Raider, 0, 500f, 500f);

        Assert.That(world.IsAlive(raiderIndex), Is.True);
        Assert.That(world.GetHealth(raiderIndex), Is.EqualTo(300f));
        Assert.That(world.GetGeneration(raiderIndex), Is.EqualTo(0));
        Assert.That(world.IsAlive(99), Is.False);
        Assert.That(world.IsAlive(-1), Is.False);
    }

    // ---- range, time to kill, nearest ----

    [Test]
    public void OutOfRange_NobodyShoots()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        world.AddUnit(Raider, 1, 1000f, 500f); // 500 away, the range is 220

        Advance(world, 300);

        Assert.That(world.GetHealth(0), Is.EqualTo(300f));
        Assert.That(world.GetHealth(1), Is.EqualTo(300f));
        Assert.That(world.ProjectileCount, Is.EqualTo(0));
    }

    [Test]
    public void ARaider_KillsASolarCollector_AfterSixteenHits()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int solarIndex = world.AddUnit(Solar, 1, 600f, 500f);

        int deathTick = TicksUntilDead(world, solarIndex, 600);

        // 380 / 25 = 15.2, so 16 hits, one every 0.8 s = 24 ticks, the first one 4 ticks after the first shot (100 / 800 s).
        Assert.That(deathTick, Is.InRange(355, 395));
        Assert.That(world.GetKillCount(0), Is.EqualTo(1));
        Assert.That(world.GetKillCount(1), Is.EqualTo(0));
    }

    [Test]
    public void AUnit_ShootsTheNearestEnemy_FirstAndOnlyThat()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int nearIndex = world.AddUnit(Raider, 1, 600f, 500f);
        int farIndex = world.AddUnit(Raider, 1, 650f, 500f);

        Advance(world, 100);

        Assert.That(world.GetTargetUnit(0), Is.EqualTo(nearIndex));
        Assert.That(world.GetHealth(nearIndex), Is.LessThan(300f));
        Assert.That(world.GetHealth(farIndex), Is.EqualTo(300f));
    }

    [Test]
    public void ATieBetweenTwoEnemies_GoesToTheLowerIndex()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int firstIndex = world.AddUnit(Solar, 1, 600f, 500f);
        world.AddUnit(Solar, 1, 400f, 500f);

        Advance(world, 12);

        Assert.That(world.GetTargetUnit(0), Is.EqualTo(firstIndex));
    }

    [Test]
    public void UnitsOfTheSameTeam_NeverShootEachOther()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        world.AddUnit(Raider, 0, 520f, 500f);
        world.AddUnit(Raider, 0, 540f, 500f);

        Advance(world, 300);

        Assert.That(Enumerable.Range(0, 3).Select(world.GetHealth), Is.All.EqualTo(300f));
        Assert.That(world.ProjectileCount, Is.EqualTo(0));
    }

    [Test]
    public void ASiteUnderConstruction_CanBeShot_AndIsTheNearestTarget()
    {
        var world = CreateWithCombat();
        world.SetResources(1, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 1, 1000f, 1000f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("vehiclePlant"), 1100f, 1000f, out int siteIndex);
        int raiderIndex = world.AddUnit(Raider, 0, 1100f, 1100f); // 100 from the site, 141 from the commander

        Advance(world, 20);

        Assert.That(world.GetTargetUnit(raiderIndex), Is.EqualTo(siteIndex));
        Assert.That(world.GetHealth(siteIndex), Is.LessThan(2200f));
    }

    // ---- splash ----

    [Test]
    public void ASplashShot_HitsAWholeCluster_ButNeverFriends()
    {
        var world = CreateWithCombat();
        world.AddUnit(Artillery, 0, 900f, 1500f);
        int friendIndex = world.AddUnit(Solar, 0, 1515f, 1560f); // inside the splash of every impact, but a friend
        var clusterIndices = new[]
        {
            world.AddUnit(Solar, 1, 1500f, 1500f),
            world.AddUnit(Solar, 1, 1530f, 1500f),
            world.AddUnit(Solar, 1, 1500f, 1530f),
            world.AddUnit(Solar, 1, 1530f, 1530f),
        };

        Advance(world, 120);
        int deadAfterFourSeconds = clusterIndices.Count(clusterIndex => !world.IsAlive(clusterIndex));
        float healthOfFirstAfterFourSeconds = world.GetHealth(clusterIndices[0]);
        Advance(world, 280);

        Assert.That(deadAfterFourSeconds, Is.EqualTo(0), "the first shot has hit (140 damage each) but 380 health needs three");
        Assert.That(healthOfFirstAfterFourSeconds, Is.EqualTo(240f));
        Assert.That(clusterIndices.All(clusterIndex => !world.IsAlive(clusterIndex)), Is.True, "three shots kill all four");
        Assert.That(world.GetKillCount(0), Is.EqualTo(4));
        Assert.That(world.GetHealth(friendIndex), Is.EqualTo(380f));
    }

    [Test]
    public void AProjectile_WhoseTargetDied_ExplodesWhereItWasLastSeen()
    {
        var world = CreateWithCombat();
        int firstShooter = world.AddUnit(Artillery, 0, 700f, 1000f);
        world.AddUnit(Artillery, 0, 700f, 1000f); // second shooter, scans 3 ticks later
        world.AddUnit(Artillery, 0, 310f, 1000f); // far shooter: its projectile needs about 2 seconds
        int targetIndex = world.AddUnit(Raider, 1, 1000f, 1000f);
        int bystanderIndex = world.AddUnit(Solar, 1, 1040f, 1000f); // 40 from the target, farther from the near shooters, out of range of the far one

        Advance(world, 80); // 2.7 seconds: the target is dead, the last projectile has landed, nobody reloaded yet

        Assert.That(firstShooter, Is.EqualTo(0));
        Assert.That(world.IsAlive(targetIndex), Is.False);
        Assert.That(world.IsAlive(bystanderIndex), Is.False, "three splashes of 140 are 420, more than its 380 health: only possible if the third one still exploded");
        Assert.That(world.ProjectileCount, Is.EqualTo(0));
    }

    // ---- what a death does ----

    [Test]
    public void ADeadUnit_IsRemovedFromTheEconomy_ItsSpotIsFree_AndItLeavesAWreck()
    {
        var world = CreateWithCombat();
        float spotX = 4096f - Rules.MetalSpots[0].PositionX; // the mirrored spot of team 1
        float spotY = Rules.MetalSpots[0].PositionY;
        int extractorIndex = world.AddUnit(TypeIndex("metalExtractor"), 1, spotX, spotY);
        world.AddUnit(Raider, 0, spotX - 96f, spotY);
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(Rules.MetalSpots[0].MetalPerSecond));
        Assert.That(world.GetMetalStorage(1), Is.EqualTo(500 + 50));

        int deathTick = TicksUntilDead(world, extractorIndex, 900);

        Assert.That(deathTick, Is.LessThan(900));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(0).Within(1e-9));
        Assert.That(world.GetEnergyUpkeepPerSecond(1), Is.EqualTo(0).Within(1e-9));
        Assert.That(world.GetMetalStorage(1), Is.EqualTo(500));
        Assert.That(world.WreckCount, Is.EqualTo(1));
        Assert.That(world.GetWreckMetal(0), Is.EqualTo(25f), "half of the 50 metal the extractor cost");
        Assert.That((world.GetWreckPositionX(0), world.GetWreckPositionY(0)), Is.EqualTo((spotX, spotY)));

        world.AddUnit(TypeIndex("metalExtractor"), 1, spotX, spotY);
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(Rules.MetalSpots[0].MetalPerSecond), "the spot is free again");
    }

    [Test]
    public void ADeadSlot_IsReused_WithANewGeneration()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int solarIndex = world.AddUnit(Solar, 1, 600f, 500f);
        TicksUntilDead(world, solarIndex, 600);
        Assert.That(world.DeadUnitCount, Is.EqualTo(1));
        Assert.That(world.GetGeneration(solarIndex), Is.EqualTo(1));
        int unitCountBefore = world.UnitCount;

        int newIndex = world.AddUnit(Raider, 2, 1500f, 1500f);

        Assert.That(newIndex, Is.EqualTo(solarIndex));
        Assert.That(world.UnitCount, Is.EqualTo(unitCountBefore));
        Assert.That(world.DeadUnitCount, Is.EqualTo(0));
        Assert.That(world.IsAlive(newIndex), Is.True);
        Assert.That(world.GetHealth(newIndex), Is.EqualTo(300f));
        Assert.That(world.GetUnitTypeIndex(newIndex), Is.EqualTo(Raider));
        Assert.That(world.GetGeneration(newIndex), Is.EqualTo(1));
    }

    [Test]
    public void ADeadUnit_CannotBeGivenOrders()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int deadIndex = world.AddUnit(TypeIndex("constructionVehicle"), 1, 600f, 500f);
        TicksUntilDead(world, deadIndex, 1500);
        Assert.That(world.IsAlive(deadIndex), Is.False);

        Assert.That(world.IssueMoveOrder(new[] { deadIndex }, 1000f, 1000f), Is.EqualTo(0));
        Assert.That(world.TryIssueBuildOrder(new[] { deadIndex }, Solar, 620f, 500f, out _), Is.EqualTo(OrderRejection.NoBuilderCanDoIt));
        Assert.That(world.TryIssueAssistOrder(null, deadIndex), Is.EqualTo(OrderRejection.UnitDoesNotExist));
    }

    [Test]
    public void ADeadUnit_DoesNotPushTheLivingOnes_AndIsFlaggedInTheSnapshot()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int firstSolar = world.AddUnit(Solar, 1, 600f, 500f);
        world.AddUnit(Raider, 0, 500f, 520f);
        int secondSolar = world.AddUnit(Solar, 1, 600f, 500f); // the same place as the first
        Advance(world, 400);
        Assert.That(world.IsAlive(firstSolar) || world.IsAlive(secondSolar), Is.False, "both are dead by now");

        // One new unit takes one of the two free slots and stands exactly on the other dead one.
        int newUnitIndex = world.AddUnit(Raider, 2, 600f, 500f);
        int stillDeadIndex = newUnitIndex == firstSolar ? secondSolar : firstSolar;
        Assert.That(world.IsAlive(stillDeadIndex), Is.False);
        world.AdvanceOneTick(SecondsPerTick);

        Assert.That(world.GetSeparationVelocityX(newUnitIndex), Is.EqualTo(0f));
        Assert.That(world.GetSeparationVelocityY(newUnitIndex), Is.EqualTo(0f));

        var buffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];
        world.WriteSnapshot(buffer, 0, SimulationFlags.None, 30);
        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(buffer.AsSpan(SnapshotLayout.HeaderBytes));
        Assert.That(unitRecords[stillDeadIndex].TeamAndSpareBits & SnapshotLayout.DeadFlag, Is.Not.EqualTo(0u));
        Assert.That(unitRecords[newUnitIndex].TeamAndSpareBits & SnapshotLayout.DeadFlag, Is.EqualTo(0u));
    }

    [Test]
    public void ABuilder_DropsASiteThatWasDestroyed()
    {
        var world = CreateWithCombat();
        world.SetResources(1, 500, 500);
        int vehicleIndex = world.AddUnit(TypeIndex("constructionVehicle"), 1, 1000f, 1100f);
        world.TryIssueBuildOrder(new[] { vehicleIndex }, TypeIndex("vehiclePlant"), 1000f, 1000f, out int siteIndex);
        Advance(world, 10);
        float progressBefore = world.GetBuildProgress(siteIndex);
        Assert.That(world.GetBuildTarget(vehicleIndex), Is.EqualTo(siteIndex));
        for (int raiderNumber = 0; raiderNumber < 8; raiderNumber++)
            world.AddUnit(Raider, 0, 1100f + raiderNumber * 3f, 960f); // 100 from the site, 150 from the vehicle: the site is nearest

        int deathTick = TicksUntilDead(world, siteIndex, 900);
        world.AdvanceOneTick(SecondsPerTick);

        Assert.That(deathTick, Is.LessThan(900), "a site has the health of its type");
        Assert.That(progressBefore, Is.GreaterThan(0f));
        Assert.That(world.GetBuildTarget(vehicleIndex), Is.EqualTo(-1));
        Assert.That(world.GetMetalStock(1), Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void ADeadSite_FreesItsMetalSpot_AndLeavesNoWreck()
    {
        var world = CreateWithCombat();
        float spotX = 4096f - Rules.MetalSpots[0].PositionX;
        float spotY = Rules.MetalSpots[0].PositionY;
        world.SetResources(1, 500, 0); // no energy: the extractor never gets built
        int commanderIndex = world.AddUnit(TypeIndex("constructionVehicle"), 1, spotX, spotY + 60f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out int siteIndex);
        Assert.That(world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out _), Is.EqualTo(OrderRejection.NotOnFreeMetalSpot));
        for (int raiderNumber = 0; raiderNumber < 6; raiderNumber++)
            world.AddUnit(Raider, 0, spotX - 100f, spotY - raiderNumber * 3f);

        TicksUntilDead(world, siteIndex, 600);

        Assert.That(world.IsAlive(siteIndex), Is.False);
        Assert.That(world.WreckCount, Is.EqualTo(0), "an unfinished site leaves nothing");
        Assert.That(world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out _), Is.Not.EqualTo(OrderRejection.NotOnFreeMetalSpot));
    }

    [Test]
    public void AFactory_ThatDies_LosesItsQueue()
    {
        var world = CreateWithCombat();
        world.SetResources(1, 500, 500);
        int factoryIndex = world.AddUnit(TypeIndex("vehiclePlant"), 1, 1000f, 1000f);
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 5);
        for (int raiderNumber = 0; raiderNumber < 12; raiderNumber++)
            world.AddUnit(Raider, 0, 1100f + raiderNumber * 3f, 1000f);

        TicksUntilDead(world, factoryIndex, 1500);
        int unitCountAfterDeath = world.UnitCount;
        Advance(world, 700);

        Assert.That(world.IsAlive(factoryIndex), Is.False);
        Assert.That(world.GetProductionQueueLength(factoryIndex), Is.EqualTo(0));
        Assert.That(world.UnitCount, Is.EqualTo(unitCountAfterDeath), "nothing was produced after the factory died");
    }

    [Test]
    public void TheSnapshot_MarksASiteAsUnderConstruction()
    {
        var world = CreateWithCombat();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
        var buffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];

        world.WriteSnapshot(buffer, 0, SimulationFlags.None, 30);

        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(buffer.AsSpan(SnapshotLayout.HeaderBytes));
        Assert.That(unitRecords[siteIndex].TeamAndSpareBits & SnapshotLayout.UnderConstructionFlag, Is.Not.EqualTo(0u));
        Assert.That(unitRecords[commanderIndex].TeamAndSpareBits & SnapshotLayout.UnderConstructionFlag, Is.EqualTo(0u));
        Assert.That(unitRecords[siteIndex].TeamAndSpareBits & 0xFF, Is.EqualTo(0u), "the team is still in the low bits");
    }

    // ---- two armies ----

    static (ulong Hash, int KillsOfTeamZero, int KillsOfTeamOne, int DeadUnits, int Projectiles) FightBetweenArmies(int unitsPerTeam, int maximumDegreeOfParallelism, int tickCount)
    {
        var world = CreateWithCombat(maximumDegreeOfParallelism);
        var random = new Random(9);
        for (int unitNumber = 0; unitNumber < unitsPerTeam; unitNumber++)
        {
            world.AddUnit(Raider, 0, 1700f + (float)random.NextDouble() * 340f, 1800f + (float)random.NextDouble() * 500f);
            world.AddUnit(Raider, 1, 2056f + (float)random.NextDouble() * 340f, 1800f + (float)random.NextDouble() * 500f);
        }
        Advance(world, tickCount);
        return (world.ComputeStateHash(), world.GetKillCount(0), world.GetKillCount(1), world.DeadUnitCount, world.ProjectileCount);
    }

    [Test]
    public void TwoArmiesOfFiveThousand_GiveTheSameKillsAndState_OnOneThreadAndOnEight_AndEveryTime()
    {
        var onOneThread = FightBetweenArmies(5000, 1, 300);
        var onEightThreads = FightBetweenArmies(5000, 8, 300);
        var again = FightBetweenArmies(5000, 1, 300);

        TestContext.Progress.WriteLine($"5000 against 5000 after 10 seconds: team 0 killed {onOneThread.KillsOfTeamZero}, team 1 killed {onOneThread.KillsOfTeamOne}, {onOneThread.DeadUnits} dead slots");
        Assert.That(onEightThreads, Is.EqualTo(onOneThread));
        Assert.That(again, Is.EqualTo(onOneThread));
        Assert.That(onOneThread.KillsOfTeamZero, Is.GreaterThan(100), "both sides really fight");
        Assert.That(onOneThread.KillsOfTeamOne, Is.GreaterThan(100));
        Assert.That(onOneThread.DeadUnits, Is.EqualTo(onOneThread.KillsOfTeamZero + onOneThread.KillsOfTeamOne));
    }

    [Test]
    public void ADifferentArmy_GivesADifferentFight()
    {
        var firstFight = FightBetweenArmies(500, 2, 300);
        var smallerFight = FightBetweenArmies(400, 2, 300);

        Assert.That(smallerFight.Hash, Is.Not.EqualTo(firstFight.Hash));
    }
}
