using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class ApplicationEndpoints
{
    public static void MapApplicationEndpoints(this WebApplication webApplication, IApplicationInformationService service, IAppUpdateService updateService)
    {
        webApplication.MapGet("/api/health", () => JsonHelper.Ok(new { status = "ok" }));

        webApplication.MapGet("/api/app/version", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(service.GetVersion()))));

        // Asks GitHub for the latest release. A failed lookup is a normal answer (status + message), so this is 200 either way.
        webApplication.MapGet("/api/app/update", (CancellationToken cancellationToken) =>
            EndpointHelpers.Try(async () => JsonHelper.Ok(await updateService.CheckForUpdateAsync(cancellationToken))));

        webApplication.MapPost("/api/app/open-release", (HttpRequest request) =>
            EndpointHelpers.Try(async () =>
            {
                var openRequest = await JsonHelper.ReadBodyAsync<OpenReleaseRequest>(request);
                updateService.OpenRelease(openRequest?.Url);
                return JsonHelper.Ok(new { opened = openRequest!.Url });
            }));
    }
}
