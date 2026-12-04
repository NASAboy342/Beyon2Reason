using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>The meta word of a unit in the snapshot: team (0-7), type (8-23), health or progress in 63 steps (24-29), site (30), dead (31).</summary>
public class SnapshotBitsTests
{
    static uint[] WriteMetaWords(SimulationWorld world)
    {
        var buffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];
        world.WriteSnapshot(buffer, 0, SimulationFlags.None, 30);
        return MemoryMarshal.Cast<byte, UnitRecord>(buffer.AsSpan(SnapshotLayout.HeaderBytes)).ToArray().Select(unitRecord => unitRecord.TeamAndSpareBits).ToArray();
    }

    [TestCase(0f, 0u)]
    [TestCase(1f, 63u)]
    [TestCase(0.5f, 32u)]
    [TestCase(0.001f, 1u)]
    [TestCase(-3f, 0u)]
    [TestCase(7f, 63u)]
    public void EncodeFraction_RoundsUp_AndStaysInsideZeroToSixtyThree(float fraction, uint expectedSteps)
    {
        Assert.That(SnapshotLayout.EncodeFraction(fraction), Is.EqualTo(expectedSteps));
    }

    [Test]
    public void TheHelpers_ReadEveryFieldOfTheMetaWordWithoutTheOthers()
    {
        uint meta = 3u | (17u << SnapshotLayout.UnitTypeShift) | (40u << SnapshotLayout.FractionShift) | SnapshotLayout.UnderConstructionFlag;

        Assert.That(SnapshotLayout.TeamOf(meta), Is.EqualTo(3u));
        Assert.That(SnapshotLayout.UnitTypeOf(meta), Is.EqualTo(17u));
        Assert.That(SnapshotLayout.FractionOf(meta), Is.EqualTo(40u));
        Assert.That(meta & SnapshotLayout.DeadFlag, Is.EqualTo(0u));
    }

    [Test]
    public void WithCombatOff_EveryUnitShowsFullHealth_AndTheOtherFieldsAreIntact()
    {
        var world = Create();
        world.AddUnit(TypeIndex("raider"), 2, 100f, 100f);

        uint meta = WriteMetaWords(world)[0];

        Assert.That(SnapshotLayout.FractionOf(meta), Is.EqualTo(63u));
        Assert.That(SnapshotLayout.TeamOf(meta), Is.EqualTo(2u));
        Assert.That(SnapshotLayout.UnitTypeOf(meta), Is.EqualTo((uint)TypeIndex("raider")));
    }

    [Test]
    public void ADamagedUnit_ShowsItsHealthFraction()
    {
        var world = CreateWithCombat();
        world.AddUnit(TypeIndex("raider"), 0, 500f, 500f);
        int solarIndex = world.AddUnit(TypeIndex("solarCollector"), 1, 600f, 500f);
        Assert.That(SnapshotLayout.FractionOf(WriteMetaWords(world)[solarIndex]), Is.EqualTo(63u));

        Advance(world, 130); // about six hits of 25 on 380 health

        uint meta = WriteMetaWords(world)[solarIndex];
        Assert.That(SnapshotLayout.FractionOf(meta), Is.InRange(37u, 41u));
        Assert.That(world.GetHealth(solarIndex), Is.InRange(200f, 260f));
        Assert.That(SnapshotLayout.UnitTypeOf(meta), Is.EqualTo((uint)TypeIndex("solarCollector")));
        Assert.That(SnapshotLayout.TeamOf(meta), Is.EqualTo(1u));
        Assert.That(meta & SnapshotLayout.DeadFlag, Is.EqualTo(0u));
    }

    [Test]
    public void ASite_ShowsItsBuildProgress_AndTheSiteFlag()
    {
        var world = Create();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("solarCollector"), 520f, 500f, out int siteIndex);

        Advance(world, 130); // about half of the 260 ticks

        uint meta = WriteMetaWords(world)[siteIndex];
        Assert.That(meta & SnapshotLayout.UnderConstructionFlag, Is.Not.EqualTo(0u));
        Assert.That(SnapshotLayout.FractionOf(meta), Is.InRange(28u, 36u));
    }

    [Test]
    public void ADeadSlot_ShowsZero_AndTheDeadFlag()
    {
        var world = CreateWithCombat();
        world.AddUnit(TypeIndex("raider"), 0, 500f, 500f);
        int solarIndex = world.AddUnit(TypeIndex("solarCollector"), 1, 600f, 500f);
        Advance(world, 450);
        Assert.That(world.IsAlive(solarIndex), Is.False);

        uint meta = WriteMetaWords(world)[solarIndex];

        Assert.That(meta & SnapshotLayout.DeadFlag, Is.Not.EqualTo(0u));
        Assert.That(SnapshotLayout.FractionOf(meta), Is.EqualTo(0u));
    }
}
