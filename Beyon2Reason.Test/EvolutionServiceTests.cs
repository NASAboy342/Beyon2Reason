using System.Buffers.Binary;
using Beyon2Reason.Api;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace Beyon2Reason.Test;

public class EvolutionServiceTests
{
    EvolutionService service = null!;

    [SetUp]
    public void SetUp()
    {
        var rules = new EvolutionRules { StartingPlantCount = 10, StartingGrazerCount = 2, StartingHunterCount = 1 };
        service = new EvolutionService(new EvolutionRulesService(rules));
    }

    [TearDown]
    public void TearDown() => service.Dispose();

    async Task<SnapshotLease> NextFrameAsync(long after)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            // The wait ends at the next published frame, which may still be older than the one asked for: ask again.
            await service.WaitForFrameAsync(after, timeout.Token);
            if (service.TryAcquireLatestFrame(after, out var lease))
                return lease;
        }
    }

    static uint ReadTick(SnapshotLease lease) => BinaryPrimitives.ReadUInt32LittleEndian(lease.Data.Span[4..]);

    [Test]
    public async Task ASubscriberGetsFramesThatKeepAdvancing()
    {
        using var subscription = service.Subscribe();
        long sequence;
        uint firstTick;
        using (var first = await NextFrameAsync(0))
        {
            sequence = first.SequenceNumber;
            firstTick = ReadTick(first);
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(first.Data.Span), Is.EqualTo(EvolutionSnapshotLayout.Magic));
        }
        using var later = await NextFrameAsync(sequence + 3);
        Assert.That(ReadTick(later), Is.GreaterThan(firstTick));
    }

    [Test]
    public async Task TheWorldSleepsWhileNobodyWatches()
    {
        using (var subscription = service.Subscribe())
        {
            using var frame = await NextFrameAsync(0);
        }
        await Task.Delay(300);
        long sequenceWhileAsleep = service.TryAcquireLatestFrame(0, out var lease) ? lease.SequenceNumber : -1;
        lease.Dispose();
        await Task.Delay(400);
        service.TryAcquireLatestFrame(0, out var later);
        long sequenceLater = later.SequenceNumber;
        later.Dispose();
        Assert.That(sequenceLater, Is.EqualTo(sequenceWhileAsleep));
    }

    [Test]
    public async Task PauseStopsTheWorldAndResumeStartsItAgain()
    {
        using var subscription = service.Subscribe();
        service.Pause();
        await Task.Delay(300); // the pause is applied at the start of the next tick
        using var frame = await NextFrameAsync(0);
        uint pausedTick = ReadTick(frame);
        long sequence = frame.SequenceNumber;
        await Task.Delay(300);
        service.TryAcquireLatestFrame(0, out var again);
        using (again)
            Assert.That(ReadTick(again), Is.EqualTo(pausedTick).Or.EqualTo(pausedTick + 1).Or.EqualTo(pausedTick + 2));
        long pausedSequence = again.SequenceNumber;
        service.Resume();
        using var resumed = await NextFrameAsync(pausedSequence + 2);
        Assert.That(ReadTick(resumed), Is.GreaterThan(pausedTick + 2));
        Assert.That(sequence, Is.GreaterThan(0));
    }

    [Test]
    public async Task StatisticsComeAsTextAndASpawnShowsUpInThem()
    {
        using var subscription = service.Subscribe();
        using (var first = await NextFrameAsync(0)) { }
        string? json = await WaitForNotificationAsync(subscription, "evolution");
        int organismsBefore = JObject.Parse(json!)["organisms"]!.Value<int>();

        service.SpawnOrganism("plant", 450, 450);
        int organismsAfter = organismsBefore;
        for (int attempt = 0; attempt < 40 && organismsAfter == organismsBefore; attempt++)
        {
            await Task.Delay(100);
            json = await WaitForNotificationAsync(subscription, "evolution");
            organismsAfter = JObject.Parse(json!)["organisms"]!.Value<int>();
        }
        Assert.That(organismsAfter, Is.GreaterThan(organismsBefore));
    }

    static async Task<string?> WaitForNotificationAsync(IEvolutionSubscription subscription, string type)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            while (subscription.TryDequeueNotification(out string json))
                if (JObject.Parse(json)["type"]!.Value<string>() == type)
                    return json;
            await Task.Delay(50);
        }
        return null;
    }

    [Test]
    public async Task InspectingAnOrganismSendsItsDetails()
    {
        using var subscription = service.Subscribe();
        using (var frame = await NextFrameAsync(0))
        {
            // the first organism id is 1 in a fresh world
        }
        subscription.Inspect(1);
        string? json = await WaitForNotificationAsync(subscription, "organism");
        Assert.That(json, Is.Not.Null);
        var detail = JObject.Parse(json!);
        Assert.That(detail["id"]!.Value<int>(), Is.EqualTo(1));
        Assert.That(detail["found"]!.Value<bool>(), Is.True);
        Assert.That(detail["body"]!["core"]!.Value<int>(), Is.EqualTo(1));
    }

    [Test]
    public void BadCommandsAreRefusedWithAMessage()
    {
        Assert.That(Assert.Throws<ArgumentException>(() => service.SetSpeed(3))!.Message, Does.Contain("1, 2, 4, 8"));
        Assert.That(Assert.Throws<ArgumentException>(() => service.SpawnOrganism("dragon", 10, 10))!.Message, Does.Contain("plant"));
        Assert.Throws<ArgumentException>(() => service.SpawnOrganism("plant", -5, 10));
        Assert.Throws<ArgumentException>(() => service.PlaceEntropySource(100000, 10));
        Assert.Throws<ArgumentException>(() => service.Smite(10, 10, 0));
        Assert.Throws<ArgumentException>(() => service.Smite(10, 10, 500));
        Assert.Throws<ArgumentException>(() => service.DropFood(10, 10, 0));
        Assert.Throws<ArgumentException>(() => service.DropFood(10, 10, 51));
    }

    [Test]
    public async Task SpeedRunsMoreTicksPerFrame()
    {
        using var subscription = service.Subscribe();
        service.SetSpeed(8);
        await Task.Delay(200);
        using var first = await NextFrameAsync(0);
        long sequence = first.SequenceNumber;
        uint tick = ReadTick(first);
        using var later = await NextFrameAsync(sequence + 5);
        Assert.That(ReadTick(later) - tick, Is.GreaterThanOrEqualTo(8 * 5 - 8));
        Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(later.Data.Span[44..]), Is.EqualTo(8));
    }

    [Test]
    public async Task TooManyEntropySourcesAreReportedAsAnErrorFrame()
    {
        using var subscription = service.Subscribe();
        using (var frame = await NextFrameAsync(0)) { }
        int allowed = new EvolutionRules().MaximumEntropySourceCount;
        for (int index = 0; index < allowed + 2; index++)
            service.PlaceEntropySource(50 + index, 50);
        string? json = await WaitForNotificationAsync(subscription, "error");
        Assert.That(json, Is.Not.Null);
        Assert.That(JObject.Parse(json!)["message"]!.Value<string>(), Does.Contain("entropy sources"));
    }

    [Test]
    public void TheInformationDescribesTheFrameAndTheOrganismsThatCanBeDropped()
    {
        var information = service.GetInformation();
        Assert.That(information.SnapshotVersion, Is.EqualTo(1));
        Assert.That(information.HeaderBytes, Is.EqualTo(48));
        Assert.That(information.DotBytes, Is.EqualTo(20));
        Assert.That(information.DotTypes[0], Is.EqualTo("core"));
        Assert.That(information.DotTypes, Does.Contain("energyStorage"));
        Assert.That(information.SeedNames, Is.EquivalentTo(new[] { "plant", "grazer", "hunter" }));
        Assert.That(information.AllowedSpeeds, Is.EqualTo(new[] { 1, 2, 4, 8 }));
    }

    [Test]
    public void TheInformationGivesTheSideOfOneDotGridCell()
    {
        var rules = new EvolutionRules();
        float expectedCellSide = Math.Max(4, rules.RadarRangeInRadii * rules.For(EvolutionDotType.Radar).Radius);
        Assert.That(service.GetInformation().GridCellSize, Is.EqualTo(expectedCellSide));
        Assert.That(service.GetInformation().GridCellSize, Is.GreaterThanOrEqualTo(4));
    }
}

public class EvolutionEndpointCommandTests
{
    readonly IEvolutionService service = Substitute.For<IEvolutionService>();
    IEvolutionSubscription inspectingClient = null!;

    [SetUp]
    public void SetUp() => inspectingClient = Substitute.For<IEvolutionSubscription>();

    [TearDown]
    public void TearDown() => inspectingClient.Dispose();

    string? Apply(string json) => EvolutionEndpoints.ApplyCommand(service, inspectingClient, json);

    [Test]
    public void EveryCommandReachesTheService()
    {
        Assert.That(Apply("{\"type\":\"pause\"}"), Is.Null);
        Assert.That(Apply("{\"type\":\"resume\"}"), Is.Null);
        Assert.That(Apply("{\"type\":\"reset\"}"), Is.Null);
        Assert.That(Apply("{\"type\":\"setSpeed\",\"speed\":4}"), Is.Null);
        Assert.That(Apply("{\"type\":\"placeSource\",\"positionX\":10,\"positionY\":20}"), Is.Null);
        Assert.That(Apply("{\"type\":\"removeSource\",\"positionX\":10,\"positionY\":20}"), Is.Null);
        Assert.That(Apply("{\"type\":\"spawn\",\"organism\":\"grazer\",\"positionX\":1,\"positionY\":2}"), Is.Null);
        Assert.That(Apply("{\"type\":\"smite\",\"positionX\":1,\"positionY\":2,\"radius\":40}"), Is.Null);
        Assert.That(Apply("{\"type\":\"dropFood\",\"positionX\":1,\"positionY\":2,\"count\":7}"), Is.Null);
        Assert.That(Apply("{\"type\":\"inspect\",\"organismId\":12}"), Is.Null);

        service.Received().Pause();
        service.Received().Resume();
        service.Received().Reset();
        service.Received().SetSpeed(4);
        service.Received().PlaceEntropySource(10, 20);
        service.Received().RemoveEntropySource(10, 20);
        service.Received().SpawnOrganism("grazer", 1, 2);
        service.Received().Smite(1, 2, 40);
        service.Received().DropFood(1, 2, 7);
        inspectingClient.Received().Inspect(12);
    }

    [Test]
    public void SmiteAndDropFoodHaveDefaults()
    {
        Apply("{\"type\":\"smite\",\"positionX\":1,\"positionY\":2}");
        Apply("{\"type\":\"dropFood\",\"positionX\":1,\"positionY\":2}");
        service.Received().Smite(1, 2, 30);
        service.Received().DropFood(1, 2, 10);
    }

    [TestCase("not json", "Invalid JSON.")]
    [TestCase("{\"type\":\"fly\"}", "Unknown command 'fly'.")]
    [TestCase("{\"type\":\"setSpeed\"}", "setSpeed needs a speed.")]
    [TestCase("{\"type\":\"placeSource\",\"positionX\":1}", "placeSource needs positionX and positionY.")]
    [TestCase("{\"type\":\"spawn\",\"positionX\":1,\"positionY\":1}", "spawn needs organism, positionX and positionY.")]
    public void BadCommandsGiveAMessage(string json, string expectedMessage)
    {
        Assert.That(Apply(json), Is.EqualTo(expectedMessage));
    }

    [Test]
    public void AServiceRefusalBecomesTheMessage()
    {
        service.When(call => call.SetSpeed(3)).Do(_ => throw new ArgumentException("The speed must be one of: 1, 2, 4, 8."));
        Assert.That(Apply("{\"type\":\"setSpeed\",\"speed\":3}"), Is.EqualTo("The speed must be one of: 1, 2, 4, 8."));
    }

    [Test]
    public void StopInspectingWithoutAnId()
    {
        Apply("{\"type\":\"inspect\"}");
        inspectingClient.Received().Inspect(null);
    }
}

public class EvolutionPausedReportTests
{
    [Test]
    public async Task APausedWorldStillReportsWhatAnActionChanged()
    {
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 5, StartingGrazerCount = 0, StartingHunterCount = 0 }));
        using var subscription = service.Subscribe();
        service.Pause();
        await Task.Delay(300);
        subscription.TryDequeueNotification(out _);

        service.SpawnOrganism("plant", 450, 450);
        // Same wait as the endpoint's sender: wake on a frame, then take the notifications that are waiting. No tick runs while paused.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        long after = 0;
        int organisms = 5;
        while (organisms == 5 && !timeout.IsCancellationRequested)
        {
            await service.WaitForFrameAsync(after, timeout.Token);
            if (service.TryAcquireLatestFrame(after, out var lease))
            {
                after = lease.SequenceNumber;
                lease.Dispose();
            }
            while (subscription.TryDequeueNotification(out string json))
                if (JObject.Parse(json)["type"]!.Value<string>() == "evolution")
                    organisms = JObject.Parse(json)["organisms"]!.Value<int>();
        }
        Assert.That(organisms, Is.EqualTo(6));
    }
}
