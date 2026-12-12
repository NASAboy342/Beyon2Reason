using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class EvolutionSaveEndpoints
{
    public static void MapEvolutionSaveEndpoints(this WebApplication webApplication, IEvolutionSaveService service)
    {
        webApplication.MapGet("/api/evo/saves", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.List()))));

        webApplication.MapPost("/api/evo/saves", (HttpRequest request) =>
            EndpointHelpers.Try(async () =>
            {
                var saveRequest = await JsonHelper.ReadBodyAsync<EvolutionSaveRequest>(request);
                return JsonHelper.Ok(await service.SaveAsync(saveRequest?.Name));
            }));

        webApplication.MapPost("/api/evo/saves/{id}/load", (string id) =>
            EndpointHelpers.Try(async () =>
            {
                await service.LoadAsync(id);
                return JsonHelper.Ok(new { loaded = id });
            }));

        webApplication.MapDelete("/api/evo/saves/{id}", (string id) =>
            EndpointHelpers.Try(() =>
            {
                service.Delete(id);
                return Task.FromResult(JsonHelper.Ok(new { deleted = id }));
            }));
    }
}
