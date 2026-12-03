using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class SimulationWorldTests
{
    const float SecondsPerTick = 1f / 30f;

    static SimulationWorld RunWorld(uint seed, int unitCount, int tickCount, int maximumDegreeOfParallelism)
    {
        var world = new SimulationWorld(seed, unitCount, 1024f, 1024f, maximumDegreeOfParallelism);
        for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            world.AdvanceOneTick(SecondsPerTick);
        return world;
    }

    [Test]
    public void TheSameSeed_GivesTheSameStateHash()
    {
        ulong firstHash = RunWorld(7, 3000, 60, 1).ComputeStateHash();
        ulong secondHash = RunWorld(7, 3000, 60, 1).ComputeStateHash();

        Assert.That(secondHash, Is.EqualTo(firstHash));
    }

    [Test]
    public void TheDegreeOfParallelism_DoesNotChangeTheResult()
    {
        // 3000 units are 3 chunks, so the parallel run really does split the work.
        ulong hashOnOneThread = RunWorld(7, 3000, 60, 1).ComputeStateHash();

        ulong hashOnEightThreads = RunWorld(7, 3000, 60, 8).ComputeStateHash();

        Assert.That(hashOnEightThreads, Is.EqualTo(hashOnOneThread));
    }

    [Test]
    public void ADifferentSeed_GivesADifferentStateHash()
    {
        Assert.That(RunWorld(1, 1000, 10, 1).ComputeStateHash(), Is.Not.EqualTo(RunWorld(2, 1000, 10, 1).ComputeStateHash()));
    }

    [Test]
    public void Units_StayInsideTheWorld()
    {
        var world = RunWorld(3, 2000, 300, 4);

        for (int unitIndex = 0; unitIndex < world.UnitCount; unitIndex++)
        {
            Assert.That(world.GetPositionX(unitIndex), Is.InRange(0f, 1024f));
            Assert.That(world.GetPositionY(unitIndex), Is.InRange(0f, 1024f));
        }
    }

    [Test]
    public void SetUnitCount_WhenGrowing_KeepsTheExistingUnits_AndWhenShrinking_KeepsTheFirstOnes()
    {
        var world = new SimulationWorld(5, 100, 1024f, 1024f, 1);
        var stateBefore = Enumerable.Range(0, 100)
            .Select(unitIndex => (world.GetPositionX(unitIndex), world.GetPositionY(unitIndex), world.GetTeam(unitIndex)))
            .ToArray();

        world.SetUnitCount(5000);

        Assert.That(world.UnitCount, Is.EqualTo(5000));
        for (int unitIndex = 0; unitIndex < 100; unitIndex++)
            Assert.That((world.GetPositionX(unitIndex), world.GetPositionY(unitIndex), world.GetTeam(unitIndex)), Is.EqualTo(stateBefore[unitIndex]));

        world.SetUnitCount(10);
        Assert.That(world.UnitCount, Is.EqualTo(10));
        world.SetUnitCount(100);
        Assert.That(world.UnitCount, Is.EqualTo(100));
    }

    [Test]
    public void SetUnitCount_WithANegativeCount_Throws()
    {
        var world = new SimulationWorld(1, 10, 64f, 64f, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => world.SetUnitCount(-1));
    }

    [Test]
    public void AnEmptyWorld_AdvancesAndWritesASnapshotWithoutError()
    {
        var world = new SimulationWorld(1, 0, 64f, 64f, 1);
        var destination = new byte[SnapshotLayout.HeaderBytes];

        Assert.DoesNotThrow(() => world.AdvanceOneTick(SecondsPerTick));

        Assert.That(world.WriteSnapshot(destination, 0, SimulationFlags.None, 30), Is.EqualTo(SnapshotLayout.HeaderBytes));
    }

    [Test]
    public void Units_AreSpreadOverFourTeams()
    {
        var world = new SimulationWorld(1, 4000, 1024f, 1024f, 1);

        var teams = Enumerable.Range(0, world.UnitCount).Select(world.GetTeam).Distinct().OrderBy(team => team).ToArray();

        Assert.That(teams, Is.EqualTo(new byte[] { 0, 1, 2, 3 }));
    }

    [Test]
    public void TwoCloseUnits_GetEqualAndOppositeSeparationPushingThemApart()
    {
        // A tiny world with two units: look for a seed that spawns them 4 to 12 units apart (inside the separation radius of 16).
        for (uint seed = 1; seed < 500; seed++)
        {
            var world = new SimulationWorld(seed, 2, 20f, 20f, 1);
            float offsetX = world.GetPositionX(0) - world.GetPositionX(1);
            float offsetY = world.GetPositionY(0) - world.GetPositionY(1);
            float distance = MathF.Sqrt(offsetX * offsetX + offsetY * offsetY);
            if (distance < 4f || distance > 12f)
                continue;

            world.AdvanceOneTick(SecondsPerTick); // the separation is computed from the positions before the tick

            float firstSeparationX = world.GetSeparationVelocityX(0);
            float firstSeparationY = world.GetSeparationVelocityY(0);
            float secondSeparationX = world.GetSeparationVelocityX(1);
            float secondSeparationY = world.GetSeparationVelocityY(1);
            Assert.That(firstSeparationX * offsetX + firstSeparationY * offsetY, Is.GreaterThan(0f), "the first unit is pushed away from the second");
            Assert.That(secondSeparationX * offsetX + secondSeparationY * offsetY, Is.LessThan(0f), "the second unit is pushed away from the first");
            Assert.That(firstSeparationX, Is.EqualTo(-secondSeparationX).Within(1e-3f));
            Assert.That(firstSeparationY, Is.EqualTo(-secondSeparationY).Within(1e-3f));
            return;
        }

        Assert.Fail("no seed spawns a close pair");
    }

    [Test]
    public void TwoFarApartUnits_FeelNoSeparation()
    {
        var world = new SimulationWorld(1, 2, 4096f, 4096f, 1);

        world.AdvanceOneTick(SecondsPerTick);

        Assert.That(world.GetSeparationVelocityX(0), Is.Zero);
        Assert.That(world.GetSeparationVelocityY(1), Is.Zero);
    }

    [Test]
    public void TheSnapshot_HasTheDocumentedLayout()
    {
        var world = RunWorld(9, 1234, 5, 2);
        var destination = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];

        int writtenBytes = world.WriteSnapshot(destination, lastTickDurationMicroseconds: 777, flags: SimulationFlags.Paused, ticksPerSecond: 30);

        Assert.That(writtenBytes, Is.EqualTo(32 + 12 * 1234));
        var header = MemoryMarshal.Read<SnapshotHeader>(destination);
        Assert.That(header.Magic, Is.EqualTo(0x50414E53u));
        Assert.That(System.Text.Encoding.ASCII.GetString(destination, 0, 4), Is.EqualTo("SNAP"));
        Assert.That(header.TickNumber, Is.EqualTo(5u));
        Assert.That(header.UnitCount, Is.EqualTo(1234u));
        Assert.That(header.LastTickDurationMicroseconds, Is.EqualTo(777u));
        Assert.That(header.WorldWidth, Is.EqualTo(1024f));
        Assert.That(header.WorldHeight, Is.EqualTo(1024f));
        Assert.That(header.TicksPerSecond, Is.EqualTo(30u));
        Assert.That(header.Flags, Is.EqualTo((uint)SimulationFlags.Paused));

        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(destination.AsSpan(32, 1234 * 12));
        for (int unitIndex = 0; unitIndex < 1234; unitIndex += 111)
        {
            Assert.That(unitRecords[unitIndex].PositionX, Is.EqualTo(world.GetPositionX(unitIndex)));
            Assert.That(unitRecords[unitIndex].PositionY, Is.EqualTo(world.GetPositionY(unitIndex)));
            Assert.That(unitRecords[unitIndex].TeamAndSpareBits & 0xFF, Is.EqualTo((uint)world.GetTeam(unitIndex)));
        }
    }

    [Test]
    public void WriteSnapshot_IntoADestinationThatIsTooSmall_Throws()
    {
        var world = new SimulationWorld(1, 10, 64f, 64f, 1);

        Assert.Throws<ArgumentException>(() => world.WriteSnapshot(new byte[10], 0, SimulationFlags.None, 30));
    }

    [Test]
    public void Reset_WithANewSeed_SpawnsEveryUnitAgain()
    {
        var world = RunWorld(1, 500, 20, 1);
        ulong hashBeforeReset = world.ComputeStateHash();

        world.Reset(2);

        Assert.That(world.TickNumber, Is.EqualTo(0));
        Assert.That(world.ComputeStateHash(), Is.Not.EqualTo(hashBeforeReset));
        Assert.That(world.ComputeStateHash(), Is.EqualTo(new SimulationWorld(2, 500, 1024f, 1024f, 1).ComputeStateHash()));
    }
}
