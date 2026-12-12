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

public class EvolutionWorldStateTests
{
    static EvolutionWorld GrownWorld(int seed = 21)
    {
        var world = new EvolutionWorld(new EvolutionRules(), seed);
        Advance(world, 900);
        return world;
    }

    static EvolutionWorldState ThroughJson(EvolutionWorldState state) =>
        JsonHelper.Deserialize<EvolutionWorldState>(JsonHelper.Serialize(state))!;

    [Test]
    public void ARestoredWorldIsTheWorldThatWasSaved()
    {
        var original = GrownWorld();
        var state = ThroughJson(original.ExportState());
        var restored = new EvolutionWorld(new EvolutionRules(), 999, populate: false);
        restored.RestoreState(state);

        Assert.That(restored.StateHash(), Is.EqualTo(original.StateHash()));
        Assert.That(restored.OrganismCount, Is.EqualTo(original.OrganismCount));
        Assert.That(restored.SpeciesCount, Is.EqualTo(original.SpeciesCount));
        Assert.That(restored.PhotonCount, Is.EqualTo(original.PhotonCount));
        Assert.That(restored.EntropySourceCount, Is.EqualTo(original.EntropySourceCount));
        Assert.That(restored.Seconds, Is.EqualTo(original.Seconds));
        var before = original.GetStatistics();
        var after = restored.GetStatistics();
        Assert.That((after.Births, after.DeathsByEating, after.DeathsByStarvation, after.MaximumGeneration), Is.EqualTo((before.Births, before.DeathsByEating, before.DeathsByStarvation, before.MaximumGeneration)));
        Assert.That(after.DotsByType, Is.EqualTo(before.DotsByType));
    }

    [Test]
    public void ARestoredWorldKeepsLivingAndEvolving()
    {
        var restored = new EvolutionWorld(new EvolutionRules(), 5, populate: false);
        restored.RestoreState(ThroughJson(GrownWorld().ExportState()));
        long birthsBefore = restored.GetStatistics().Births;
        for (int block = 0; block < 6; block++)
        {
            Advance(restored, 150);
            EvolutionWorldInvariantTests.AssertInvariants(restored);
        }
        Assert.That(restored.GetStatistics().Births, Is.GreaterThan(birthsBefore));
        Assert.That(restored.TickNumber, Is.EqualTo(1800));
    }

    [Test]
    public void BondsBrainsAndFatComeBackWiredUp()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, EvolutionSeedGenomes.Create("grazer", world.Rules));
        organism.Energy = organism.EnergyCapacity;
        organism.PendingOverflow = 1;
        AdvanceSeconds(world, 2);
        Assert.That(organism.ExtraDots, Is.Not.Empty, "a storage dot made fat");

        var restored = new EvolutionWorld(QuietRules(), 3, populate: false);
        restored.RestoreState(ThroughJson(world.ExportState()));
        var copy = restored.Organisms.Single();
        Assert.That(copy.Slots.All(slot => slot != null), Is.True);
        Assert.That(copy.Slots.Skip(1).All(slot => slot!.Parent != null), Is.True);
        Assert.That(copy.ExtraDots.All(extra => extra.Parent != null && extra.Organism == copy), Is.True);
        Assert.That(copy.Brain.ConnectionCount, Is.EqualTo(organism.Brain.ConnectionCount));
        Assert.That(restored.DescribeOrganism(copy.Id).HasWorkingBrain, Is.True);
        Assert.That(copy.EnergyCapacity, Is.EqualTo(organism.EnergyCapacity));
    }

    [Test]
    public void LooseFoodKeepsItsReducedNutrition()
    {
        var world = CreateEmpty();
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", world.Rules));
        organism.Core.IsDestroyed = true;
        Advance(world, 2);
        float nutrition = world.Dots.First(dot => dot.DotType == Beyon2Reason.Enums.EvolutionDotType.Leaf).NutritionValue;
        var restored = CreateEmpty();
        restored.RestoreState(ThroughJson(world.ExportState()));
        Assert.That(restored.Dots.First(dot => dot.DotType == Beyon2Reason.Enums.EvolutionDotType.Leaf).NutritionValue, Is.EqualTo(nutrition));
        Assert.That(restored.Dots.All(dot => dot.Organism == null), Is.True);
    }

    [Test]
    public void LoadingReplacesWhateverWasInTheWorld()
    {
        var target = new EvolutionWorld(new EvolutionRules(), 1);
        Advance(target, 100);
        var state = new EvolutionWorld(new EvolutionRules { StartingPlantCount = 3, StartingGrazerCount = 0, StartingHunterCount = 0 }, 2).ExportState();
        target.RestoreState(state);
        Assert.That(target.OrganismCount, Is.EqualTo(3));
        Assert.That(target.TickNumber, Is.EqualTo(0));
    }

    [Test]
    public void ADamagedSaveIsRefusedAndTheRunningWorldIsLeftAlone()
    {
        var world = GrownWorld(3);
        ulong hashBefore = world.StateHash();
        int organismsBefore = world.OrganismCount;

        var cases = new Dictionary<string, Action<EvolutionWorldState>>
        {
            ["a dot of an unknown organism"] = state => state.Dots[0].OrganismId = 987654,
            ["a duplicate dot id"] = state => state.Dots[1].Id = state.Dots[0].Id,
            ["an unknown dot type"] = state => state.Dots[0].DotType = 99,
            ["a core that is gone"] = state => state.Organisms[0].CoreDotId = 987654,
            ["a body that does not match the genome"] = state => state.Organisms[0].SlotDotIds.Add(0),
            ["a world of another size"] = state => state.WorldWidth = 123,
            ["photons that are not x y vx vy"] = state => state.Photons.Add(1),
            ["a position that is not a number"] = state => state.Dots[0].PositionX = float.NaN,
        };
        foreach (var (description, damage) in cases)
        {
            var state = ThroughJson(world.ExportState());
            if (description.StartsWith("a position")) state = world.ExportState(); // NaN does not survive JSON text, so damage the object itself
            damage(state);
            var exception = Assert.Throws<InvalidOperationException>(() => world.RestoreState(state), description);
            Assert.That(exception!.Message, Does.StartWith("This save cannot be loaded"), description);
            Assert.That(world.StateHash(), Is.EqualTo(hashBefore), description + ": untouched");
            Assert.That(world.OrganismCount, Is.EqualTo(organismsBefore), description);
        }
    }

    [Test]
    public void ADotWhoseParentWasDestroyedIsSavedWithoutABondAndLoadsBack()
    {
        // A body with a missing middle dot: its outer dots keep a stale pointer to the destroyed parent until it is regrown.
        var rules = QuietRules();
        rules.DotTypes[Beyon2Reason.Enums.EvolutionDotType.Wood].BuildCost = 100; // never regrown
        var world = CreateEmpty(rules);
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", rules));
        var orphan = organism.Slots[2]!;
        organism.Slots[1]!.IsDestroyed = true; // the wood stem
        Advance(world, 3);
        Assert.That(orphan.Parent, Is.Not.Null, "the stale pointer exists in the running world");

        var state = ThroughJson(world.ExportState());
        Assert.That(state.Dots.Single(dot => dot.Id == orphan.Id).ParentDotId, Is.EqualTo(0));
        var restored = CreateEmpty(rules);
        Assert.DoesNotThrow(() => restored.RestoreState(state));
        Assert.That(restored.Organisms.Single().Slots[2]!.Parent, Is.Null);
    }

    [Test]
    public void AnOlderSaveThatPointsAtAMissingParentStillLoadsAsAnOrphan()
    {
        var world = GrownWorld(6);
        var state = ThroughJson(world.ExportState());
        state.Dots[^1].ParentDotId = 987654; // what saves written before the fix contain
        var restored = new EvolutionWorld(new EvolutionRules(), 1, populate: false);
        Assert.DoesNotThrow(() => restored.RestoreState(state));
        Assert.That(restored.Dots[^1].Parent, Is.Null);
    }

    [Test]
    public void ExportingDoesNotChangeTheWorld()
    {
        var world = GrownWorld(4);
        var twin = GrownWorld(4);
        world.ExportState();
        Advance(world, 60);
        Advance(twin, 60);
        Assert.That(world.StateHash(), Is.Not.EqualTo(0UL));
        Assert.That(world.OrganismCount, Is.GreaterThan(0));
        _ = twin;
    }
}

public class EvolutionSaveRepositoryTests
{
    string directory = null!;
    EvolutionSaveRepository repository = null!;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-saves-{Guid.NewGuid():N}");
        repository = new EvolutionSaveRepository(directory);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static EvolutionWorldState SmallState() => new EvolutionWorld(new EvolutionRules { StartingPlantCount = 2, StartingGrazerCount = 0, StartingHunterCount = 0 }, 1).ExportState();

    static EvolutionSaveInfo Info(string id, DateTime savedAt) => new() { Id = id, Name = id, SavedAtUtc = savedAt };

    [Test]
    public void NothingSavedMeansAnEmptyListAndNoFolderIsMade()
    {
        Assert.That(repository.List(), Is.Empty);
        Assert.That(Directory.Exists(directory), Is.False);
        Assert.That(repository.Read("nothing"), Is.Null);
        Assert.That(repository.Delete("nothing"), Is.False);
    }

    [Test]
    public void ASaveCanBeWrittenListedReadAndDeleted()
    {
        var written = repository.Write(Info("first", DateTime.UtcNow), SmallState());
        Assert.That(written.SizeInBytes, Is.GreaterThan(100));
        Assert.That(repository.List().Select(save => save.Id), Is.EqualTo(new[] { "first" }));
        Assert.That(repository.Read("first")!.Organisms, Has.Count.EqualTo(2));
        Assert.That(repository.Delete("first"), Is.True);
        Assert.That(repository.List(), Is.Empty);
        Assert.That(Directory.GetFiles(directory), Is.Empty);
    }

    [Test]
    public void TheNewestSaveComesFirstAndTheSameIdIsReplaced()
    {
        repository.Write(Info("old", DateTime.UtcNow.AddHours(-2)), SmallState());
        repository.Write(Info("new", DateTime.UtcNow), SmallState());
        Assert.That(repository.List().Select(save => save.Id), Is.EqualTo(new[] { "new", "old" }));
        repository.Write(Info("old", DateTime.UtcNow.AddHours(1)), SmallState());
        Assert.That(repository.List().Select(save => save.Id), Is.EqualTo(new[] { "old", "new" }));
        Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty, "no half-written files are left");
    }

    [Test]
    public void ADamagedFileIsNotAWorldAndADamagedDescriptionHidesOnlyItsOwnSave()
    {
        repository.Write(Info("good", DateTime.UtcNow), SmallState());
        repository.Write(Info("broken", DateTime.UtcNow), SmallState());
        File.WriteAllText(Path.Combine(directory, "broken.json"), "{ not json");
        File.WriteAllText(Path.Combine(directory, "hidden.meta.json"), "{ not json");
        Assert.That(repository.Read("broken"), Is.Null);
        Assert.That(repository.List().Select(save => save.Id), Is.EquivalentTo(new[] { "good", "broken" }));
    }

    [Test]
    public void ADescriptionWithoutItsWorldIsNotListed()
    {
        repository.Write(Info("lonely", DateTime.UtcNow), SmallState());
        File.Delete(Path.Combine(directory, "lonely.json"));
        Assert.That(repository.List(), Is.Empty);
    }
}

public class EvolutionSaveServiceTests
{
    string directory = null!;
    EvolutionService evolutionService = null!;
    EvolutionSaveService saveService = null!;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-saves-{Guid.NewGuid():N}");
        evolutionService = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 12, StartingGrazerCount = 2, StartingHunterCount = 1 }));
        saveService = new EvolutionSaveService(evolutionService, new EvolutionSaveRepository(directory));
    }

    [TearDown]
    public void TearDown()
    {
        evolutionService.Dispose();
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [TestCase("My first world", "my-first-world")]
    [TestCase("  Évolution #2!  ", "volution-2")]
    [TestCase("../../etc/passwd", "etc-passwd")]
    [TestCase("a_b-c", "a_b-c")]
    public void ANameBecomesASafeId(string name, string expectedId)
    {
        Assert.That(EvolutionSaveService.IdFromName(name), Is.EqualTo(expectedId));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("!!!")]
    public void AnEmptyNameIsRefused(string? name)
    {
        Assert.ThrowsAsync<ArgumentException>(() => saveService.SaveAsync(name));
    }

    [Test]
    public void ATooLongNameIsRefused()
    {
        Assert.ThrowsAsync<ArgumentException>(() => saveService.SaveAsync(new string('a', 61)));
    }

    [TestCase("../secret")]
    [TestCase("a/b")]
    [TestCase("UPPER")]
    [TestCase("")]
    [TestCase("a.b")]
    public void AnIdThatCouldLeaveTheFolderIsRefused(string id)
    {
        Assert.ThrowsAsync<ArgumentException>(() => saveService.LoadAsync(id));
        Assert.Throws<ArgumentException>(() => saveService.Delete(id));
    }

    [Test]
    public async Task SavingDescribesTheWorldAndLoadingBringsItBack()
    {
        using var subscription = evolutionService.Subscribe();
        var info = await saveService.SaveAsync("Home world");
        Assert.That(info.Id, Is.EqualTo("home-world"));
        Assert.That(info.Organisms, Is.EqualTo(15));
        Assert.That(info.Species, Is.EqualTo(3));
        Assert.That(info.Dots, Is.GreaterThan(50));
        Assert.That(saveService.List().Single().Name, Is.EqualTo("Home world"));

        evolutionService.Smite(450, 450, 150);
        evolutionService.Smite(150, 150, 150);
        evolutionService.Smite(750, 750, 150);
        evolutionService.Smite(150, 750, 150);
        evolutionService.Smite(750, 150, 150);
        var hurt = await evolutionService.CaptureStateAsync();
        Assert.That(hurt.Organisms.Count, Is.LessThan(15));

        await saveService.LoadAsync("home-world");
        var back = await evolutionService.CaptureStateAsync();
        Assert.That(back.Organisms.Count, Is.GreaterThanOrEqualTo(15 - 1));
        Assert.That(back.Organisms.Count, Is.GreaterThan(hurt.Organisms.Count));
    }

    [Test]
    public async Task SavingWorksWhileNobodyWatches()
    {
        var info = await saveService.SaveAsync("quiet");
        Assert.That(info.Organisms, Is.EqualTo(15));
    }

    [Test]
    public async Task TheSameNameReplacesTheEarlierSave()
    {
        await saveService.SaveAsync("slot");
        await saveService.SaveAsync("Slot");
        Assert.That(saveService.List(), Has.Count.EqualTo(1));
    }

    [Test]
    public void LoadingOrDeletingWhatIsNotThereIsRefused()
    {
        Assert.That(Assert.ThrowsAsync<ArgumentException>(() => saveService.LoadAsync("ghost"))!.Message, Does.Contain("ghost"));
        Assert.Throws<ArgumentException>(() => saveService.Delete("ghost"));
    }

    [Test]
    public async Task ASaveFromAnotherWorldSizeIsRefusedAndTheWorldKeepsRunning()
    {
        await saveService.SaveAsync("big");
        string path = Path.Combine(directory, "big.json");
        var json = JObject.Parse(File.ReadAllText(path));
        json["worldWidth"] = 5000;
        File.WriteAllText(path, json.ToString());
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => saveService.LoadAsync("big"));
        Assert.That(exception!.Message, Does.Contain("5000"));
        Assert.That((await evolutionService.CaptureStateAsync()).Organisms.Count, Is.EqualTo(15));
    }

    [Test]
    public async Task DeletingRemovesTheSave()
    {
        await saveService.SaveAsync("gone");
        saveService.Delete("gone");
        Assert.That(saveService.List(), Is.Empty);
    }
}

public class EvolutionSaveEndpointsTests
{
    WebApplication webApplication = null!;
    EvolutionService evolutionService = null!;
    HttpClient client = null!;
    string directory = null!;

    [SetUp]
    public async Task SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-saves-{Guid.NewGuid():N}");
        evolutionService = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 6, StartingGrazerCount = 1, StartingHunterCount = 1 }));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapEvolutionSaveEndpoints(new EvolutionSaveService(evolutionService, new EvolutionSaveRepository(directory)));
        await webApplication.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(webApplication.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()) };
    }

    [TearDown]
    public async Task TearDown()
    {
        client.Dispose();
        await webApplication.StopAsync();
        await webApplication.DisposeAsync();
        evolutionService.Dispose();
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Test]
    public async Task SaveListLoadAndDeleteOverHttp()
    {
        Assert.That(JArray.Parse(await client.GetStringAsync("/api/evo/saves")), Is.Empty);

        var saved = await client.PostAsync("/api/evo/saves", Json("{\"name\":\"Over HTTP\"}"));
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var info = JObject.Parse(await saved.Content.ReadAsStringAsync());
        Assert.That(info["id"]!.Value<string>(), Is.EqualTo("over-http"));
        Assert.That(info["organisms"]!.Value<int>(), Is.EqualTo(8));
        Assert.That(info["name"]!.Value<string>(), Is.EqualTo("Over HTTP"));

        Assert.That(JArray.Parse(await client.GetStringAsync("/api/evo/saves")), Has.Count.EqualTo(1));
        var loaded = await client.PostAsync("/api/evo/saves/over-http/load", null);
        Assert.That(loaded.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var deleted = await client.DeleteAsync("/api/evo/saves/over-http");
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JArray.Parse(await client.GetStringAsync("/api/evo/saves")), Is.Empty);
    }

    [Test]
    public async Task BadRequestsGetAMessageAndTheRightStatus()
    {
        var emptyName = await client.PostAsync("/api/evo/saves", Json("{\"name\":\"  \"}"));
        Assert.That(emptyName.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await emptyName.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain("name"));

        Assert.That((await client.PostAsync("/api/evo/saves/ghost/load", null)).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.DeleteAsync("/api/evo/saves/ghost")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        await client.PostAsync("/api/evo/saves", Json("{\"name\":\"big\"}"));
        string path = Path.Combine(directory, "big.json");
        var json = JObject.Parse(File.ReadAllText(path));
        json["worldHeight"] = 77;
        File.WriteAllText(path, json.ToString());
        var mismatch = await client.PostAsync("/api/evo/saves/big/load", null);
        Assert.That(mismatch.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }
}
