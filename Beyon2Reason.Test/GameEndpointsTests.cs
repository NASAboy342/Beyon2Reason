using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;

namespace Beyon2Reason.Test;

/// <summary>Real Kestrel on a random loopback port with the shipped game data.</summary>
public class GameEndpointsTests
{
    private WebApplication _webApplication = null!;
    private HttpClient _httpClient = null!;

    [SetUp]
    public async Task SetUp()
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        var gameRulesService = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), catalog);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _webApplication = builder.Build();
        _webApplication.MapGameEndpoints(catalog, gameRulesService);
        await _webApplication.StartAsync();

        string baseUrl = _webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _httpClient = new HttpClient { BaseAddress = new Uri(baseUrl) };
    }

    [TearDown]
    public async Task TearDown()
    {
        _httpClient.Dispose();
        await _webApplication.StopAsync();
        await _webApplication.DisposeAsync();
    }

    [Test]
    public async Task GetDefinitions_ReturnsTheSeventeenUnitTypesInCamelCase()
    {
        var response = await _httpClient.GetAsync("/api/game/definitions");
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());

        Assert.That((int)response.StatusCode, Is.EqualTo(200));
        var unitDefinitions = (JArray)body["unitDefinitions"]!;
        Assert.That(unitDefinitions, Has.Count.EqualTo(17));
        Assert.That((string?)unitDefinitions[0]["identifier"], Is.EqualTo("commander"));
        Assert.That((string?)unitDefinitions[0]["kind"], Is.EqualTo("commander"));
        var raider = unitDefinitions.Single(unitDefinition => (string?)unitDefinition["identifier"] == "raider");
        Assert.That((string?)raider["kind"], Is.EqualTo("combatUnit"));
        Assert.That((float?)raider["weapons"]![0]!["reloadSeconds"], Is.GreaterThan(0));
    }

    [Test]
    public async Task GetDefinitions_ReturnsTheGameRulesWithTheMetalSpots()
    {
        var response = await _httpClient.GetAsync("/api/game/definitions");
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());

        var gameRules = body["gameRules"]!;
        Assert.That((float?)gameRules["mapWidth"], Is.EqualTo(4096f));
        Assert.That(((JArray)gameRules["metalSpots"]!).Count, Is.EqualTo(22));
        Assert.That((float?)gameRules["commanderRespawn"]!["delaySeconds"], Is.EqualTo(20f));
    }
}
