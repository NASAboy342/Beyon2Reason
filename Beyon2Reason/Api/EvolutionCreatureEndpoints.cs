using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class EvolutionCreatureEndpoints
{
    public static void MapEvolutionCreatureEndpoints(this WebApplication webApplication, IEvolutionCreatureService service)
    {
        webApplication.MapGet("/api/evo/design/catalog", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetCatalog()))));

        webApplication.MapGet("/api/evo/design/templates", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetTemplates()))));

        webApplication.MapGet("/api/evo/creatures", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.List()))));

        webApplication.MapGet("/api/evo/creatures/{id}", (string id) =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.Get(id)))));

        webApplication.MapPut("/api/evo/creatures", (HttpRequest request) =>
            EndpointHelpers.Try(async () =>
            {
                var creatureRequest = await ReadRequestAsync<EvolutionCreatureRequest>(request);
                return JsonHelper.Ok(service.Save(creatureRequest));
            }));

        webApplication.MapDelete("/api/evo/creatures/{id}", (string id) =>
            EndpointHelpers.Try(() =>
            {
                service.Delete(id);
                return Task.FromResult(JsonHelper.Ok(new { deleted = id }));
            }));

        webApplication.MapPost("/api/evo/creatures/{id}/spawn", (string id, HttpRequest request) =>
            EndpointHelpers.Try(async () =>
            {
                var spawnRequest = await ReadRequestAsync<EvolutionSpawnCreatureRequest>(request);
                service.Spawn(id, spawnRequest?.PositionX, spawnRequest?.PositionY);
                return JsonHelper.Ok(new { spawned = id });
            }));
    }

    /// <summary>A body that is not JSON is the caller's mistake (400), not a server error.</summary>
    static async Task<T?> ReadRequestAsync<T>(HttpRequest request)
    {
        try
        {
            return await JsonHelper.ReadBodyAsync<T>(request);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            throw new ArgumentException("The body is not valid JSON.");
        }
    }
}
