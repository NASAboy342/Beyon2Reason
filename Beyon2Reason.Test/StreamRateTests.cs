using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>The stream itself: does a client that does nothing but read keep getting 30 snapshots per second when the war is big?</summary>
public class StreamRateTests
{
    [TestCase(5_000)]
    [TestCase(20_000)]
    public async Task ARawClient_KeepsGettingAboutThirtySnapshotsPerSecond_WithTensOfThousandsOfUnitsFighting(int unitsPerSide)
    {
        using var service = new SimulationService(
            new SimulationOptions { InitialUnitCount = 0, MaximumUnitCount = 1_000_000, TicksPerSecond = 30, WorldSize = 4096f, MaximumDegreeOfParallelism = -1 },
            EconomyTestWorld.Catalog,
            new GameRulesService(EconomyTestWorld.Rules, EconomyTestWorld.Catalog));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var webApplication = builder.Build();
        webApplication.MapSimulationEndpoints(service);
        await webApplication.StartAsync();
        string baseUrl = webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();

        using var webSocket = new ClientWebSocket();
        await webSocket.ConnectAsync(new Uri(baseUrl.Replace("http://", "ws://") + "/sim"), CancellationToken.None);
        await webSocket.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}"), WebSocketMessageType.Text, true, CancellationToken.None);
        await Task.Delay(300);
        await webSocket.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"spawnArmies\",\"count\":{unitsPerSide}}}"), WebSocketMessageType.Text, true, CancellationToken.None);

        var buffer = new byte[4 * 1024 * 1024];
        int snapshotCount = 0;
        var wholeRun = Stopwatch.StartNew();
        var measurement = new Stopwatch();
        while (wholeRun.Elapsed < TimeSpan.FromSeconds(5))
        {
            int received = 0;
            ValueWebSocketReceiveResult result;
            do
            {
                result = await webSocket.ReceiveAsync(buffer.AsMemory(received), CancellationToken.None);
                received += result.Count;
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Binary)
                continue;
            if (!measurement.IsRunning && received >= SnapshotLayout.TotalSizeInBytes(unitsPerSide * 2))
                measurement.Start(); // the armies are in: from here on every snapshot is a big one
            if (measurement.IsRunning)
                snapshotCount++;
        }

        double snapshotsPerSecond = snapshotCount / measurement.Elapsed.TotalSeconds;
        TestContext.Progress.WriteLine($"{unitsPerSide * 2:N0} units: a raw client got {snapshotsPerSecond:F1} snapshots per second");
        Assert.That(measurement.IsRunning, Is.True, "the armies never arrived");
        Assert.That(snapshotsPerSecond, Is.GreaterThan(24), "the stream should keep close to the tick rate of 30");
    }
}
