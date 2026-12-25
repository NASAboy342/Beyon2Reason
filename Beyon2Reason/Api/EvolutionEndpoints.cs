using System.Net.WebSockets;
using System.Text;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json;

namespace Beyon2Reason.Api;

public static class EvolutionEndpoints
{
    const int MaximumClientMessageBytes = 4 * 1024;

    public static void MapEvolutionEndpoints(this WebApplication webApplication, IEvolutionService service)
    {
        webApplication.MapGet("/api/evo/info", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetInformation()))));

        webApplication.MapGet("/api/evo/organisms/{organismId:int}/genome", (int organismId) =>
            EndpointHelpers.Try(async () => JsonHelper.Ok(await service.GetOrganismGenomeAsync(organismId))));

        // The middleware ignores a request another UseWebSockets already prepared.
        webApplication.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        webApplication.Map("/evo", async (HttpContext httpContext) =>
        {
            if (!httpContext.WebSockets.IsWebSocketRequest)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsync("WebSocket upgrade required.");
                return;
            }

            using WebSocket webSocket = await httpContext.WebSockets.AcceptWebSocketAsync();
            await ServeClientAsync(webSocket, service, httpContext.RequestAborted);
        });
    }

    static async Task ServeClientAsync(WebSocket webSocket, IEvolutionService service, CancellationToken requestAborted)
    {
        using IEvolutionSubscription subscription = service.Subscribe();
        using var cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        var sendLock = new SemaphoreSlim(1, 1); // a WebSocket allows one send at a time

        Task sendTask = SendFramesAsync(webSocket, service, subscription, sendLock, cancellationSource.Token);
        Task receiveTask = ReceiveCommandsAsync(webSocket, service, subscription, sendLock, cancellationSource.Token);

        await Task.WhenAny(sendTask, receiveTask);
        cancellationSource.Cancel();
        try
        {
            await Task.WhenAll(sendTask, receiveTask);
        }
        catch
        {
            // The client went away: nothing to report.
        }
    }

    static async Task SendFramesAsync(WebSocket webSocket, IEvolutionService service, IEvolutionSubscription subscription, SemaphoreSlim sendLock, CancellationToken cancellationToken)
    {
        long lastSentSequenceNumber = 0;
        while (webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            await service.WaitForFrameAsync(lastSentSequenceNumber, cancellationToken);

            while (subscription.TryDequeueNotification(out string notificationJson))
                await SendAsync(webSocket, sendLock, Encoding.UTF8.GetBytes(notificationJson), WebSocketMessageType.Text, cancellationToken);

            if (!service.TryAcquireLatestFrame(lastSentSequenceNumber, out SnapshotLease lease))
                continue;
            using (lease)
            {
                lastSentSequenceNumber = lease.SequenceNumber;
                await SendAsync(webSocket, sendLock, lease.Data, WebSocketMessageType.Binary, cancellationToken);
            }
        }
    }

    static async Task ReceiveCommandsAsync(WebSocket webSocket, IEvolutionService service, IEvolutionSubscription subscription, SemaphoreSlim sendLock, CancellationToken cancellationToken)
    {
        var receiveBuffer = new byte[MaximumClientMessageBytes];
        while (webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            WebSocketReceiveResult receiveResult = await webSocket.ReceiveAsync(receiveBuffer, cancellationToken);
            if (receiveResult.MessageType == WebSocketMessageType.Close)
            {
                await webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                return;
            }
            if (!receiveResult.EndOfMessage)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Command too large.", CancellationToken.None);
                return;
            }
            if (receiveResult.MessageType != WebSocketMessageType.Text)
            {
                await SendTextAsync(webSocket, sendLock, CreateErrorMessage("Commands are JSON text frames."), cancellationToken);
                continue;
            }

            string? errorMessage = ApplyCommand(service, subscription, Encoding.UTF8.GetString(receiveBuffer, 0, receiveResult.Count));
            if (errorMessage is not null)
                await SendTextAsync(webSocket, sendLock, CreateErrorMessage(errorMessage), cancellationToken);
        }
    }

    /// <summary>Returns an error message, or null when the command was accepted.</summary>
    public static string? ApplyCommand(IEvolutionService service, IEvolutionSubscription subscription, string commandJson)
    {
        EvolutionCommand? command;
        try
        {
            command = JsonHelper.Deserialize<EvolutionCommand>(commandJson);
        }
        catch (JsonException)
        {
            return "Invalid JSON.";
        }

        try
        {
            switch (command?.Type?.ToLowerInvariant())
            {
                case "pause":
                    service.Pause();
                    return null;
                case "resume":
                    service.Resume();
                    return null;
                case "reset":
                    service.Reset();
                    return null;
                case "setspeed":
                    if (command.Speed is null)
                        return "setSpeed needs a speed.";
                    service.SetSpeed(command.Speed.Value);
                    return null;
                case "placesource":
                    if (command.PositionX is null || command.PositionY is null)
                        return "placeSource needs positionX and positionY.";
                    service.PlaceEntropySource(command.PositionX.Value, command.PositionY.Value);
                    return null;
                case "removesource":
                    if (command.PositionX is null || command.PositionY is null)
                        return "removeSource needs positionX and positionY.";
                    service.RemoveEntropySource(command.PositionX.Value, command.PositionY.Value);
                    return null;
                case "spawn":
                    if (command.Organism is null || command.PositionX is null || command.PositionY is null)
                        return "spawn needs organism, positionX and positionY.";
                    service.SpawnOrganism(command.Organism, command.PositionX.Value, command.PositionY.Value);
                    return null;
                case "smite":
                    if (command.PositionX is null || command.PositionY is null)
                        return "smite needs positionX and positionY.";
                    service.Smite(command.PositionX.Value, command.PositionY.Value, command.Radius ?? 30);
                    return null;
                case "dropfood":
                    if (command.PositionX is null || command.PositionY is null)
                        return "dropFood needs positionX and positionY.";
                    service.DropFood(command.PositionX.Value, command.PositionY.Value, command.Count ?? 10);
                    return null;
                case "inspect":
                    subscription.Inspect(command.OrganismId);
                    return null;
                default:
                    return $"Unknown command '{command?.Type}'.";
            }
        }
        catch (ArgumentException exception)
        {
            return exception.Message;
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    static string CreateErrorMessage(string message) => JsonHelper.Serialize(new { type = "error", message });

    static async Task SendTextAsync(WebSocket webSocket, SemaphoreSlim sendLock, string text, CancellationToken cancellationToken) =>
        await SendAsync(webSocket, sendLock, Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, cancellationToken);

    static async Task SendAsync(WebSocket webSocket, SemaphoreSlim sendLock, ReadOnlyMemory<byte> data, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            await webSocket.SendAsync(data, messageType, true, cancellationToken);
        }
        finally
        {
            sendLock.Release();
        }
    }
}
