using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class SimulationServiceTests
{
    static SimulationService CreateService(int unitCount = 500, int maximumUnitCount = 5000) =>
        new(new SimulationOptions
        {
            InitialUnitCount = unitCount,
            MaximumUnitCount = maximumUnitCount,
            TicksPerSecond = 60,
            WorldSize = 512f,
            MaximumDegreeOfParallelism = 2,
        });

    /// <summary>Waits for a snapshot newer than <paramref name="afterSequenceNumber"/> and returns its header.</summary>
    static async Task<SnapshotHeader> WaitForNextHeader(ISimulationService service, long afterSequenceNumber)
    {
        await service.WaitForSnapshotAsync(afterSequenceNumber, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(service.TryAcquireLatestSnapshot(afterSequenceNumber, out var lease), Is.True);
        using (lease)
            return MemoryMarshal.Read<SnapshotHeader>(lease.Data.Span);
    }

    static long LatestSequenceNumber(ISimulationService service)
    {
        Assert.That(service.TryAcquireLatestSnapshot(0, out var lease), Is.True);
        using (lease)
            return lease.SequenceNumber;
    }

    [Test]
    public async Task WithASubscriber_SnapshotsKeepComing_WithAdvancingTicks()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        var firstHeader = await WaitForNextHeader(service, 0);
        var laterHeader = await WaitForNextHeader(service, LatestSequenceNumber(service));

        Assert.That(laterHeader.TickNumber, Is.GreaterThan(firstHeader.TickNumber));
        Assert.That(laterHeader.UnitCount, Is.EqualTo(500u));
        Assert.That(laterHeader.TicksPerSecond, Is.EqualTo(60u));
    }

    [Test]
    public async Task WithoutSubscribers_TheTickThreadSleeps()
    {
        using var service = CreateService();
        using (service.Subscribe())
            await WaitForNextHeader(service, 0);
        await Task.Delay(100); // give the tick thread time to notice that the last subscriber left
        long sequenceNumberWhenAlone = LatestSequenceNumber(service);

        await Task.Delay(250);

        Assert.That(LatestSequenceNumber(service), Is.EqualTo(sequenceNumberWhenAlone), "no ticks while nobody watches");
    }

    [Test]
    public async Task SetUnitCount_IsVisibleInTheNextSnapshots()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        await WaitForNextHeader(service, 0);

        service.SetUnitCount(1234);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        long lastSeenSequenceNumber = LatestSequenceNumber(service);
        while (true)
        {
            var header = await WaitForNextHeader(service, lastSeenSequenceNumber);
            if (header.UnitCount == 1234u)
                break;
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "the unit count never changed");
            lastSeenSequenceNumber = LatestSequenceNumber(service);
        }
    }

    [TestCase(-1)]
    [TestCase(5001)]
    public void SetUnitCount_OutsideTheAllowedRange_ThrowsArgumentException(int unitCount)
    {
        using var service = CreateService();

        Assert.Throws<ArgumentException>(() => service.SetUnitCount(unitCount));
    }

    [Test]
    public async Task Pause_StopsTheTicks_AndFlagsTheSnapshot_AndResumeContinuesThem()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        await WaitForNextHeader(service, 0);

        service.Pause();

        // The command makes the tick publish once more, and that snapshot carries the paused flag.
        SnapshotHeader pausedHeader;
        long lastSeenSequenceNumber = LatestSequenceNumber(service);
        do
        {
            pausedHeader = await WaitForNextHeader(service, lastSeenSequenceNumber);
            lastSeenSequenceNumber = LatestSequenceNumber(service);
        } while ((pausedHeader.Flags & (uint)SimulationFlags.Paused) == 0);

        await Task.Delay(200);
        Assert.That(LatestSequenceNumber(service), Is.EqualTo(lastSeenSequenceNumber), "no snapshots while paused");

        service.Resume();
        var resumedHeader = await WaitForNextHeader(service, lastSeenSequenceNumber);
        Assert.That(resumedHeader.Flags & (uint)SimulationFlags.Paused, Is.Zero);
    }

    [Test]
    public async Task Reset_StartsTheTickCounterAgain()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        await WaitForNextHeader(service, 0);
        await Task.Delay(150);

        service.Reset();

        long lastSeenSequenceNumber = LatestSequenceNumber(service);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        SnapshotHeader header;
        do
        {
            header = await WaitForNextHeader(service, lastSeenSequenceNumber);
            lastSeenSequenceNumber = LatestSequenceNumber(service);
        } while (header.TickNumber > 3 && DateTime.UtcNow < deadline);
        Assert.That(header.TickNumber, Is.LessThanOrEqualTo(3u));
    }

    [Test]
    public async Task ALeasedSnapshot_IsNeverOverwritten()
    {
        using var service = CreateService(unitCount: 2000);
        using var subscription = service.Subscribe();
        await WaitForNextHeader(service, 0);
        Assert.That(service.TryAcquireLatestSnapshot(0, out var heldLease), Is.True);

        using (heldLease)
        {
            byte[] copyOfTheData = heldLease.Data.ToArray();
            long sequenceNumberWhenLeased = heldLease.SequenceNumber;

            for (int snapshotIndex = 0; snapshotIndex < 6; snapshotIndex++) // the ring would wrap around several times
                await WaitForNextHeader(service, LatestSequenceNumber(service));

            Assert.That(heldLease.Data.ToArray(), Is.EqualTo(copyOfTheData), "the leased buffer must stay intact");
            Assert.That(heldLease.SequenceNumber, Is.EqualTo(sequenceNumberWhenLeased));
        }
    }

    [Test]
    public async Task WhenEverySlotIsLeased_TheSimulationSkipsSnapshots_InsteadOfBlockingOrOverwriting()
    {
        using var service = CreateService(unitCount: 200);
        using var subscription = service.Subscribe();
        await WaitForNextHeader(service, 0);

        var leases = new List<SnapshotLease>();
        long lastLeasedSequenceNumber = 0;
        try
        {
            for (int leaseIndex = 0; leaseIndex < 4; leaseIndex++) // the ring has 4 slots: lease as many different snapshots as possible
            {
                await service.WaitForSnapshotAsync(lastLeasedSequenceNumber, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
                Assert.That(service.TryAcquireLatestSnapshot(lastLeasedSequenceNumber, out var lease), Is.True);
                leases.Add(lease);
                lastLeasedSequenceNumber = lease.SequenceNumber;
            }

            var copiesOfTheData = leases.Select(lease => lease.Data.ToArray()).ToList();
            await Task.Delay(200);

            for (int leaseIndex = 0; leaseIndex < leases.Count; leaseIndex++)
                Assert.That(leases[leaseIndex].Data.ToArray(), Is.EqualTo(copiesOfTheData[leaseIndex]), $"lease {leaseIndex} is intact");
        }
        finally
        {
            foreach (var lease in leases)
                lease.Dispose();
        }

        // Once the leases are released, the simulation publishes again.
        await WaitForNextHeader(service, lastLeasedSequenceNumber);
    }

    [Test]
    public void WaitForSnapshotAsync_HonoursCancellation()
    {
        using var service = CreateService();
        using var cancellationSource = new CancellationTokenSource(100);

        // Nobody is subscribed, so the tick thread never publishes: only the cancellation can end the wait.
        Assert.CatchAsync<OperationCanceledException>(async () => await service.WaitForSnapshotAsync(0, cancellationSource.Token));
    }

    [Test]
    public void GetInformation_DescribesTheSnapshotFormat()
    {
        using var service = CreateService();

        var information = service.GetInformation();

        Assert.That(information.SnapshotVersion, Is.EqualTo(1));
        Assert.That(information.HeaderBytes, Is.EqualTo(32));
        Assert.That(information.UnitBytes, Is.EqualTo(12));
        Assert.That(information.MaximumUnitCount, Is.EqualTo(5000));
        Assert.That(information.WorldWidth, Is.EqualTo(512f));
        Assert.That(information.TicksPerSecond, Is.EqualTo(60));
    }

    // ---- move orders ----

    static SimulationService CreateGameService(int unitCount) =>
        new(
            new SimulationOptions
            {
                InitialUnitCount = unitCount,
                MaximumUnitCount = 5000,
                TicksPerSecond = 60,
                WorldSize = 512f,
                MaximumDegreeOfParallelism = 2,
                IdleBehavior = IdleBehavior.Stand,
            },
            UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath()));

    static float FarthestUnitDistanceFrom(ReadOnlyMemory<byte> snapshotData, float pointX, float pointY)
    {
        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(snapshotData.Span.Slice(SnapshotLayout.HeaderBytes));
        float farthestDistance = 0f;
        foreach (var unitRecord in unitRecords)
        {
            float distance = MathF.Sqrt((unitRecord.PositionX - pointX) * (unitRecord.PositionX - pointX) + (unitRecord.PositionY - pointY) * (unitRecord.PositionY - pointY));
            farthestDistance = Math.Max(farthestDistance, distance);
        }
        return farthestDistance;
    }

    [TestCase(-1f, 10f)]
    [TestCase(10f, 512f)]
    [TestCase(600f, 10f)]
    public void MoveUnits_WithADestinationOutsideTheWorld_ThrowsArgumentException(float destinationX, float destinationY)
    {
        using var service = CreateGameService(10);

        Assert.Throws<ArgumentException>(() => service.MoveUnits(null, destinationX, destinationY));
    }

    [Test]
    public void MoveUnits_WithANegativeIndex_ThrowsArgumentException()
    {
        using var service = CreateGameService(10);

        Assert.Throws<ArgumentException>(() => service.MoveUnits(new[] { 1, -2 }, 100f, 100f));
    }

    [Test]
    public async Task MoveUnits_GathersTheUnitsAroundTheDestination_InTheSnapshots()
    {
        using var service = CreateGameService(40);
        using var subscription = service.Subscribe();
        long sequenceNumber = 0;
        await WaitForNextHeader(service, sequenceNumber);

        service.MoveUnits(null, 256f, 256f);

        // Units walk 54 world units per second at most, the world is 512 wide, so about ten seconds are enough.
        var timeout = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < timeout)
        {
            await service.WaitForSnapshotAsync(sequenceNumber, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(service.TryAcquireLatestSnapshot(sequenceNumber, out var lease), Is.True);
            using (lease)
            {
                sequenceNumber = lease.SequenceNumber;
                float farthestDistance = FarthestUnitDistanceFrom(lease.Data, 256f, 256f);
                if (farthestDistance < 100f)
                    return;
            }
        }
        Assert.Fail("the units never gathered around the destination");
    }

    // ---- start, build, assist, produce ----

    static SimulationService CreateGameServiceWithRules() =>
        new(
            new SimulationOptions
            {
                InitialUnitCount = 0,
                MaximumUnitCount = 5000,
                TicksPerSecond = 60,
                WorldSize = 4096f,
                MaximumDegreeOfParallelism = 2,
                IdleBehavior = IdleBehavior.Stand,
            },
            EconomyTestWorld.Catalog,
            new GameRulesService(EconomyTestWorld.Rules, EconomyTestWorld.Catalog));

    [Test]
    public void StartGame_WithoutTheDefinitionsOrRules_ThrowsInvalidOperationException()
    {
        using var serviceWithoutRules = CreateGameService(10);
        using var serviceWithoutAnything = CreateService();

        Assert.Throws<InvalidOperationException>(() => serviceWithoutRules.StartGame());
        Assert.Throws<InvalidOperationException>(() => serviceWithoutAnything.StartGame());
    }

    [Test]
    public void BuildStructure_WithBadArguments_ThrowsTheRightException()
    {
        using var service = CreateGameServiceWithRules();
        using var serviceWithoutCatalog = CreateService();

        Assert.Throws<ArgumentException>(() => service.BuildStructure(null, "doesNotExist", 100f, 100f));
        Assert.Throws<ArgumentException>(() => service.BuildStructure(null, "solarCollector", -1f, 100f));
        Assert.Throws<ArgumentException>(() => service.BuildStructure(null, "solarCollector", 100f, 9999f));
        Assert.Throws<ArgumentException>(() => service.BuildStructure(new[] { 0, -3 }, "solarCollector", 100f, 100f));
        Assert.Throws<InvalidOperationException>(() => serviceWithoutCatalog.BuildStructure(null, "solarCollector", 100f, 100f));
    }

    [Test]
    public void AssistConstruction_WithANegativeIndex_ThrowsArgumentException()
    {
        using var service = CreateGameServiceWithRules();

        Assert.Throws<ArgumentException>(() => service.AssistConstruction(null, -1));
        Assert.Throws<ArgumentException>(() => service.AssistConstruction(new[] { -1 }, 0));
    }

    [Test]
    public void QueueProduction_WithBadArguments_ThrowsArgumentException()
    {
        using var service = CreateGameServiceWithRules();

        Assert.Throws<ArgumentException>(() => service.QueueProduction(-1, "raider", 1));
        Assert.Throws<ArgumentException>(() => service.QueueProduction(0, "raider", 0));
        Assert.Throws<ArgumentException>(() => service.QueueProduction(0, "doesNotExist", 1));
    }

    [Test]
    public async Task StartGame_ThenBuildStructure_ShowTheCommandersAndTheSiteInTheSnapshots()
    {
        using var service = CreateGameServiceWithRules();
        using var subscription = service.Subscribe();
        long sequenceNumber = 0;
        Assert.That((await WaitForNextHeader(service, sequenceNumber)).UnitCount, Is.EqualTo(0u));

        service.StartGame(opponentAi: false, fogOfWar: false);
        service.BuildStructure(new[] { 0 }, "solarCollector", 540f, 2048f);

        var timeout = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < timeout)
        {
            await service.WaitForSnapshotAsync(sequenceNumber, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(service.TryAcquireLatestSnapshot(sequenceNumber, out var lease), Is.True);
            using (lease)
            {
                sequenceNumber = lease.SequenceNumber;
                if (ThirdUnitIsASolarCollector(lease.Data))
                    return;
            }
        }
        Assert.Fail("the commanders and the building site never showed up");
    }

    static bool ThirdUnitIsASolarCollector(ReadOnlyMemory<byte> snapshotData)
    {
        var header = MemoryMarshal.Read<SnapshotHeader>(snapshotData.Span);
        if (header.UnitCount != 3)
            return false;

        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(snapshotData.Span.Slice(SnapshotLayout.HeaderBytes));
        return SnapshotLayout.UnitTypeOf(unitRecords[2].TeamAndSpareBits) == (uint)EconomyTestWorld.TypeIndex("solarCollector");
    }
}
