using System.Net.WebSockets;
using System.Text;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json;

namespace Beyon2Reason.Api;

public static class SimulationEndpoints
{
    const int MaximumClientMessageBytes = 512 * 1024; // a formation of a few thousand units carries one place for each

    public static void MapSimulationEndpoints(this WebApplication webApplication, ISimulationService service)
    {
        webApplication.MapGet("/api/sim/info", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetInformation()))));

        webApplication.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        webApplication.Map("/sim", async (HttpContext httpContext) =>
        {
            if (!httpContext.WebSockets.IsWebSocketRequest)
            {
                httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                await httpContext.Response.WriteAsync("WebSocket upgrade required.");
                return;
            }

            using var webSocket = await httpContext.WebSockets.AcceptWebSocketAsync();
            await ServeClientAsync(webSocket, service, httpContext.RequestAborted);
        });
    }

    static async Task ServeClientAsync(WebSocket webSocket, ISimulationService service, CancellationToken requestAborted)
    {
        using var subscription = service.Subscribe();
        using var cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);

        // A WebSocket allows only one send at a time: snapshots and error messages share one lock.
        var sendLock = new SemaphoreSlim(1, 1);

        var sendTask = SendSnapshotsAsync(webSocket, service, subscription, sendLock, cancellationSource.Token);
        var receiveTask = ReceiveCommandsAsync(webSocket, service, sendLock, cancellationSource.Token);

        await Task.WhenAny(sendTask, receiveTask);
        cancellationSource.Cancel();

        try
        {
            await Task.WhenAll(sendTask, receiveTask);
        }
        catch
        {
            // The client went away: there is nothing to report.
        }
    }

    static async Task SendSnapshotsAsync(
        WebSocket webSocket,
        ISimulationService service,
        ISimulationSubscription subscription,
        SemaphoreSlim sendLock,
        CancellationToken cancellationToken)
    {
        long lastSentSequenceNumber = 0;

        while (webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            await service.WaitForSnapshotAsync(lastSentSequenceNumber, cancellationToken);

            // Notifications (economy, rejected orders) belong to the same moment as a snapshot, so they follow it.
            await SendNotificationsAsync(webSocket, subscription, sendLock, cancellationToken);

            if (!service.TryAcquireLatestSnapshot(lastSentSequenceNumber, out var lease))
                continue;

            // The effects of a tick (shots, impacts, build beams) go right before its snapshot is sent.
            if (subscription.TryDequeueEffectsFrame(out byte[] effectsFrame))
                await SendBinaryAsync(webSocket, sendLock, effectsFrame, cancellationToken);

            using (lease)
            {
                lastSentSequenceNumber = lease.SequenceNumber;

                await sendLock.WaitAsync(cancellationToken);
                try
                {
                    await webSocket.SendAsync(lease.Data, WebSocketMessageType.Binary, true, cancellationToken);
                }
                finally
                {
                    sendLock.Release();
                }
            }
        }
    }

    static async Task SendNotificationsAsync(WebSocket webSocket, ISimulationSubscription subscription, SemaphoreSlim sendLock, CancellationToken cancellationToken)
    {
        while (subscription.TryDequeueNotification(out string notificationJson))
            await SendTextAsync(webSocket, sendLock, notificationJson, cancellationToken);
    }

    static async Task ReceiveCommandsAsync(WebSocket webSocket, ISimulationService service, SemaphoreSlim sendLock, CancellationToken cancellationToken)
    {
        var receiveBuffer = new byte[MaximumClientMessageBytes];

        while (webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            var receiveResult = await webSocket.ReceiveAsync(receiveBuffer, cancellationToken);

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

            string commandJson = Encoding.UTF8.GetString(receiveBuffer, 0, receiveResult.Count);
            string? errorMessage = ApplyCommand(service, commandJson);
            if (errorMessage is not null)
                await SendTextAsync(webSocket, sendLock, CreateErrorMessage(errorMessage), cancellationToken);
        }
    }

    /// <summary>Returns an error message, or null when the command was accepted.</summary>
    static string? ApplyCommand(ISimulationService service, string commandJson)
    {
        SimulationCommand? command;
        try
        {
            command = JsonHelper.Deserialize<SimulationCommand>(commandJson);
        }
        catch (JsonException)
        {
            return "Invalid JSON.";
        }

        try
        {
            switch (command?.Type?.ToLowerInvariant())
            {
                case "setcount":
                    if (command.Count is null)
                        return "setCount needs a count.";
                    service.SetUnitCount(command.Count.Value);
                    return null;
                case "move":
                    if (command.DestinationX is null || command.DestinationY is null)
                        return "move needs destinationX and destinationY.";
                    service.MoveUnits(command.UnitIndices, command.DestinationX.Value, command.DestinationY.Value);
                    return null;
                case "moveformation":
                    if (command.UnitIndices is null || command.FormationPoints is null)
                        return "moveFormation needs unitIndices and formationPoints.";
                    service.MoveUnitsInFormation(command.UnitIndices, command.FormationPoints);
                    return null;
                case "startgame":
                    service.StartGame(command.OpponentAi ?? true, command.FogOfWar ?? true);
                    return null;
                case "spawnarmies":
                    if (command.Count is null)
                        return "spawnArmies needs a count (units per team).";
                    service.SpawnArmies(command.Count.Value);
                    return null;
                case "stopgame":
                    service.StopGame();
                    return null;
                case "build":
                    if (command.UnitTypeIdentifier is null || command.DestinationX is null || command.DestinationY is null)
                        return "build needs unitTypeIdentifier, destinationX and destinationY.";
                    service.BuildStructure(command.UnitIndices, command.UnitTypeIdentifier, command.DestinationX.Value, command.DestinationY.Value);
                    return null;
                case "assist":
                    if (command.TargetUnitIndex is null)
                        return "assist needs targetUnitIndex.";
                    service.AssistConstruction(command.UnitIndices, command.TargetUnitIndex.Value);
                    return null;
                case "produce":
                    if (command.FactoryIndex is null || command.UnitTypeIdentifier is null)
                        return "produce needs factoryIndex and unitTypeIdentifier.";
                    service.QueueProduction(command.FactoryIndex.Value, command.UnitTypeIdentifier, command.Count ?? 1);
                    return null;
                case "pause":
                    service.Pause();
                    return null;
                case "resume":
                    service.Resume();
                    return null;
                case "reset":
                    service.Reset();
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

    static async Task SendBinaryAsync(WebSocket webSocket, SemaphoreSlim sendLock, byte[] data, CancellationToken cancellationToken)
    {
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            await webSocket.SendAsync(data, WebSocketMessageType.Binary, true, cancellationToken);
        }
        finally
        {
            sendLock.Release();
        }
    }

    static async Task SendTextAsync(WebSocket webSocket, SemaphoreSlim sendLock, string text, CancellationToken cancellationToken)
    {
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            await webSocket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancellationToken);
        }
        finally
        {
            sendLock.Release();
        }
    }
}
