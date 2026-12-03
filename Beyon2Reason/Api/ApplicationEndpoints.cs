using Beyon2Reason.Helper;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class ApplicationEndpoints
{
    public static void MapApplicationEndpoints(this WebApplication webApplication, IApplicationInformationService service)
    {
        webApplication.MapGet("/api/health", () => JsonHelper.Ok(new { status = "ok" }));

        webApplication.MapGet("/api/app/version", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetVersion()))));
    }
}
