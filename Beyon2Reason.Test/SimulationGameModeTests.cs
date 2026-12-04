using System.Runtime.InteropServices;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;

namespace Beyon2Reason.Test;

/// <summary>The game mode of the service (start, stop, reset), the economy report and the order rejections it sends to its subscribers.</summary>
public class SimulationGameModeTests
{
    static SimulationService CreateService(int demoUnitCount = 300) =>
        new(
            new SimulationOptions
            {
                InitialUnitCount = demoUnitCount,
                MaximumUnitCount = 5000,
                TicksPerSecond = 60,
                WorldSize = 4096f,
                MaximumDegreeOfParallelism = 2,
            },
            EconomyTestWorld.Catalog,
            new GameRulesService(EconomyTestWorld.Rules, EconomyTestWorld.Catalog));

    static async Task<(SnapshotHeader Header, uint[] MetaWords)> WaitForSnapshotAsync(ISimulationService service, Func<SnapshotHeader, bool> isWhatWeWaitFor)
    {
        long sequenceNumber = 0;
        var timeout = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < timeout)
        {
            await service.WaitForSnapshotAsync(sequenceNumber, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
            if (!service.TryAcquireLatestSnapshot(sequenceNumber, out var lease))
                continue;
            using (lease)
            {
                sequenceNumber = lease.SequenceNumber;
                var header = MemoryMarshal.Read<SnapshotHeader>(lease.Data.Span);
                if (isWhatWeWaitFor(header))
                    return (header, ReadMetaWords(lease.Data));
            }
        }
        throw new TimeoutException("the snapshot we waited for never came");
    }

    static uint[] ReadMetaWords(ReadOnlyMemory<byte> snapshotData)
    {
        var unitRecords = MemoryMarshal.Cast<byte, UnitRecord>(snapshotData.Span.Slice(SnapshotLayout.HeaderBytes));
        var metaWords = new uint[unitRecords.Length];
        for (int unitIndex = 0; unitIndex < metaWords.Length; unitIndex++)
            metaWords[unitIndex] = unitRecords[unitIndex].TeamAndSpareBits;
        return metaWords;
    }

    /// <summary>Polls the subscription until a notification of the wanted type arrives.</summary>
    static async Task<JObject> WaitForNotificationAsync(ISimulationSubscription subscription, string type, Func<JObject, bool>? isWanted = null)
    {
        var timeout = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < timeout)
        {
            while (subscription.TryDequeueNotification(out string notificationJson))
            {
                var notification = JObject.Parse(notificationJson);
                if ((string?)notification["type"] == type && (isWanted?.Invoke(notification) ?? true))
                    return notification;
            }
            await Task.Delay(10);
        }
        throw new TimeoutException($"no '{type}' notification arrived");
    }

    // ---- start, stop, reset ----

    [Test]
    public async Task StartGame_ReplacesTheDemoWorldByTwoCommanders_WithFullHealth()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        await WaitForSnapshotAsync(service, header => header.UnitCount == 300u);

        service.StartGame(opponentAi: false, fogOfWar: false);
        var (header, metaWords) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount == 2u);

        Assert.That(header.UnitCount, Is.EqualTo(2u));
        Assert.That(metaWords.Select(SnapshotLayout.TeamOf), Is.EqualTo(new[] { 0u, 1u }));
        Assert.That(metaWords.Select(SnapshotLayout.UnitTypeOf), Is.All.EqualTo((uint)EconomyTestWorld.TypeIndex("commander")));
        Assert.That(metaWords.Select(SnapshotLayout.FractionOf), Is.All.EqualTo(63u));
    }

    [Test]
    public async Task StopGame_GoesBackToTheDemoWorld()
    {
        using var service = CreateService(demoUnitCount: 300);
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.StopGame();

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount == 300u);
        Assert.That(header.UnitCount, Is.EqualTo(300u));
    }

    [Test]
    public async Task SetCount_WhileAGameRuns_IsRefused_AndWorksAgainAfterStopGame()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: false, fogOfWar: false);
        var exception = Assert.Throws<InvalidOperationException>(() => service.SetUnitCount(100));
        service.StopGame();
        service.SetUnitCount(100);

        Assert.That(exception!.Message, Does.Contain("Stop the game first"));
        await WaitForSnapshotAsync(service, header => header.UnitCount == 100u);
    }

    [Test]
    public async Task Reset_WhileAGameRuns_StartsANewGame()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);
        service.BuildStructure(new[] { 0 }, "solarCollector", 540f, 2048f);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 3u);

        service.Reset();

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount == 2u);
        Assert.That(header.UnitCount, Is.EqualTo(2u));
    }

    // ---- the economy report ----

    [Test]
    public async Task AGame_SendsTheEconomyOfBothTeams_WithTheStartingResources()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: false, fogOfWar: false);
        var report = await WaitForNotificationAsync(subscription, "economy");

        var teams = (JArray)report["teams"]!;
        Assert.That(teams, Has.Count.EqualTo(2));
        Assert.That((int)teams[0]!["team"]!, Is.EqualTo(0));
        Assert.That((int)teams[1]!["team"]!, Is.EqualTo(1));
        Assert.That((double)teams[0]!["metal"]!, Is.EqualTo(EconomyTestWorld.Rules.StartingResources.Metal).Within(5));
        Assert.That((double)teams[0]!["metalStorage"]!, Is.EqualTo(1000));
        Assert.That((double)teams[0]!["metalIncomePerSecond"]!, Is.EqualTo(2));
        Assert.That((double)teams[0]!["energyIncomePerSecond"]!, Is.EqualTo(25));
        Assert.That((int)teams[0]!["kills"]!, Is.EqualTo(0));
        Assert.That(report["tick"], Is.Not.Null);
    }

    [Test]
    public async Task WithoutAGame_NoEconomyReportIsSent()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        await WaitForSnapshotAsync(service, header => header.UnitCount == 300u);
        await Task.Delay(300);

        Assert.That(subscription.TryDequeueNotification(out _), Is.False);
    }

    [Test]
    public async Task AnUnreadEconomyReport_IsReplacedByTheNewestOne_NotQueued()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForNotificationAsync(subscription, "economy");
        service.Pause();
        await Task.Delay(400); // the pause is applied and the last report that was published is waiting
        while (subscription.TryDequeueNotification(out _)) { }

        await Task.Delay(300);

        Assert.That(subscription.TryDequeueNotification(out _), Is.False, "paused: no new report, and the old one was handed out only once");
    }

    // ---- rejected orders ----

    [Test]
    public async Task AnOrderTheWorldRejects_ComesBackWithTheCommandAndTheReason()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.BuildStructure(new[] { 0 }, "metalExtractor", 2000f, 100f);

        var rejection = await WaitForNotificationAsync(subscription, "orderRejected");
        Assert.That((string?)rejection["command"], Is.EqualTo("build"));
        Assert.That((string?)rejection["reason"], Is.EqualTo("notOnFreeMetalSpot"));
    }

    [TestCase("produce", "notAFactory")]
    [TestCase("assist", "unitDoesNotExist")]
    [TestCase("move", "noUnitCanMove")]
    public async Task EveryKindOfRejectedOrder_IsReported(string command, string expectedReason)
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        switch (command)
        {
            case "produce": service.QueueProduction(0, "raider", 1); break; // a commander is no factory
            case "assist": service.AssistConstruction(null, 99); break;
            default: service.MoveUnits(new[] { 99 }, 100f, 100f); break;
        }

        var rejection = await WaitForNotificationAsync(subscription, "orderRejected");
        Assert.That((string?)rejection["command"], Is.EqualTo(command));
        Assert.That((string?)rejection["reason"], Is.EqualTo(expectedReason));
    }

    [Test]
    public async Task AnAcceptedOrder_SendsNoRejection()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.BuildStructure(new[] { 0 }, "solarCollector", 540f, 2048f);
        service.MoveUnits(new[] { 0 }, 600f, 2048f);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 3u);
        await Task.Delay(200);

        while (subscription.TryDequeueNotification(out string notificationJson))
            Assert.That((string?)JObject.Parse(notificationJson)["type"], Is.Not.EqualTo("orderRejected"));
    }

    [Test]
    public async Task EverySubscriber_GetsTheRejection()
    {
        using var service = CreateService();
        using var firstSubscription = service.Subscribe();
        using var secondSubscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.BuildStructure(new[] { 0 }, "metalExtractor", 2000f, 100f);

        Assert.That((string?)(await WaitForNotificationAsync(firstSubscription, "orderRejected"))["reason"], Is.EqualTo("notOnFreeMetalSpot"));
        Assert.That((string?)(await WaitForNotificationAsync(secondSubscription, "orderRejected"))["reason"], Is.EqualTo("notOnFreeMetalSpot"));
    }

    [Test]
    public async Task AtMostFiftyRejections_AreQueuedPerSubscriber()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);
        service.Pause();
        for (int attempt = 0; attempt < 80; attempt++)
            service.BuildStructure(new[] { 0 }, "metalExtractor", 2000f, 100f);
        await Task.Delay(500);

        int rejectionCount = 0;
        while (subscription.TryDequeueNotification(out string notificationJson))
        {
            if ((string?)JObject.Parse(notificationJson)["type"] == "orderRejected")
                rejectionCount++;
        }

        Assert.That(rejectionCount, Is.EqualTo(50));
    }

    [Test]
    public void ASubscriptionThatWasDisposed_IsNoLongerFed()
    {
        using var service = CreateService();
        var subscription = service.Subscribe();
        subscription.Dispose();
        subscription.Dispose(); // disposing twice is harmless

        Assert.That(subscription.TryDequeueNotification(out _), Is.False);
    }

    [Test]
    public async Task StopGame_WithoutAGame_LeavesTheDemoWorldAlone()
    {
        using var service = CreateService(demoUnitCount: 300);
        using var subscription = service.Subscribe();
        service.SetUnitCount(120);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 120u);

        service.StopGame(); // no game runs: must not rebuild the demo world with its initial 300 units
        await Task.Delay(300);

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount > 0u);
        Assert.That(header.UnitCount, Is.EqualTo(120u));
    }

    // ---- the AI opponent ----

    [Test]
    public async Task WithTheOpponentOn_TheAiPlacesItsFirstSite_Within_AFewSeconds()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: true);

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount >= 3u);
        Assert.That(header.UnitCount, Is.GreaterThanOrEqualTo(3u));
    }

    [Test]
    public async Task WithTheOpponentOff_NothingHappensOnTheOtherSide()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        await Task.Delay(3000);

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount > 0u);
        Assert.That(header.UnitCount, Is.EqualTo(2u));
    }

    [Test]
    public async Task ANewGame_KeepsTheOpponentSetting()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.Reset();
        await Task.Delay(2500);

        var (header, _) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount > 0u);
        Assert.That(header.UnitCount, Is.EqualTo(2u), "still no opponent after a restart");
    }

    [Test]
    public async Task TheEconomyReport_CarriesDominanceTheRespawnCountdownAndTheHeldSpots()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: false, fogOfWar: false);
        var report = await WaitForNotificationAsync(subscription, "economy");

        var team = report["teams"]![0]!;
        Assert.That((double)team["dominance"]!, Is.EqualTo(0).Within(1e-6));
        Assert.That((double)team["respawnSecondsLeft"]!, Is.EqualTo(0));
        Assert.That((int)team["metalSpotsHeld"]!, Is.EqualTo(0));
    }

    // ---- spawnArmies (the stress test) ----

    [Test]
    public void SpawnArmies_WithoutAGame_ThrowsInvalidOperationException()
    {
        using var service = CreateService();

        Assert.Throws<InvalidOperationException>(() => service.SpawnArmies(100));
    }

    [TestCase(0)]
    [TestCase(-5)]
    [TestCase(5001)] // two teams: 10 002 units would be above the maximum of 5000
    public void SpawnArmies_WithACountOutsideTheLimits_ThrowsArgumentException(int unitsPerTeam)
    {
        using var service = CreateService();
        service.StartGame(opponentAi: false, fogOfWar: false);

        Assert.Throws<ArgumentException>(() => service.SpawnArmies(unitsPerTeam));
    }

    [Test]
    public async Task SpawnArmies_PutsTheArmiesInTheSnapshots()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.SpawnArmies(1000);

        var (header, metaWords) = await WaitForSnapshotAsync(service, snapshotHeader => snapshotHeader.UnitCount == 2002u);
        Assert.That(header.UnitCount, Is.EqualTo(2002u));
        Assert.That(metaWords.Count(meta => SnapshotLayout.TeamOf(meta) == 0u), Is.EqualTo(1001));
    }

    // ---- fog of war ----

    [Test]
    public async Task WithFogOn_TheEnemyCommanderIsHiddenAndAFogFrameArrives()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: false, fogOfWar: true);

        var (_, metaWords) = await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);
        Assert.That(SnapshotLayout.IsHidden(metaWords[0]), Is.False, "your own Commander");
        Assert.That(SnapshotLayout.IsHidden(metaWords[1]), Is.True, "the other one is far away");
        var fogFrame = await WaitForNotificationAsync(subscription, "fog");
        Assert.That((int)fogFrame["viewerTeam"]!, Is.EqualTo(0));
        Assert.That((int)fogFrame["columns"]!, Is.EqualTo(128));
        Assert.That((int)fogFrame["rows"]!, Is.EqualTo(128));
        Assert.That(Convert.FromBase64String((string)fogFrame["cells"]!), Has.Length.EqualTo(128 * 128 / 4));
    }

    [Test]
    public async Task WithFogOff_NothingIsHidden_AndTheOnlyFogFrameSaysItIsOff()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();

        service.StartGame(opponentAi: false, fogOfWar: false);

        var (_, metaWords) = await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);
        Assert.That(metaWords.Any(SnapshotLayout.IsHidden), Is.False);
        var firstFogFrame = await WaitForNotificationAsync(subscription, "fog");
        Assert.That((bool)firstFogFrame["enabled"]!, Is.False, "so a client that still shows the old fog clears it");
        await Task.Delay(1500);
        while (subscription.TryDequeueNotification(out string notificationJson))
            Assert.That((string?)JObject.Parse(notificationJson)["type"], Is.Not.EqualTo("fog"), "no more fog frames");
    }

    [Test]
    public async Task ANewGame_KeepsTheFogSetting()
    {
        using var service = CreateService();
        using var subscription = service.Subscribe();
        service.StartGame(opponentAi: false, fogOfWar: false);
        await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);

        service.Reset();
        await Task.Delay(800);

        var (_, metaWords) = await WaitForSnapshotAsync(service, header => header.UnitCount == 2u);
        Assert.That(metaWords.Any(SnapshotLayout.IsHidden), Is.False);
    }
}
