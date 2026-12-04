using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;

namespace Beyon2Reason.Test;

/// <summary>The game over the real WebSocket: start, economy report, rejected order, setCount refusal, stop.</summary>
public class GameModeEndpointTests
{
    WebApplication _webApplication = null!;
    SimulationService _simulationService = null!;
    string _baseUrl = null!;

    [SetUp]
    public async Task SetUp()
    {
        _simulationService = new SimulationService(
            new SimulationOptions { InitialUnitCount = 200, MaximumUnitCount = 5000, TicksPerSecond = 60, WorldSize = 4096f, MaximumDegreeOfParallelism = 2 },
            EconomyTestWorld.Catalog,
            new GameRulesService(EconomyTestWorld.Rules, EconomyTestWorld.Catalog));

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _webApplication = builder.Build();
        _webApplication.MapSimulationEndpoints(_simulationService);
        await _webApplication.StartAsync();
        _baseUrl = _webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _webApplication.StopAsync();
        await _webApplication.DisposeAsync();
        _simulationService.Dispose();
    }

    async Task<ClientWebSocket> ConnectAsync()
    {
        var webSocket = new ClientWebSocket();
        await webSocket.ConnectAsync(new Uri(_baseUrl.Replace("http://", "ws://") + "/sim"), CancellationToken.None);
        return webSocket;
    }

    static Task SendTextAsync(ClientWebSocket webSocket, string json) =>
        webSocket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

    static async Task<(WebSocketMessageType MessageType, byte[] Data)> ReceiveMessageAsync(ClientWebSocket webSocket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var receiveBuffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        WebSocketReceiveResult receiveResult;
        do
        {
            receiveResult = await webSocket.ReceiveAsync(receiveBuffer, timeout.Token);
            message.Write(receiveBuffer, 0, receiveResult.Count);
        } while (!receiveResult.EndOfMessage);
        return (receiveResult.MessageType, message.ToArray());
    }

    /// <summary>Reads frames until a text frame of the wanted type arrives (binary snapshots in between are skipped).</summary>
    static async Task<JObject> ReceiveTextFrameOfTypeAsync(ClientWebSocket webSocket, string type)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType != WebSocketMessageType.Text)
                continue;
            var frame = JObject.Parse(Encoding.UTF8.GetString(data));
            if ((string?)frame["type"] == type)
                return frame;
        }
        throw new TimeoutException($"no '{type}' text frame arrived");
    }

    /// <summary>In a game an effects frame comes before each snapshot; both are binary.</summary>
    static bool IsSnapshot(byte[] data) => data.Length >= 32 && BitConverter.ToUInt32(data, 0) == Beyon2Reason.Helper.SnapshotLayout.Magic;

    static async Task WaitForUnitCountAsync(ClientWebSocket webSocket, uint unitCount)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Binary && IsSnapshot(data) && MemoryMarshal.Read<SnapshotHeader>(data).UnitCount == unitCount)
                return;
        }
        Assert.Fail($"the unit count never became {unitCount}");
    }

    [Test]
    public async Task StartGame_StreamsTwoCommanders_AndAnEconomyFrame()
    {
        using var webSocket = await ConnectAsync();
        await WaitForUnitCountAsync(webSocket, 200u);

        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        var economyFrame = await ReceiveTextFrameOfTypeAsync(webSocket, "economy");

        Assert.That(((JArray)economyFrame["teams"]!).Count, Is.EqualTo(2));
        Assert.That((double)economyFrame["teams"]![0]!["metalStorage"]!, Is.EqualTo(1000));
        await WaitForUnitCountAsync(webSocket, 2u);
    }

    [Test]
    public async Task ARejectedOrder_ArrivesAsAnOrderRejectedFrame()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        await SendTextAsync(webSocket, "{\"type\":\"build\",\"unitIndices\":[0],\"unitTypeIdentifier\":\"metalExtractor\",\"destinationX\":2000,\"destinationY\":100}");

        var rejection = await ReceiveTextFrameOfTypeAsync(webSocket, "orderRejected");
        Assert.That((string?)rejection["command"], Is.EqualTo("build"));
        Assert.That((string?)rejection["reason"], Is.EqualTo("notOnFreeMetalSpot"));
    }

    [Test]
    public async Task SetCount_WhileAGameRuns_GetsAnErrorFrame_AndStopGameBringsTheDemoBack()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        await SendTextAsync(webSocket, "{\"type\":\"setCount\",\"count\":50}");
        var errorFrame = await ReceiveTextFrameOfTypeAsync(webSocket, "error");
        await SendTextAsync(webSocket, "{\"type\":\"stopGame\"}");

        Assert.That((string?)errorFrame["message"], Does.Contain("Stop the game first"));
        await WaitForUnitCountAsync(webSocket, 200u);
        Assert.That(webSocket.State, Is.EqualTo(WebSocketState.Open));
    }

    [Test]
    public async Task APausedGame_StillDeliversTheRejectionOfANewOrder()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);
        await SendTextAsync(webSocket, "{\"type\":\"pause\"}");
        await Task.Delay(300);

        await SendTextAsync(webSocket, "{\"type\":\"produce\",\"factoryIndex\":0,\"unitTypeIdentifier\":\"raider\",\"count\":1}");

        var rejection = await ReceiveTextFrameOfTypeAsync(webSocket, "orderRejected");
        Assert.That((string?)rejection["reason"], Is.EqualTo("notAFactory"));
    }

    [Test]
    public async Task StartGame_WithTheOpponentLeftOut_PlaysAgainstTheAi()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\"}"); // no opponentAi field: the AI is on

        for (int attempt = 0; attempt < 600; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Binary && IsSnapshot(data) && MemoryMarshal.Read<SnapshotHeader>(data).UnitCount >= 3u)
                return;
        }
        Assert.Fail("the AI never placed a site");
    }

    [Test]
    public async Task TheEconomyFrame_ContainsTheNewFields()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");

        var frame = await ReceiveTextFrameOfTypeAsync(webSocket, "economy");

        var team = frame["teams"]![0]!;
        Assert.That(team["dominance"], Is.Not.Null);
        Assert.That(team["respawnSecondsLeft"], Is.Not.Null);
        Assert.That(team["metalSpotsHeld"], Is.Not.Null);
    }

    [Test]
    public async Task SpawnArmies_OverTheSocket_WorksInAGame_AndNeedsACount()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        await SendTextAsync(webSocket, "{\"type\":\"spawnArmies\"}");
        var error = await ReceiveTextFrameOfTypeAsync(webSocket, "error");
        await SendTextAsync(webSocket, "{\"type\":\"spawnArmies\",\"count\":300}");

        Assert.That((string?)error["message"], Does.Contain("count"));
        await WaitForUnitCountAsync(webSocket, 602u);
    }

    [Test]
    public async Task SpawnArmies_WithoutAGame_GetsAnErrorFrame()
    {
        using var webSocket = await ConnectAsync();
        await WaitForUnitCountAsync(webSocket, 200u);

        await SendTextAsync(webSocket, "{\"type\":\"spawnArmies\",\"count\":10}");

        var error = await ReceiveTextFrameOfTypeAsync(webSocket, "error");
        Assert.That((string?)error["message"], Does.Contain("Start a game first"));
    }

    [Test]
    public async Task StartGame_WithTheFogLeftOut_SendsAFogFrame_AndFogOfWarFalseTurnsItOff()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false}"); // no fogOfWar field: fog is on
        var fogFrame = await ReceiveTextFrameOfTypeAsync(webSocket, "fog");
        Assert.That((int)fogFrame["columns"]!, Is.EqualTo(128));

        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        int fogFramesAfterwards = 0;
        try
        {
            while (true)
            {
                var (messageType, data) = await ReceiveMessageAsync(webSocket);
                if (messageType == WebSocketMessageType.Text && (string?)JObject.Parse(Encoding.UTF8.GetString(data))["type"] == "fog")
                    fogFramesAfterwards++;
                if (timeout.IsCancellationRequested)
                    break;
            }
        }
        catch (OperationCanceledException) { }
        Assert.That(fogFramesAfterwards, Is.LessThanOrEqualTo(1), "at most one frame that was already on its way when the game restarted");
    }

    [Test]
    public async Task InAGame_AnEffectsFrameArrivesRightBeforeTheSnapshotOfTheSameTick()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        uint? effectsTick = null;
        bool matched = false;
        for (int attempt = 0; attempt < 300 && !matched; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType != WebSocketMessageType.Binary)
                continue;
            if (IsEffectsFrame(data))
                effectsTick = BitConverter.ToUInt32(data, 4);
            else if (IsSnapshot(data) && effectsTick is not null)
                matched = BitConverter.ToUInt32(data, 4) == effectsTick;
        }

        Assert.That(matched, Is.True, "the effects frame carries the tick of the snapshot that follows it");
    }

    static bool IsEffectsFrame(byte[] data) => data.Length >= 20 && BitConverter.ToUInt32(data, 0) == Beyon2Reason.Helper.EffectsLayout.Magic;

    [Test]
    public async Task MoveFormation_SendsTheUnitsToTheirPlaces_AndABadFormationGetsAnErrorFrame()
    {
        using var webSocket = await ConnectAsync();
        await SendTextAsync(webSocket, "{\"type\":\"startGame\",\"opponentAi\":false,\"fogOfWar\":false}");
        await WaitForUnitCountAsync(webSocket, 2u);

        await SendTextAsync(webSocket, "{\"type\":\"moveFormation\",\"unitIndices\":[0],\"formationPoints\":[300]}");
        var odd = await ReceiveTextFrameOfTypeAsync(webSocket, "error");
        Assert.That((string?)odd["message"], Does.Contain("x, y pairs"));

        await SendTextAsync(webSocket, "{\"type\":\"moveFormation\",\"unitIndices\":[0]}");
        var missing = await ReceiveTextFrameOfTypeAsync(webSocket, "error");
        Assert.That((string?)missing["message"], Does.Contain("formationPoints"));

        float startX = 0;
        float startY = 0;
        while (true)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Binary && IsSnapshot(data) && BitConverter.ToUInt32(data, 8) == 2u)
            {
                startX = BitConverter.ToSingle(data, 32);
                startY = BitConverter.ToSingle(data, 36);
                break;
            }
        }
        float placeX = startX - 60f;
        await SendTextAsync(webSocket, $"{{\"type\":\"moveFormation\",\"unitIndices\":[0],\"formationPoints\":[{placeX},{startY}]}}");
        float lastX = 0;
        for (int attempt = 0; attempt < 600; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType != WebSocketMessageType.Binary || !IsSnapshot(data))
                continue;
            lastX = BitConverter.ToSingle(data, 32);
            if (Math.Abs(lastX - placeX) < 12f)
                break;
        }
        Assert.That(lastX, Is.EqualTo(placeX).Within(12f), "the Commander of team 0 walked to the one place");
    }
}
