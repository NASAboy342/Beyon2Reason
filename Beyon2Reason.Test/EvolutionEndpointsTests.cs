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
using Newtonsoft.Json.Linq;

namespace Beyon2Reason.Test;

/// <summary>Real Kestrel on a random loopback port and a real ClientWebSocket: the whole path from the socket to the evolution world.</summary>
public class EvolutionEndpointsTests
{
    WebApplication webApplication = null!;
    EvolutionService service = null!;
    string baseUrl = null!;

    [SetUp]
    public async Task SetUp()
    {
        service = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 8, StartingGrazerCount = 1, StartingHunterCount = 1 }));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapEvolutionEndpoints(service);
        await webApplication.StartAsync();
        baseUrl = webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    [TearDown]
    public async Task TearDown()
    {
        await webApplication.StopAsync();
        await webApplication.DisposeAsync();
        service.Dispose();
    }

    async Task<ClientWebSocket> ConnectAsync()
    {
        var webSocket = new ClientWebSocket();
        await webSocket.ConnectAsync(new Uri(baseUrl.Replace("http://", "ws://") + "/evo"), CancellationToken.None);
        return webSocket;
    }

    static async Task<(WebSocketMessageType MessageType, byte[] Data)> ReceiveAsync(ClientWebSocket webSocket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[256 * 1024];
        using var message = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await webSocket.ReceiveAsync(buffer, timeout.Token);
            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return (result.MessageType, message.ToArray());
    }

    static Task SendAsync(ClientWebSocket webSocket, string json) =>
        webSocket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

    [Test]
    public async Task TheInformationEndpointDescribesTheFrame()
    {
        using var client = new HttpClient();
        var json = JObject.Parse(await client.GetStringAsync(baseUrl + "/api/evo/info"));
        Assert.That(json["snapshotVersion"]!.Value<int>(), Is.EqualTo(1));
        Assert.That(json["dotTypes"]![0]!.Value<string>(), Is.EqualTo("core"));
        Assert.That(json["seedNames"]!.Count(), Is.EqualTo(3));
    }

    [Test]
    public async Task AClientReceivesFramesAndStatisticsAndCanDropAnOrganism()
    {
        using var webSocket = await ConnectAsync();
        int organismCount = -1;
        bool sawBinaryFrame = false;
        bool sentSpawn = false;
        int newCount = -1;
        for (int attempt = 0; attempt < 200 && newCount <= organismCount; attempt++)
        {
            var (messageType, data) = await ReceiveAsync(webSocket);
            if (messageType == WebSocketMessageType.Binary)
            {
                sawBinaryFrame = true;
                Assert.That(BitConverter.ToUInt32(data, 0), Is.EqualTo(EvolutionSnapshotLayout.Magic));
                continue;
            }
            var json = JObject.Parse(Encoding.UTF8.GetString(data));
            if (json["type"]!.Value<string>() != "evolution")
                continue;
            int organisms = json["organisms"]!.Value<int>();
            if (organismCount < 0)
                organismCount = organisms;
            else
                newCount = organisms;
            if (!sentSpawn)
            {
                sentSpawn = true;
                await SendAsync(webSocket, "{\"type\":\"spawn\",\"organism\":\"plant\",\"positionX\":450,\"positionY\":450}");
            }
        }
        Assert.That(sawBinaryFrame, Is.True);
        Assert.That(newCount, Is.GreaterThan(organismCount));
    }

    [Test]
    public async Task ABadCommandComesBackAsAnErrorFrameAndTheSocketStaysOpen()
    {
        using var webSocket = await ConnectAsync();
        await SendAsync(webSocket, "{\"type\":\"setSpeed\",\"speed\":3}");
        string? message = null;
        for (int attempt = 0; attempt < 100 && message is null; attempt++)
        {
            var (messageType, data) = await ReceiveAsync(webSocket);
            if (messageType != WebSocketMessageType.Text)
                continue;
            var json = JObject.Parse(Encoding.UTF8.GetString(data));
            if (json["type"]!.Value<string>() == "error")
                message = json["message"]!.Value<string>();
        }
        Assert.That(message, Does.Contain("speed"));
        Assert.That(webSocket.State, Is.EqualTo(WebSocketState.Open));
    }

    [Test]
    public async Task APlainHttpRequestToTheSocketPathIsRefused()
    {
        using var client = new HttpClient();
        var response = await client.GetAsync(baseUrl + "/evo");
        Assert.That((int)response.StatusCode, Is.EqualTo(400));
    }
}
