using Microsoft.Extensions.DependencyInjection;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Photino.NET;
using Photino.NET.Server;

// Packaged apps are not launched from their own folder; the static server resolves wwwroot from the current directory.
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

// PhotinoServer has already built the host (its DI container is sealed), so the application services live in a separate container.
var webApplication = PhotinoServer.CreateStaticFileServer(args, out string baseUrl);

var serviceCollection = new ServiceCollection();
serviceCollection.AddSingleton<IApplicationInformationService, ApplicationInformationService>();
serviceCollection.AddSingleton(new SimulationOptions());
serviceCollection.AddSingleton<ISimulationService, SimulationService>();
var serviceProvider = serviceCollection.BuildServiceProvider();

string applicationUrl;
#if DEBUG
int port;
try
{
    port = PortFinder.ChooseFreePort(PortFinder.PreferredPortFrom(Environment.GetEnvironmentVariable("BEYON2REASON_PORT")));
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    Environment.ExitCode = 1;
    return;
}
webApplication.Urls.Add($"http://localhost:{port}");
string portFilePath = PortFinder.PortFilePath();
PortFinder.WritePortFile(portFilePath, port);
Console.WriteLine($"API: http://localhost:{port}");
applicationUrl = "http://localhost:5173"; // the Vite development server (hot reload)
#else
// The cache buster is needed because the WebView caches index.html across restarts.
applicationUrl = $"{baseUrl}/index.html?v={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
#endif

webApplication.MapApplicationEndpoints(serviceProvider.GetRequiredService<IApplicationInformationService>());
webApplication.MapSimulationEndpoints(serviceProvider.GetRequiredService<ISimulationService>());

var window = new PhotinoWindow()
    .SetTitle("Beyon2Reason")
    .SetSize(new System.Drawing.Size(1280, 800))
    .Center()
    .SetResizable(true);

_ = webApplication.RunAsync(); // runs in the background while the window blocks this thread
window.Load(applicationUrl);
window.WaitForClose();
serviceProvider.Dispose(); // stops the simulation thread

#if DEBUG
try { File.Delete(portFilePath); } catch { /* best effort */ }
#endif
