using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionRuleSettingsServiceTests
{
    string directory = null!;
    string overridesPath = null!;
    EvolutionRules rules = null!;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-rules-{Guid.NewGuid():N}");
        overridesPath = Path.Combine(directory, "evolution-rule-overrides.json");
        rules = new EvolutionRules();
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    EvolutionRuleSettingsService Create(EvolutionRules? forRules = null) => new(forRules ?? rules, new EvolutionRuleOverridesRepository(overridesPath));

    [Test]
    public void EveryRuleOfTheCatalogExistsAndItsShippedValueIsInsideItsRange()
    {
        foreach (var definition in EvolutionRuleCatalog.Definitions)
        {
            Assert.That(typeof(EvolutionRules).GetProperty(definition.PropertyName), Is.Not.Null, definition.Key);
            Assert.That(definition.Minimum, Is.LessThan(definition.Maximum), definition.Key);
            Assert.That(definition.Step, Is.GreaterThan(0), definition.Key);
        }
        foreach (var info in Create().Get().Rules)
        {
            Assert.That(info.Value, Is.InRange(info.Minimum, info.Maximum), $"{info.Key} (code default)");
            Assert.That(info.IsChanged, Is.False);
        }
    }

    [Test]
    public void TheNumbersOfTheShippedFileAreInsideTheRangesToo()
    {
        var shipped = EvolutionRulesService.LoadFromFile(GameDataPaths.EvolutionRulesFilePath());
        foreach (var info in Create(shipped.Rules).Get().Rules)
            Assert.That(info.Value, Is.InRange(info.Minimum, info.Maximum), $"{info.Key} (GameData file)");
    }

    [Test]
    public void KeysAreUniqueAndEveryRuleBelongsToAGroup()
    {
        var keys = EvolutionRuleCatalog.Definitions.Select(definition => definition.Key).ToList();
        Assert.That(keys, Is.Unique);
        var groups = EvolutionRuleCatalog.Groups.Select(group => group.Id).ToHashSet();
        Assert.That(EvolutionRuleCatalog.Definitions.All(definition => groups.Contains(definition.GroupId)), Is.True);
    }

    [Test]
    public void TheEditableRulesAreNotTheOnesThatSizeArraysOrTheGrid()
    {
        var properties = EvolutionRuleCatalog.Definitions.Select(definition => definition.PropertyName).ToList();
        Assert.That(properties, Does.Not.Contain(nameof(EvolutionRules.WorldWidth)));
        Assert.That(properties, Does.Not.Contain(nameof(EvolutionRules.MaximumPhotonCount)));
        Assert.That(properties, Does.Not.Contain(nameof(EvolutionRules.RadarRangeInRadii))); // sets the physics grid once, when a world is built
        Assert.That(properties, Does.Not.Contain(nameof(EvolutionRules.MaximumDotCount)));
    }

    [Test]
    public void AnUpdateChangesTheLiveRulesAndKeepsOnlyWhatDiffersFromTheShippedValues()
    {
        var service = Create();
        var settings = service.Update(new Dictionary<string, double> { ["photonEnergy"] = 0.5, ["airDragPerSecond"] = rules.AirDragPerSecond });

        Assert.That(rules.PhotonEnergy, Is.EqualTo(0.5f));
        Assert.That(settings.HasOverrides, Is.True);
        Assert.That(settings.Rules.Single(rule => rule.Key == "photonEnergy"), Has.Property("IsChanged").True.And.Property("ShippedValue").EqualTo(0.35).Within(1e-6));
        Assert.That(settings.Rules.Single(rule => rule.Key == "airDragPerSecond").IsChanged, Is.False); // the same as shipped: not an override
        Assert.That(JsonHelper.Deserialize<Dictionary<string, double>>(File.ReadAllText(overridesPath)), Is.EqualTo(new Dictionary<string, double> { ["photonEnergy"] = 0.5 }));
    }

    [Test]
    public void AnUpdateIsTheCompleteSetSoARuleLeftOutGoesBackToTheShippedValue()
    {
        var service = Create();
        service.Update(new Dictionary<string, double> { ["photonEnergy"] = 0.5, ["maximumSpeed"] = 100 });
        service.Update(new Dictionary<string, double> { ["maximumSpeed"] = 100 });
        Assert.That(rules.PhotonEnergy, Is.EqualTo(0.35f));
        Assert.That(rules.MaximumSpeed, Is.EqualTo(100f));
    }

    [Test]
    public void AnEmptyUpdateRemovesTheFile()
    {
        var service = Create();
        service.Update(new Dictionary<string, double> { ["photonEnergy"] = 0.5 });
        Assert.That(File.Exists(overridesPath), Is.True);
        service.Update(new Dictionary<string, double>());
        service.Update(null);
        Assert.That(File.Exists(overridesPath), Is.False);
        Assert.That(rules.PhotonEnergy, Is.EqualTo(0.35f));
    }

    [Test]
    public void ChangesSurviveARestart()
    {
        Create().Update(new Dictionary<string, double> { ["corpseDecaySeconds"] = 60, ["maximumOrganismCount"] = 300 });

        var freshRules = new EvolutionRules();
        var restarted = Create(freshRules); // a new service over the same folder, like a new start of the app
        Assert.That(freshRules.CorpseDecaySeconds, Is.EqualTo(60f));
        Assert.That(freshRules.MaximumOrganismCount, Is.EqualTo(300));
        Assert.That(restarted.Get().Rules.Single(rule => rule.Key == "corpseDecaySeconds").ShippedValue, Is.EqualTo(40)); // "shipped" is still what the file said
    }

    [Test]
    public void ResetGoesBackToTheShippedValuesAndRemovesTheFile()
    {
        var service = Create();
        service.Update(new Dictionary<string, double> { ["photonEnergy"] = 0.9, ["mouthBiteDamage"] = 2 });
        var settings = service.Reset();
        Assert.That(settings.HasOverrides, Is.False);
        Assert.That(settings.Rules.Any(rule => rule.IsChanged), Is.False);
        Assert.That((rules.PhotonEnergy, rules.MouthBiteDamage), Is.EqualTo((0.35f, 1f)));
        Assert.That(File.Exists(overridesPath), Is.False);
    }

    [TestCase("nonsense", 1.0, "not a rule")]
    [TestCase("photonEnergy", double.NaN, "number")]
    [TestCase("photonEnergy", double.PositiveInfinity, "number")]
    [TestCase("photonEnergy", 0.01, "between")]
    [TestCase("photonEnergy", 5.0, "between")]
    [TestCase("maximumOrganismCount", 100.5, "whole number")]
    [TestCase("decayPhotonsMaximum", 9.0, "between")]
    public void ARefusedValueIsAnArgumentErrorWithAMessageAndNothingChanges(string key, double value, string expectedPartOfMessage)
    {
        var service = Create();
        service.Update(new Dictionary<string, double> { ["mouthBiteDamage"] = 2 });
        var exception = Assert.Throws<ArgumentException>(() => service.Update(new Dictionary<string, double> { ["mouthBiteDamage"] = 1.5, [key] = value }));
        Assert.That(exception!.Message, Does.Contain(expectedPartOfMessage));
        Assert.That(rules.MouthBiteDamage, Is.EqualTo(2f)); // the failed update did not touch the world or the file
        Assert.That(JsonHelper.Deserialize<Dictionary<string, double>>(File.ReadAllText(overridesPath)), Is.EqualTo(new Dictionary<string, double> { ["mouthBiteDamage"] = 2 }));
    }

    [Test]
    public void ACombinationTheRulesCheckerRefusesIsRefusedAndNothingChanges()
    {
        var service = Create();
        var exception = Assert.Throws<ArgumentException>(() => service.Update(new Dictionary<string, double> { ["decayPhotonsMinimum"] = 5, ["decayPhotonsMaximum"] = 2 }));
        Assert.That(exception!.Message, Does.Contain("decayPhotons"));
        Assert.That((rules.DecayPhotonsMinimum, rules.DecayPhotonsMaximum), Is.EqualTo((1, 3)));
    }

    [Test]
    public void EveryPresetIsCompleteInsideTheRangesAndAcceptedAsAnUpdate()
    {
        var service = Create();
        var presets = service.Get().Presets;
        Assert.That(presets.Select(preset => preset.Id), Is.EqualTo(new[] { "lush-garden", "harsh-desert", "hunters-paradise", "slow-motion-life" }));
        foreach (var preset in presets)
        {
            Assert.That(preset.Values, Is.Not.Empty, preset.Id);
            Assert.That(preset.Name, Is.Not.Empty);
            Assert.That(preset.Description, Is.Not.Empty);
            foreach (var (key, value) in preset.Values)
            {
                var definition = EvolutionRuleCatalog.Find(key)!;
                Assert.That(value, Is.InRange(definition.Minimum, definition.Maximum), $"{preset.Id}.{key}");
            }
            Assert.DoesNotThrow(() => service.Update(preset.Values), preset.Id);
            service.Reset();
        }
    }

    [Test]
    public void ThePresetsPushTheWorldTheWayTheirNamesSay()
    {
        var presets = Create().Get().Presets.ToDictionary(preset => preset.Id);
        Assert.That(presets["lush-garden"].Values["photonsPerSourcePerSecond"], Is.GreaterThan(70));
        Assert.That(presets["harsh-desert"].Values["photonsPerSourcePerSecond"], Is.LessThan(70));
        Assert.That(presets["hunters-paradise"].Values["mouthBiteDamage"], Is.GreaterThan(1));
        Assert.That(presets["hunters-paradise"].Values["mouthBiteCooldownSeconds"], Is.LessThan(0.5));
        Assert.That(presets["slow-motion-life"].Values["maximumSpeed"], Is.LessThan(60));
        Assert.That(presets["slow-motion-life"].Values["airDragPerSecond"], Is.GreaterThan(1.6));
    }

    [Test]
    public void ADamagedOverridesFileIsIgnoredNotACrash()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(overridesPath, "{ this is not json");
        var service = Create();
        Assert.That(service.Get().HasOverrides, Is.False);
        Assert.That(rules.PhotonEnergy, Is.EqualTo(0.35f));
    }

    [Test]
    public void AHandEditedFileKeepsTheGoodEntriesAndDropsTheBadOnes()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(overridesPath, """{"photonEnergy":0.6,"unknownRule":3,"maximumSpeed":99999,"maximumOrganismCount":10.5}""");
        var freshRules = new EvolutionRules();
        Create(freshRules);
        Assert.That(freshRules.PhotonEnergy, Is.EqualTo(0.6f));
        Assert.That(freshRules.MaximumSpeed, Is.EqualTo(60f));
        Assert.That(freshRules.MaximumOrganismCount, Is.EqualTo(450));
    }

    [Test]
    public void ARuleChangeReachesTheRunningWorldAtOnce()
    {
        var worldRules = QuietRules();
        worldRules.StartingEntropySourceCount = 0;
        var world = CreateEmpty(worldRules);
        world.AddEntropySource(450, 450);
        var service = Create(worldRules);

        Advance(world, 30);
        int withLight = world.PhotonCount;
        Assert.That(withLight, Is.GreaterThan(30));

        service.Update(new Dictionary<string, double> { ["photonsPerSourcePerSecond"] = 10 });
        int before = world.PhotonCount;
        Advance(world, 30); // one second at 10 per second: at most ~10 new photons (a few may leave the world)
        Assert.That(world.PhotonCount - before, Is.LessThan(15));
    }

    [Test]
    public void TheShippedGameDataFileIsNeverWritten()
    {
        string path = GameDataPaths.EvolutionRulesFilePath();
        DateTime writtenBefore = File.GetLastWriteTimeUtc(path);
        var service = Create(EvolutionRulesService.LoadFromFile(path).Rules);
        service.Update(new Dictionary<string, double> { ["photonEnergy"] = 0.8 });
        service.Reset();
        Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(writtenBefore));
    }
}

public class EvolutionRuleEndpointsTests
{
    WebApplication webApplication = null!;
    HttpClient client = null!;
    string directory = null!;
    EvolutionRules rules = null!;

    [SetUp]
    public async Task SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-rules-{Guid.NewGuid():N}");
        rules = new EvolutionRules();
        var service = new EvolutionRuleSettingsService(rules, new EvolutionRuleOverridesRepository(Path.Combine(directory, "overrides.json")));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapEvolutionRuleEndpoints(service);
        await webApplication.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };
    }

    [TearDown]
    public async Task TearDown()
    {
        client.Dispose();
        await webApplication.StopAsync();
        await webApplication.DisposeAsync();
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Test]
    public async Task GetListsTheRulesGroupsAndPresetsInCamelCase()
    {
        var body = JObject.Parse(await client.GetStringAsync("/api/evo/rules"));
        Assert.That(body["hasOverrides"]!.Value<bool>(), Is.False);
        Assert.That(body["groups"]!.Select(group => group["id"]!.Value<string>()), Is.EqualTo(new[] { "light", "life", "hunting", "movement" }));
        var rule = body["rules"]!.Single(candidate => candidate["key"]!.Value<string>() == "photonEnergy");
        Assert.That(rule["label"]!.Value<string>(), Is.Not.Empty);
        Assert.That((rule["minimum"]!.Value<double>(), rule["maximum"]!.Value<double>(), rule["value"]!.Value<double>()), Is.EqualTo((0.05, 1.0, 0.35)).Within(1e-6));
        Assert.That(rule["isChanged"]!.Value<bool>(), Is.False);
        Assert.That(body["presets"]![0]!["values"]!.Type, Is.EqualTo(JTokenType.Object));
    }

    [Test]
    public async Task PutAppliesAndReturnsTheNewState()
    {
        var response = await client.PutAsync("/api/evo/rules", Json("""{"values":{"photonEnergy":0.6,"maximumSpeed":90}}"""));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body["hasOverrides"]!.Value<bool>(), Is.True);
        Assert.That(body["rules"]!.Count(rule => rule["isChanged"]!.Value<bool>()), Is.EqualTo(2));
        Assert.That((rules.PhotonEnergy, rules.MaximumSpeed), Is.EqualTo((0.6f, 90f)));
    }

    [TestCase("""{"values":{"nonsense":1}}""", "not a rule")]
    [TestCase("""{"values":{"photonEnergy":99}}""", "between")]
    [TestCase("""{"values":{"decayPhotonsMinimum":5,"decayPhotonsMaximum":1}}""", "decayPhotons")]
    [TestCase("{ nope", "not valid JSON")]
    public async Task PutRefusalsAre400WithAMessage(string body, string expectedPartOfMessage)
    {
        var response = await client.PutAsync("/api/evo/rules", Json(body));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await response.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain(expectedPartOfMessage));
    }

    [Test]
    public async Task ResetGoesBackToTheShippedValues()
    {
        await client.PutAsync("/api/evo/rules", Json("""{"values":{"photonEnergy":0.6}}"""));
        var response = await client.PostAsync("/api/evo/rules/reset", null);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JObject.Parse(await response.Content.ReadAsStringAsync())["hasOverrides"]!.Value<bool>(), Is.False);
        Assert.That(rules.PhotonEnergy, Is.EqualTo(0.35f));
    }
}
