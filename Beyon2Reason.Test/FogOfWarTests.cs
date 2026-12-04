using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// Sight and radar. A raider sees 400 units, a radar tower detects 1500 and sees 200, a commander sees 450. Team 0 is the viewer.
/// The visibility is recomputed every 5 ticks, so the tests advance a few ticks before they look.
/// </summary>
public class FogOfWarTests
{
    static int Raider => TypeIndex("raider");
    static int RadarTower => TypeIndex("radarTower");

    static SimulationWorld WorldWithFog(int maximumDegreeOfParallelism = -1)
    {
        var world = CreateWithCombat(maximumDegreeOfParallelism);
        world.EnableFogOfWar(0);
        return world;
    }

    static UnitRecord[] WriteSnapshotRecords(SimulationWorld world)
    {
        var buffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];
        world.WriteSnapshot(buffer, 0, SimulationFlags.None, 30);
        return MemoryMarshal.Cast<byte, UnitRecord>(buffer.AsSpan(SnapshotLayout.HeaderBytes)).ToArray();
    }

    static void LetTheFogCatchUp(SimulationWorld world) => Advance(world, 6);

    // ---- what the snapshot shows ----

    [Test]
    public void OwnUnits_AreAlwaysShown_InFull()
    {
        var world = WorldWithFog();
        int ownIndex = world.AddUnit(Raider, 0, 500f, 500f);
        LetTheFogCatchUp(world);

        var record = WriteSnapshotRecords(world)[ownIndex];

        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.IsRadarDot(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.UnitTypeOf(record.TeamAndSpareBits), Is.EqualTo((uint)Raider));
        Assert.That((record.PositionX, record.PositionY), Is.EqualTo((500f, 500f)));
    }

    [Test]
    public void AnEnemyInSight_IsShownInFull()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        int enemyIndex = world.AddUnit(TypeIndex("assaultTank"), 1, 800f, 500f); // 300 away, the raider sees 400
        LetTheFogCatchUp(world);

        var record = WriteSnapshotRecords(world)[enemyIndex];

        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.IsRadarDot(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.TeamOf(record.TeamAndSpareBits), Is.EqualTo(1u));
        Assert.That(SnapshotLayout.UnitTypeOf(record.TeamAndSpareBits), Is.EqualTo((uint)TypeIndex("assaultTank")));
        Assert.That((record.PositionX, record.PositionY), Is.EqualTo((800f, 500f)));
    }

    [Test]
    public void AnEnemyOutOfSightAndRadar_IsHidden_AndItsPositionIsNotSent()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        int enemyIndex = world.AddUnit(Raider, 1, 1500f, 1500f);
        LetTheFogCatchUp(world);

        var record = WriteSnapshotRecords(world)[enemyIndex];

        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.True);
        Assert.That((record.PositionX, record.PositionY), Is.EqualTo((0f, 0f)), "nothing about where it is may leave the server");
        Assert.That(SnapshotLayout.UnitTypeOf(record.TeamAndSpareBits), Is.EqualTo(0u));
        Assert.That(SnapshotLayout.TeamOf(record.TeamAndSpareBits), Is.EqualTo(0u));
    }

    [Test]
    public void AnEnemyOnlyRadarCovers_IsAnAnonymousDot_WithItsRealPosition()
    {
        var world = WorldWithFog();
        world.AddUnit(RadarTower, 0, 500f, 500f);
        int enemyIndex = world.AddUnit(TypeIndex("heavyTank"), 1, 1400f, 500f); // 900 away: far beyond the sight of 200, inside the radar of 1500
        LetTheFogCatchUp(world);

        var record = WriteSnapshotRecords(world)[enemyIndex];

        Assert.That(SnapshotLayout.IsRadarDot(record.TeamAndSpareBits), Is.True);
        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.TeamOf(record.TeamAndSpareBits), Is.EqualTo(1u));
        Assert.That(SnapshotLayout.UnitTypeOf(record.TeamAndSpareBits), Is.EqualTo(0u), "radar does not tell what it is");
        Assert.That(SnapshotLayout.FractionOf(record.TeamAndSpareBits), Is.EqualTo(63u), "nor how hurt it is");
        Assert.That(record.PositionX, Is.EqualTo(1400f));
    }

    [Test]
    public void BeyondTheRadar_AnEnemyIsHiddenAgain()
    {
        var world = WorldWithFog();
        world.AddUnit(RadarTower, 0, 500f, 500f);
        int enemyIndex = world.AddUnit(Raider, 1, 2300f, 500f); // 1800 away, the radar reaches 1500
        LetTheFogCatchUp(world);

        Assert.That(SnapshotLayout.IsHidden(WriteSnapshotRecords(world)[enemyIndex].TeamAndSpareBits), Is.True);
    }

    [Test]
    public void AnEnemyThatWalksIntoSight_AppearsWithinAFewTicks()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        int enemyIndex = world.AddUnit(Raider, 1, 1300f, 500f);
        world.IssueMoveOrder(new[] { enemyIndex }, 600f, 500f); // raiders walk 100 units per second
        LetTheFogCatchUp(world);
        Assert.That(SnapshotLayout.IsHidden(WriteSnapshotRecords(world)[enemyIndex].TeamAndSpareBits), Is.True);

        Advance(world, 30 * 6); // 6 seconds: it is now about 700 units closer, well inside the 400 of sight

        var record = WriteSnapshotRecords(world)[enemyIndex];
        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.False);
        Assert.That(SnapshotLayout.UnitTypeOf(record.TeamAndSpareBits), Is.EqualTo((uint)Raider));
    }

    [Test]
    public void ABuildingSite_DoesNotSeeAnything_UntilItIsFinished()
    {
        var world = WorldWithFog();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 100f, 100f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, RadarTower, 120f, 100f, out int siteIndex);
        int enemyIndex = world.AddUnit(Raider, 1, 1000f, 100f); // 900 from the commander (sight 450): only a finished radar could reach it
        Advance(world, 30);
        Assert.That(world.GetBuildProgress(siteIndex), Is.LessThan(1f));
        Assert.That(SnapshotLayout.IsHidden(WriteSnapshotRecords(world)[enemyIndex].TeamAndSpareBits), Is.True);

        Advance(world, 30 * 12); // 1500 / 300 = 5 s of work

        Assert.That(world.GetBuildProgress(siteIndex), Is.EqualTo(1f));
        Assert.That(SnapshotLayout.IsRadarDot(WriteSnapshotRecords(world)[enemyIndex].TeamAndSpareBits), Is.True);
    }

    // ---- the map itself ----

    [Test]
    public void SightIsACircle_AndRadarIsBiggerThanSight()
    {
        var world = WorldWithFog();
        world.AddUnit(RadarTower, 0, 1024f, 1024f);
        LetTheFogCatchUp(world);

        Assert.That(world.GetFogState(0, 1024f, 1024f), Is.EqualTo(VisibilityMap.Visible));
        Assert.That(world.GetFogState(0, 1024f + 150f, 1024f), Is.EqualTo(VisibilityMap.Visible), "inside the sight of 200");
        Assert.That(world.GetFogState(0, 1024f + 800f, 1024f), Is.EqualTo(VisibilityMap.Radar), "outside the sight, inside the radar of 1500");
        Assert.That(world.GetFogState(0, 1024f + 1700f, 1024f), Is.EqualTo(VisibilityMap.Unexplored));
        Assert.That(world.GetFogState(0, 1024f + 800f, 1024f + 800f), Is.EqualTo(VisibilityMap.Radar), "diagonal: 1131 away");
        Assert.That(world.GetFogState(0, 1024f + 1100f, 1024f + 1100f), Is.EqualTo(VisibilityMap.Unexplored), "diagonal: 1556 away");
    }

    [Test]
    public void WhatWasSeen_StaysExplored_AfterTheUnitLeaves()
    {
        var world = WorldWithFog();
        int scoutIndex = world.AddUnit(Raider, 0, 500f, 500f);
        LetTheFogCatchUp(world);
        Assert.That(world.GetFogState(0, 500f, 500f), Is.EqualTo(VisibilityMap.Visible));

        world.IssueMoveOrder(new[] { scoutIndex }, 3000f, 500f);
        Advance(world, 30 * 20); // 2000 units away by now

        Assert.That(world.GetFogState(0, 500f, 500f), Is.EqualTo(VisibilityMap.Explored));
        Assert.That(world.GetFogState(0, 1500f, 3500f), Is.EqualTo(VisibilityMap.Unexplored), "never seen");
    }

    [Test]
    public void EachTeam_HasItsOwnMap()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        world.AddUnit(Raider, 1, 3000f, 3000f);
        LetTheFogCatchUp(world);

        Assert.That(world.GetFogState(0, 500f, 500f), Is.EqualTo(VisibilityMap.Visible));
        Assert.That(world.GetFogState(0, 3000f, 3000f), Is.EqualTo(VisibilityMap.Unexplored));
        Assert.That(world.GetFogState(1, 3000f, 3000f), Is.EqualTo(VisibilityMap.Visible));
        Assert.That(world.GetFogState(1, 500f, 500f), Is.EqualTo(VisibilityMap.Unexplored));
    }

    [Test]
    public void IsVisibleToTeam_KnowsOwnUnitsAndSeenEnemies()
    {
        var world = WorldWithFog();
        int ownIndex = world.AddUnit(Raider, 0, 500f, 500f);
        int nearEnemy = world.AddUnit(Raider, 1, 700f, 500f);
        int farEnemy = world.AddUnit(Raider, 1, 3000f, 3000f);
        LetTheFogCatchUp(world);

        Assert.That(world.IsVisibleToTeam(0, ownIndex), Is.True);
        Assert.That(world.IsVisibleToTeam(0, nearEnemy), Is.True);
        Assert.That(world.IsVisibleToTeam(0, farEnemy), Is.False);
        Assert.That(world.IsVisibleToTeam(1, nearEnemy), Is.True, "own unit of team 1");
    }

    // ---- fog off, setting it up ----

    [Test]
    public void WithoutFog_NothingIsHidden_AndEverythingIsVisible()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int farEnemy = world.AddUnit(Raider, 1, 3000f, 3000f);
        Advance(world, 10);

        var record = WriteSnapshotRecords(world)[farEnemy];

        Assert.That(world.FogViewerTeam, Is.Null);
        Assert.That(SnapshotLayout.IsHidden(record.TeamAndSpareBits), Is.False);
        Assert.That(record.PositionX, Is.EqualTo(3000f));
        Assert.That(world.IsVisibleToTeam(0, farEnemy), Is.True);
        Assert.That(world.GetFogState(0, 3000f, 3000f), Is.EqualTo(VisibilityMap.Visible));
    }

    [Test]
    public void DisablingTheFog_ShowsEverythingAgain()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        int farEnemy = world.AddUnit(Raider, 1, 3000f, 3000f);
        LetTheFogCatchUp(world);
        Assert.That(SnapshotLayout.IsHidden(WriteSnapshotRecords(world)[farEnemy].TeamAndSpareBits), Is.True);

        world.DisableFogOfWar();

        Assert.That(SnapshotLayout.IsHidden(WriteSnapshotRecords(world)[farEnemy].TeamAndSpareBits), Is.False);
    }

    [Test]
    public void EnableFogOfWar_NeedsRulesAndARealTeam()
    {
        Assert.Throws<InvalidOperationException>(() => Create(withRules: false).EnableFogOfWar(0));
        Assert.Throws<ArgumentException>(() => CreateWithCombat().EnableFogOfWar(7));
    }

    [Test]
    public void ADeadEnemy_StaysAMarkedDeadSlot_NotAHiddenOne()
    {
        var world = WorldWithFog();
        world.AddUnit(Raider, 0, 500f, 500f);
        int victimIndex = world.AddUnit(TypeIndex("solarCollector"), 1, 600f, 500f);
        for (int tick = 0; tick < 600 && world.IsAlive(victimIndex); tick++)
            world.AdvanceOneTick(SecondsPerTick);
        Assert.That(world.IsAlive(victimIndex), Is.False);

        uint meta = WriteSnapshotRecords(world)[victimIndex].TeamAndSpareBits;

        Assert.That(meta & SnapshotLayout.DeadFlag, Is.Not.EqualTo(0u));
        Assert.That(SnapshotLayout.IsHidden(meta), Is.False);
    }

    // ---- the fog frame ----

    [Test]
    public void TheFogFrame_PacksTwoBitsPerCell_AndRoundTrips()
    {
        var world = WorldWithFog();
        world.AddUnit(RadarTower, 0, 1000f, 1000f);
        LetTheFogCatchUp(world);

        string encoded = world.EncodeFogOfWar(0);
        byte[] packed = Convert.FromBase64String(encoded);

        Assert.That(world.FogColumnCount * world.FogRowCount, Is.EqualTo(128 * 128));
        Assert.That(packed, Has.Length.EqualTo(128 * 128 / 4));
        int visibleCount = 0;
        int radarCount = 0;
        for (int row = 0; row < world.FogRowCount; row++)
        {
            for (int column = 0; column < world.FogColumnCount; column++)
            {
                int cellIndex = row * world.FogColumnCount + column;
                int state = (packed[cellIndex / 4] >> (2 * (cellIndex % 4))) & 3;
                Assert.That(state, Is.EqualTo((int)world.GetFogState(0, (column + 0.5f) * 32f, (row + 0.5f) * 32f)));
                if (state == VisibilityMap.Visible) visibleCount++;
                if (state == VisibilityMap.Radar) radarCount++;
            }
        }
        Assert.That(visibleCount, Is.GreaterThan(50));
        Assert.That(radarCount, Is.GreaterThan(visibleCount * 10));
    }

    // ---- determinism ----

    static (ulong Hash, string Fog, byte[] Snapshot) RunFogGame(int maximumDegreeOfParallelism)
    {
        var world = WorldWithFog(maximumDegreeOfParallelism);
        world.SpawnArmies(1500, 4);
        Advance(world, 300);
        var snapshot = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];
        world.WriteSnapshot(snapshot, 0, SimulationFlags.None, 30);
        return (world.ComputeStateHash(), world.EncodeFogOfWar(0), snapshot);
    }

    [Test]
    public void FogGames_GiveTheSameMapAndTheSameSnapshot_OnOneThreadAndOnEight()
    {
        var onOneThread = RunFogGame(1);
        var onEightThreads = RunFogGame(8);

        Assert.That(onEightThreads.Hash, Is.EqualTo(onOneThread.Hash));
        Assert.That(onEightThreads.Fog, Is.EqualTo(onOneThread.Fog));
        Assert.That(onEightThreads.Snapshot, Is.EqualTo(onOneThread.Snapshot));
    }
}
