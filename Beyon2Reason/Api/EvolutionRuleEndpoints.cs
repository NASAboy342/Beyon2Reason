using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class EvolutionRuleEndpoints
{
    public static void MapEvolutionRuleEndpoints(this WebApplication webApplication, IEvolutionRuleSettingsService service)
    {
        webApplication.MapGet("/api/evo/rules", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.Get()))));

        webApplication.MapPut("/api/evo/rules", (HttpRequest request) =>
            EndpointHelpers.Try(async () =>
            {
                UpdateRulesRequest? updateRequest;
                try
                {
                    updateRequest = await JsonHelper.ReadBodyAsync<UpdateRulesRequest>(request);
                }
                catch (Newtonsoft.Json.JsonException)
                {
                    throw new ArgumentException("The body is not valid JSON.");
                }
                return JsonHelper.Ok(service.Update(updateRequest?.Values));
            }));

        webApplication.MapPost("/api/evo/rules/reset", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.Reset()))));
    }
}
