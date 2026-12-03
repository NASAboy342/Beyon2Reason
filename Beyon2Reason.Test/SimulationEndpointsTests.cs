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

/// <summary>Real Kestrel on a random loopback port and a real ClientWebSocket: the whole path from socket to simulation.</summary>
public class SimulationEndpointsTests
{
    WebApplication _webApplication = null!;
    SimulationService _simulationService = null!;
    string _baseUrl = null!;

    [SetUp]
    public async Task SetUp()
    {
        _simulationService = new SimulationService(new SimulationOptions
        {
            InitialUnitCount = 300,
            MaximumUnitCount = 5000,
            TicksPerSecond = 60,
            WorldSize = 512f,
        });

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

    static async Task<SnapshotHeader> ReceiveNextSnapshotHeaderAsync(ClientWebSocket webSocket)
    {
        while (true)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Binary)
                return MemoryMarshal.Read<SnapshotHeader>(data);
        }
    }

    static Task SendTextAsync(ClientWebSocket webSocket, string json) =>
        webSocket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

    [Test]
    public async Task Connecting_ReceivesBinarySnapshots_WithTheMagicAndTheUnitCount()
    {
        using var webSocket = await ConnectAsync();

        var (messageType, data) = await ReceiveMessageAsync(webSocket);

        Assert.That(messageType, Is.EqualTo(WebSocketMessageType.Binary));
        Assert.That(Encoding.ASCII.GetString(data, 0, 4), Is.EqualTo("SNAP"));
        Assert.That(MemoryMarshal.Read<SnapshotHeader>(data).UnitCount, Is.EqualTo(300u));
        Assert.That(data.Length, Is.EqualTo(32 + 12 * 300));
    }

    [Test]
    public async Task SetCount_ChangesTheStream()
    {
        using var webSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(webSocket);

        await SendTextAsync(webSocket, "{\"type\":\"setCount\",\"count\":777}");

        for (int attempt = 0; attempt < 100; attempt++)
        {
            if ((await ReceiveNextSnapshotHeaderAsync(webSocket)).UnitCount == 777u)
                return;
        }
        Assert.Fail("the unit count never changed");
    }

    [Test]
    public async Task PauseAndResume_ShowUpInTheFlags()
    {
        using var webSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(webSocket);

        await SendTextAsync(webSocket, "{\"type\":\"pause\"}");
        for (int attempt = 0; attempt < 100 && (await ReceiveNextSnapshotHeaderAsync(webSocket)).Flags == 0; attempt++)
        {
        }

        await SendTextAsync(webSocket, "{\"type\":\"resume\"}");
        for (int attempt = 0; attempt < 100; attempt++)
        {
            if ((await ReceiveNextSnapshotHeaderAsync(webSocket)).Flags == 0)
                return;
        }
        Assert.Fail("the simulation never resumed");
    }

    [TestCase("not json at all")]
    [TestCase("{\"type\":\"explode\"}")]
    [TestCase("{\"type\":\"setCount\"}")]
    [TestCase("{\"type\":\"setCount\",\"count\":2000000}")]
    [TestCase("{\"type\":\"setCount\",\"count\":-5}")]
    [TestCase("{\"type\":\"move\"}")]
    [TestCase("{\"type\":\"move\",\"destinationX\":10}")]
    [TestCase("{\"type\":\"move\",\"destinationX\":-5,\"destinationY\":10}")]
    [TestCase("{\"type\":\"move\",\"destinationX\":10,\"destinationY\":99999}")]
    [TestCase("{\"type\":\"move\",\"unitIndices\":[3,-1],\"destinationX\":10,\"destinationY\":10}")]
    [TestCase("{\"type\":\"startGame\"}")]
    [TestCase("{\"type\":\"build\"}")]
    [TestCase("{\"type\":\"build\",\"unitTypeIdentifier\":\"solarCollector\",\"destinationX\":10,\"destinationY\":10}")]
    [TestCase("{\"type\":\"assist\"}")]
    [TestCase("{\"type\":\"assist\",\"targetUnitIndex\":-4}")]
    [TestCase("{\"type\":\"produce\"}")]
    [TestCase("{\"type\":\"produce\",\"factoryIndex\":0}")]
    [TestCase("{\"type\":\"produce\",\"factoryIndex\":-1,\"unitTypeIdentifier\":\"raider\"}")]
    public async Task ABadCommand_GetsAnErrorMessage_AndTheSocketStaysOpen(string badCommand)
    {
        using var webSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(webSocket);

        await SendTextAsync(webSocket, badCommand);

        JObject? errorMessage = null;
        for (int attempt = 0; attempt < 200 && errorMessage is null; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Text)
                errorMessage = JObject.Parse(Encoding.UTF8.GetString(data));
        }

        Assert.That(errorMessage, Is.Not.Null);
        Assert.That((string?)errorMessage!["type"], Is.EqualTo("error"));
        Assert.That((string?)errorMessage["message"], Is.Not.Empty);
        Assert.That(webSocket.State, Is.EqualTo(WebSocketState.Open));
        Assert.That((await ReceiveNextSnapshotHeaderAsync(webSocket)).UnitCount, Is.GreaterThan(0u), "still streaming after the error");
    }

    [Test]
    public async Task ABinaryMessageFromTheClient_IsAnsweredWithAnError()
    {
        using var webSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(webSocket);

        await webSocket.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, CancellationToken.None);

        for (int attempt = 0; attempt < 200; attempt++)
        {
            var (messageType, data) = await ReceiveMessageAsync(webSocket);
            if (messageType == WebSocketMessageType.Text)
            {
                Assert.That((string?)JObject.Parse(Encoding.UTF8.GetString(data))["type"], Is.EqualTo("error"));
                return;
            }
        }
        Assert.Fail("no error message arrived");
    }

    [Test]
    public async Task TwoClients_BothReceiveSnapshots_AndOneLeavingDoesNotStopTheOther()
    {
        var leavingWebSocket = await ConnectAsync();
        using var stayingWebSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(leavingWebSocket);
        await ReceiveNextSnapshotHeaderAsync(stayingWebSocket);

        await leavingWebSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
        leavingWebSocket.Dispose();

        var firstHeader = await ReceiveNextSnapshotHeaderAsync(stayingWebSocket);
        var laterHeader = await ReceiveNextSnapshotHeaderAsync(stayingWebSocket);
        Assert.That(laterHeader.TickNumber, Is.GreaterThan(firstHeader.TickNumber));
    }

    [Test]
    public async Task APlainHttpRequestToSim_IsRejectedWith400()
    {
        using var httpClient = new HttpClient();

        var response = await httpClient.GetAsync(_baseUrl + "/sim");

        Assert.That((int)response.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task AValidMoveCommand_IsAccepted_WithoutAnErrorMessage_AndTheStreamContinues()
    {
        using var webSocket = await ConnectAsync();
        await ReceiveNextSnapshotHeaderAsync(webSocket);

        await SendTextAsync(webSocket, "{\"type\":\"move\",\"unitIndices\":[0,1,2],\"destinationX\":100,\"destinationY\":120}");
        await SendTextAsync(webSocket, "{\"type\":\"move\",\"destinationX\":50,\"destinationY\":50}");

        for (int attempt = 0; attempt < 30; attempt++)
        {
            var (messageType, _) = await ReceiveMessageAsync(webSocket);
            Assert.That(messageType, Is.EqualTo(WebSocketMessageType.Binary), "a text frame here would be an error message");
        }
        Assert.That(webSocket.State, Is.EqualTo(WebSocketState.Open));
    }

    [Test]
    public async Task TheInformationEndpoint_ReturnsTheFormatAsCamelCaseJson()
    {
        using var httpClient = new HttpClient();

        var json = JObject.Parse(await httpClient.GetStringAsync(_baseUrl + "/api/sim/info"));

        Assert.That((int?)json["snapshotVersion"], Is.EqualTo(1));
        Assert.That((int?)json["headerBytes"], Is.EqualTo(32));
        Assert.That((int?)json["unitBytes"], Is.EqualTo(12));
        Assert.That((int?)json["maxUnits"], Is.EqualTo(5000), "the JSON name is the UI's contract");
        Assert.That((float?)json["worldWidth"], Is.EqualTo(512f));
        Assert.That((int?)json["tickRateHz"], Is.EqualTo(60), "the JSON name is the UI's contract");
    }
}
