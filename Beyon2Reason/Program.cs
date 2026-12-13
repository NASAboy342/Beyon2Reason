using Microsoft.Extensions.DependencyInjection;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;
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
serviceCollection.AddSingleton<IUnitDefinitionCatalog>(_ => UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath()));
serviceCollection.AddSingleton<IGameRulesService>(serviceProvider =>
    GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), serviceProvider.GetRequiredService<IUnitDefinitionCatalog>()));
serviceCollection.AddSingleton<IEvolutionRulesService>(_ => EvolutionRulesService.LoadFromFile(GameDataPaths.EvolutionRulesFilePath()));
// BEYON2REASON_THREADS: how many threads the evolution tick may use (1 = none, unset or 0 = every core); handy to compare under a debugger.
int evolutionThreads = int.TryParse(Environment.GetEnvironmentVariable("BEYON2REASON_THREADS"), out int requestedThreads) ? requestedThreads : 0;
serviceCollection.AddSingleton<IEvolutionService>(provider => new EvolutionService(provider.GetRequiredService<IEvolutionRulesService>(), evolutionThreads));
serviceCollection.AddSingleton<IEvolutionSaveRepository>(_ => new EvolutionSaveRepository(DataDirectory.EvolutionSavesPath()));
serviceCollection.AddSingleton<IEvolutionSaveService, EvolutionSaveService>();
var serviceProvider = serviceCollection.BuildServiceProvider();

// Load the game data now so a broken data file stops the start with a clear message instead of failing later.
try
{
    serviceProvider.GetRequiredService<IGameRulesService>();
    serviceProvider.GetRequiredService<IEvolutionRulesService>();
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    Environment.ExitCode = 1;
    return;
}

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
webApplication.MapEvolutionEndpoints(serviceProvider.GetRequiredService<IEvolutionService>());
webApplication.MapEvolutionSaveEndpoints(serviceProvider.GetRequiredService<IEvolutionSaveService>());
webApplication.MapGameEndpoints(serviceProvider.GetRequiredService<IUnitDefinitionCatalog>(), serviceProvider.GetRequiredService<IGameRulesService>());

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
