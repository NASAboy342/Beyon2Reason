using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionBrainActivityTests
{
    [Test]
    public void TheDetailCarriesEveryNeuronInTheBrainsOwnOrder()
    {
        var rules = QuietRules();
        var world = CreateEmpty(rules);
        var grazer = Spawn(world, EvolutionSeedGenomes.Create("grazer", rules));
        Advance(world, 12);

        var detail = world.DescribeOrganism(grazer.Id);
        Assert.That(detail.Activations, Is.Not.Null);
        Assert.That(detail.Activations!.Length, Is.EqualTo(detail.InputNeurons + detail.HiddenNeurons + detail.OutputNeurons));
        Assert.That(detail.Activations.Take(detail.InputNeurons).Any(value => value != 0), Is.True); // the core's bias is always 1
        Assert.That(detail.Activations.All(float.IsFinite), Is.True);
    }

    [Test]
    public void ABrainThatSeesFoodShowsItOnTheInputsAndOnTheOutputs()
    {
        var rules = QuietRules();
        var world = CreateEmpty(rules);
        var grazer = Spawn(world, EvolutionSeedGenomes.Create("grazer", rules));
        world.DropFood(grazer.Core.PositionX + 6, grazer.Core.PositionY, 3);
        Advance(world, 12);
        var detail = world.DescribeOrganism(grazer.Id);
        var outputs = detail.Activations!.Skip(detail.InputNeurons + detail.HiddenNeurons).ToArray();
        Assert.That(outputs.Any(value => Math.Abs(value) > 0.05f), Is.True);
    }

    [Test]
    public void AnOrganismThatIsNotThereHasNoActivations() =>
        Assert.That(CreateEmpty().DescribeOrganism(12345).Activations, Is.Null);

    [Test]
    public void TheCopyOfTheActivationsIsNotTheBrainsOwnArray()
    {
        var rules = QuietRules();
        var organism = Spawn(CreateEmpty(rules), EvolutionSeedGenomes.Create("grazer", rules));
        var copy = organism.Brain.GetActivations();
        copy[0] = 99;
        Assert.That(organism.Brain.GetActivations()[0], Is.Not.EqualTo(99f));
    }
}

public class EvolutionOrganismGenomeTests
{
    [Test]
    public void ACopyOfALivingGenomeIsNotTheWorldsOwn()
    {
        var rules = QuietRules();
        var world = CreateEmpty(rules);
        var organism = Spawn(world, EvolutionSeedGenomes.Create("hunter", rules));
        var copy = world.CopyGenomeOf(organism.Id)!;
        Assert.That(copy.OrganismId, Is.EqualTo(organism.Id));
        Assert.That(copy.Genome.Body.Count, Is.EqualTo(organism.Genome.Body.Count));
        copy.Genome.Body.Clear();
        Assert.That(organism.Genome.Body, Is.Not.Empty);
    }

    [Test]
    public void ADeadOrMissingOrganismHasNoCopy()
    {
        var rules = QuietRules();
        var world = CreateEmpty(rules);
        var organism = Spawn(world, EvolutionSeedGenomes.Create("plant", rules));
        organism.IsAlive = false;
        Assert.That(world.CopyGenomeOf(organism.Id), Is.Null);
        Assert.That(world.CopyGenomeOf(424242), Is.Null);
    }

    [TestCase(11)]
    [TestCase(12)]
    [TestCase(13)]
    public void EveryGenomeThatEvolutionMakesIsAValidDesign(int seed)
    {
        var rules = new EvolutionRules();
        var validator = new EvolutionGenomeValidator(rules);
        var world = new EvolutionWorld(rules, seed);
        Advance(world, 900);
        var refused = new List<string>();
        foreach (var organism in world.Organisms)
        {
            try { validator.Validate(organism.Genome); }
            catch (ArgumentException exception) { refused.Add($"#{organism.Id} (generation {organism.Generation}): {exception.Message}"); }
        }
        Assert.That(world.Organisms.Count, Is.GreaterThan(20));
        Assert.That(refused, Is.Empty, "Evolution made genomes the designer would refuse:\n" + string.Join("\n", refused));
    }
}

public class EvolutionInspectionEndpointsTests
{
    WebApplication webApplication = null!;
    EvolutionService evolutionService = null!;
    HttpClient client = null!;

    [SetUp]
    public async Task SetUp()
    {
        evolutionService = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 3, StartingGrazerCount = 2, StartingHunterCount = 1 }));
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapEvolutionEndpoints(evolutionService);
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
    }

    [Test]
    public async Task TheGenomeRouteGivesTheGenomeOfALivingOrganism()
    {
        // organism ids start at 1 in a new world
        var response = await client.GetAsync("/api/evo/organisms/1/genome");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = JObject.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body["organismId"]!.Value<int>(), Is.EqualTo(1));
        Assert.That(body["genome"]!["body"]!.Count(), Is.GreaterThan(1));
        Assert.That(body["genome"]!["body"]![0]!["parentIndex"]!.Value<int>(), Is.EqualTo(-1));
        Assert.That(body["genome"]!["reproductionFraction"], Is.Not.Null);
        var genome = body["genome"]!.ToObject<EvolutionGenome>()!;
        Assert.DoesNotThrow(() => new EvolutionGenomeValidator(new EvolutionRules()).Validate(genome)); // what the UI sends back to PUT /api/evo/creatures is accepted
    }

    [Test]
    public async Task AnOrganismThatIsNotThereIs400WithAMessage()
    {
        var response = await client.GetAsync("/api/evo/organisms/987654/genome");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await response.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain("no living organism #987654"));
        Assert.That((await client.GetAsync("/api/evo/organisms/abc/genome")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
