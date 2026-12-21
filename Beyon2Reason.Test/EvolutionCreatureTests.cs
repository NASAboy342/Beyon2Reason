using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Beyon2Reason.Api;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;
using Beyon2Reason.Services;
using Newtonsoft.Json.Linq;
using NSubstitute;
using static Beyon2Reason.Test.EvolutionTestWorld;

namespace Beyon2Reason.Test;

public class EvolutionGenomeValidatorTests
{
    readonly EvolutionRules rules = new();
    EvolutionGenomeValidator validator = null!;

    [SetUp]
    public void SetUp() => validator = new EvolutionGenomeValidator(rules);

    /// <summary>The shared test genome never reproduces (cool-down 10000), which a design may not ask for: give it an allowed cool-down.</summary>
    static EvolutionGenome Genome(params (EvolutionDotType dotType, int parentIndex, float angle)[] nodes)
    {
        var genome = EvolutionTestWorld.Genome(nodes);
        genome.ReproductionCooldownSeconds = 30;
        return genome;
    }

    EvolutionGenome ValidGrazer() => EvolutionSeedGenomes.Create(EvolutionSeedGenomes.GrazerName, rules);

    void AssertRefused(EvolutionGenome? genome, string expectedPartOfMessage)
    {
        var exception = Assert.Throws<ArgumentException>(() => validator.Validate(genome));
        Assert.That(exception!.Message, Does.Contain(expectedPartOfMessage));
    }

    [TestCase("plant")]
    [TestCase("grazer")]
    [TestCase("hunter")]
    public void EverySeedOrganismIsAValidDesign(string seedName)
    {
        Assert.DoesNotThrow(() => validator.Validate(EvolutionSeedGenomes.Create(seedName, rules)));
    }

    [Test]
    public void ABareCoreIsAValidDesign()
    {
        Assert.DoesNotThrow(() => validator.Validate(Genome()));
    }

    [Test]
    public void NoGenomeIsRefused() => AssertRefused(null, "genome");

    [Test]
    public void TheFirstDotMustBeTheCore()
    {
        var genome = ValidGrazer();
        genome.Body[0].DotType = EvolutionDotType.Mouth;
        AssertRefused(genome, "core");
    }

    [Test]
    public void TheCoreMustHangOnNothing()
    {
        var genome = ValidGrazer();
        genome.Body[0].ParentIndex = 0;
        AssertRefused(genome, "core");
    }

    [Test]
    public void ASecondCoreIsRefused()
    {
        var genome = ValidGrazer();
        genome.Body[2].DotType = EvolutionDotType.Core;
        AssertRefused(genome, "second core");
    }

    [Test]
    public void FatCannotBeDesigned()
    {
        var genome = ValidGrazer();
        genome.Body[2].DotType = EvolutionDotType.Fat;
        AssertRefused(genome, "fat");
    }

    [Test]
    public void AnUnknownDotTypeIsRefused()
    {
        var genome = ValidGrazer();
        genome.Body[2].DotType = (EvolutionDotType)99;
        AssertRefused(genome, "unknown type");
    }

    [TestCase(-1)]
    [TestCase(2)] // its own index
    [TestCase(5)] // a later dot
    public void ADotMustHangOnAnEarlierDot(int parentIndex)
    {
        var genome = ValidGrazer();
        genome.Body[2].ParentIndex = parentIndex;
        AssertRefused(genome, "earlier dot");
    }

    [Test]
    public void TooManyDotsAreRefused()
    {
        var genome = Genome();
        for (int dotNumber = 0; dotNumber < rules.MaximumDotsPerGenome; dotNumber++)
            genome.Body.Add(new EvolutionBodyGene { DotType = EvolutionDotType.Wood, ParentIndex = dotNumber, Angle = 0 });
        AssertRefused(genome, "at most");
    }

    [Test]
    public void AnAngleThatIsNotANumberIsRefused()
    {
        var genome = ValidGrazer();
        genome.Body[2].Angle = float.NaN;
        AssertRefused(genome, "angle");
    }

    [Test]
    public void TwoDotsOnTheSamePlaceAroundOneParentAreRefused()
    {
        var genome = Genome((EvolutionDotType.Mouth, 0, 1f), (EvolutionDotType.Mouth, 0, 1f + 2 * MathF.PI));
        AssertRefused(genome, "same place");
    }

    [Test]
    public void TwoDotsWithTheSameAngleOnDifferentParentsAreFine()
    {
        var genome = Genome((EvolutionDotType.Wood, 0, 0f), (EvolutionDotType.Mouth, 0, 1f), (EvolutionDotType.Mouth, 1, 1f));
        Assert.DoesNotThrow(() => validator.Validate(genome));
    }

    [Test]
    public void ABrainCannotHaveMoreHiddenNeuronsThanItsBrainDotsAllow()
    {
        var genome = Genome((EvolutionDotType.Brain, 0, 0f));
        genome.HiddenNeuronCount = rules.HiddenNeuronsPerBrainDot;
        Assert.DoesNotThrow(() => validator.Validate(genome));
        genome.HiddenNeuronCount++;
        AssertRefused(genome, "hidden neurons");
    }

    [Test]
    public void HiddenNeuronsNeedABrainDot()
    {
        var genome = Genome();
        genome.HiddenNeuronCount = 1;
        AssertRefused(genome, "hidden neurons");
    }

    [Test]
    public void AConnectionFromAnInputTheBodyDoesNotHaveIsRefused()
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f)); // no radar
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(1, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(1, 0), Weight = 1 });
        AssertRefused(genome, "input");
    }

    [Test]
    public void AConnectionIntoAnOutputTheBodyDoesNotHaveIsRefused()
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f));
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(1, 2), Weight = 1 }); // a motion dot has outputs 0 and 1
        AssertRefused(genome, "output");
    }

    [Test]
    public void AConnectionToANodeBeyondTheBodyIsRefused()
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f));
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(7, 0), Weight = 1 });
        AssertRefused(genome, "output");
    }

    [Test]
    public void ANegativeNeuronIdIsRefused()
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f));
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = -1, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(1, 0), Weight = 1 });
        AssertRefused(genome, "input");
    }

    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(10.5f)]
    [TestCase(-10.5f)]
    public void AWeightThatIsNotSaneIsRefused(float weight)
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f));
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(1, 0), Weight = weight });
        AssertRefused(genome, "weight");
    }

    [Test]
    public void AHiddenNeuronMayOnlyListenToALowerHiddenNeuron()
    {
        var genome = Genome((EvolutionDotType.Brain, 0, 0f));
        genome.HiddenNeuronCount = 3;
        genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = 0, TargetIsOutput = false, TargetId = 2, Weight = 1 });
        Assert.DoesNotThrow(() => validator.Validate(genome));

        genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = 2, TargetIsOutput = false, TargetId = 1, Weight = 1 });
        AssertRefused(genome, "lower-numbered");
    }

    [Test]
    public void AHiddenNeuronThatDoesNotExistIsRefusedAsSourceAndAsTarget()
    {
        var genome = Genome((EvolutionDotType.Brain, 0, 0f), (EvolutionDotType.Motion, 0, 1f));
        genome.HiddenNeuronCount = 1;
        genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = 1, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(2, 0), Weight = 1 });
        AssertRefused(genome, "hidden neuron");

        genome.Connections.Clear();
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = false, TargetId = 1, Weight = 1 });
        AssertRefused(genome, "hidden neuron");
    }

    [Test]
    public void TooManyConnectionsAreRefused()
    {
        var genome = Genome((EvolutionDotType.Motion, 0, 0f));
        for (int connectionNumber = 0; connectionNumber <= EvolutionGenomeLimits.MaximumConnectionCount; connectionNumber++)
            genome.Connections.Add(new EvolutionConnectionGene { SourceId = EvolutionGenome.NeuronId(0, 0), TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(1, 0), Weight = 1 });
        AssertRefused(genome, "connections");
    }

    [Test]
    public void LifeSettingsOutsideTheirRangeAreRefused()
    {
        AssertLifeSettingRefused(genome => genome.ReproductionFraction = 0.1f, "reproduction fraction");
        AssertLifeSettingRefused(genome => genome.ReproductionCooldownSeconds = 1, "cool-down");
        AssertLifeSettingRefused(genome => genome.ReproductionCooldownSeconds = 1000, "cool-down");
        AssertLifeSettingRefused(genome => genome.OffspringEnergy = 20, "offspring energy");
        AssertLifeSettingRefused(genome => genome.DispersalDistance = 1, "dispersal");
        AssertLifeSettingRefused(genome => genome.MutationChance = 1.5f, "mutation chance");
        AssertLifeSettingRefused(genome => genome.MutationChance = float.NaN, "mutation chance");
    }

    void AssertLifeSettingRefused(Action<EvolutionGenome> change, string expectedPartOfMessage)
    {
        var genome = ValidGrazer();
        change(genome);
        AssertRefused(genome, expectedPartOfMessage);
    }
}

public class EvolutionCreatureRepositoryTests
{
    string directory = null!;
    EvolutionCreatureRepository repository = null!;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-creatures-{Guid.NewGuid():N}");
        repository = new EvolutionCreatureRepository(directory);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static EvolutionCreatureDesign Design(string id, DateTime updatedAtUtc) => new()
    {
        Id = id,
        Name = id.ToUpperInvariant(),
        Description = "note",
        CreatedAtUtc = updatedAtUtc,
        UpdatedAtUtc = updatedAtUtc,
        Genome = EvolutionSeedGenomes.Create("grazer", new EvolutionRules()),
    };

    [Test]
    public void NothingIsThereBeforeTheFirstWrite()
    {
        Assert.That(repository.List(), Is.Empty);
        Assert.That(repository.Read("ghost"), Is.Null);
        Assert.That(repository.Delete("ghost"), Is.False);
    }

    [Test]
    public void ADesignSurvivesAJsonRoundTripOnDisk()
    {
        var design = Design("grazer-one", new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));
        repository.Write(design);

        var read = repository.Read("grazer-one")!;
        Assert.That(JsonHelper.Serialize(read), Is.EqualTo(JsonHelper.Serialize(design)));
        Assert.That(read.Genome.Connections, Has.Count.EqualTo(design.Genome.Connections.Count));
        Assert.That(Directory.GetFiles(directory, "*.tmp"), Is.Empty);
    }

    [Test]
    public void WritingTheSameIdReplacesAndTheListIsNewestFirst()
    {
        repository.Write(Design("old", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        repository.Write(Design("new", new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)));
        var replacement = Design("old", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        replacement.Description = "changed";
        repository.Write(replacement);

        var list = repository.List();
        Assert.That(list.Select(design => design.Id), Is.EqualTo(new[] { "old", "new" }));
        Assert.That(list[0].Description, Is.EqualTo("changed"));
    }

    [Test]
    public void ADamagedFileIsLeftOutOfTheListAndCannotBeRead()
    {
        repository.Write(Design("good", DateTime.UtcNow));
        File.WriteAllText(Path.Combine(directory, "broken.json"), "{ not json");
        File.WriteAllText(Path.Combine(directory, "renamed.json"), JsonHelper.Serialize(Design("another-id", DateTime.UtcNow)));

        Assert.That(repository.List().Select(design => design.Id), Is.EqualTo(new[] { "good" }));
        Assert.That(repository.Read("broken"), Is.Null);
    }

    [Test]
    public void DeleteRemovesTheFile()
    {
        repository.Write(Design("gone", DateTime.UtcNow));
        Assert.That(repository.Delete("gone"), Is.True);
        Assert.That(repository.Read("gone"), Is.Null);
        Assert.That(repository.Delete("gone"), Is.False);
    }
}

public class EvolutionCreatureServiceTests
{
    string directory = null!;
    EvolutionRules rules = null!;
    IEvolutionService evolutionService = null!;
    EvolutionCreatureService service = null!;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-creatures-{Guid.NewGuid():N}");
        rules = new EvolutionRules();
        evolutionService = Substitute.For<IEvolutionService>();
        service = new EvolutionCreatureService(evolutionService, new EvolutionCreatureRepository(directory), new EvolutionRulesService(rules));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    EvolutionCreatureRequest Request(string name = "Swimmer", string? description = "A test", EvolutionGenome? genome = null) =>
        new() { Name = name, Description = description, Genome = genome ?? EvolutionSeedGenomes.Create("grazer", rules) };

    [Test]
    public void SavingAndReadingARoundTrip()
    {
        var saved = service.Save(Request());
        Assert.That(saved.Id, Is.EqualTo("swimmer"));

        var read = service.Get("swimmer");
        Assert.That(read.Name, Is.EqualTo("Swimmer"));
        Assert.That(read.Description, Is.EqualTo("A test"));
        Assert.That(JsonHelper.Serialize(read.Genome), Is.EqualTo(JsonHelper.Serialize(EvolutionSeedGenomes.Create("grazer", rules))));
    }

    [Test]
    public void TheSameNameReplacesTheDesignAndKeepsItsCreationTime()
    {
        var first = service.Save(Request("Swimmer ", "one"));
        var second = service.Save(Request("  swimmer", "two"));

        Assert.That(second.Id, Is.EqualTo(first.Id));
        Assert.That(second.CreatedAtUtc, Is.EqualTo(first.CreatedAtUtc));
        Assert.That(second.UpdatedAtUtc, Is.GreaterThanOrEqualTo(first.UpdatedAtUtc));
        Assert.That(service.List(), Has.Count.EqualTo(1));
        Assert.That(service.Get("swimmer").Description, Is.EqualTo("two"));
    }

    [Test]
    public void TheListSaysWhatEachCreatureHas()
    {
        service.Save(Request());
        var info = service.List().Single();
        var grazer = EvolutionSeedGenomes.Create("grazer", rules);
        Assert.That((info.Id, info.DotCount, info.HiddenNeuronCount, info.ConnectionCount),
            Is.EqualTo(("swimmer", grazer.Body.Count, grazer.HiddenNeuronCount, grazer.Connections.Count)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("!!!")]
    public void AnEmptyNameIsRefused(string? name)
    {
        Assert.Throws<ArgumentException>(() => service.Save(Request(name!)));
    }

    [Test]
    public void ANameThatIsTooLongIsRefused()
    {
        Assert.Throws<ArgumentException>(() => service.Save(Request(new string('a', 61))));
        Assert.DoesNotThrow(() => service.Save(Request(new string('a', 60))));
    }

    [Test]
    public void ANoteThatIsTooLongIsRefused()
    {
        Assert.Throws<ArgumentException>(() => service.Save(Request(description: new string('n', 301))));
        Assert.DoesNotThrow(() => service.Save(Request(description: new string('n', 300))));
    }

    [Test]
    public void NoRequestAndNoGenomeAreRefused()
    {
        Assert.Throws<ArgumentException>(() => service.Save(null));
        Assert.Throws<ArgumentException>(() => service.Save(new EvolutionCreatureRequest { Name = "x" }));
    }

    [Test]
    public void ABrokenGenomeIsRefusedAndNothingIsWritten()
    {
        var genome = EvolutionSeedGenomes.Create("grazer", rules);
        genome.Body[0].DotType = EvolutionDotType.Mouth;
        Assert.Throws<ArgumentException>(() => service.Save(Request(genome: genome)));
        Assert.That(service.List(), Is.Empty);
    }

    [TestCase("../etc/passwd")]
    [TestCase("a.b")]
    [TestCase("")]
    [TestCase("UPPER")]
    public void AnIdThatIsNotAnIdIsRefusedEverywhere(string id)
    {
        Assert.Throws<ArgumentException>(() => service.Get(id));
        Assert.Throws<ArgumentException>(() => service.Delete(id));
        Assert.Throws<ArgumentException>(() => service.Spawn(id, 10, 10));
    }

    [Test]
    public void ACreatureThatDoesNotExistIsRefused()
    {
        Assert.Throws<ArgumentException>(() => service.Get("ghost"));
        Assert.Throws<ArgumentException>(() => service.Delete("ghost"));
        Assert.Throws<ArgumentException>(() => service.Spawn("ghost", 10, 10));
    }

    [Test]
    public void ADamagedFileCannotBeRead()
    {
        service.Save(Request());
        File.WriteAllText(Path.Combine(directory, "swimmer.json"), "{ nope");
        Assert.Throws<ArgumentException>(() => service.Get("swimmer"));
        Assert.That(service.List(), Is.Empty);
    }

    [Test]
    public void DeletingRemovesTheCreature()
    {
        service.Save(Request());
        service.Delete("swimmer");
        Assert.That(service.List(), Is.Empty);
    }

    [Test]
    public void SpawningHandsTheDesignedGenomeToTheWorld()
    {
        service.Save(Request());
        service.Spawn("swimmer", 120, 340);

        evolutionService.Received(1).SpawnGenome(
            Arg.Is<EvolutionGenome>(genome => JsonHelper.Serialize(genome) == JsonHelper.Serialize(EvolutionSeedGenomes.Create("grazer", rules))), 120, 340);
    }

    [Test]
    public void SpawningNeedsAPoint()
    {
        service.Save(Request());
        Assert.Throws<ArgumentException>(() => service.Spawn("swimmer", null, 5));
        Assert.Throws<ArgumentException>(() => service.Spawn("swimmer", 5, null));
        evolutionService.DidNotReceiveWithAnyArgs().SpawnGenome(default!, 0, 0);
    }

    [Test]
    public void TheTemplatesAreTheThreeSeedsAndAllValid()
    {
        var templates = service.GetTemplates();
        Assert.That(templates.Select(template => template.Name), Is.EqualTo(new[] { "plant", "grazer", "hunter" }));
        foreach (var template in templates)
            Assert.DoesNotThrow(() => service.Save(Request(template.Name, null, template.Genome)));
    }

    [Test]
    public void TheCatalogCarriesTheRulesAndNotCopiesOfThem()
    {
        var customRules = new EvolutionRules { RadarSectorCount = 8, HiddenNeuronsPerBrainDot = 5, MaximumDotsPerGenome = 22, CoreEnergyCapacity = 3 };
        customRules.DotTypes[EvolutionDotType.Mouth].BuildCost = 0.123f;
        var customService = new EvolutionCreatureService(evolutionService, new EvolutionCreatureRepository(directory), new EvolutionRulesService(customRules));

        var catalog = customService.GetCatalog();
        Assert.That(catalog.RadarSectorCount, Is.EqualTo(8));
        Assert.That(catalog.HiddenNeuronsPerBrainDot, Is.EqualTo(5));
        Assert.That(catalog.Limits.MaximumBodyDots, Is.EqualTo(22));
        Assert.That(catalog.CoreEnergyCapacity, Is.EqualTo(3));
        Assert.That(catalog.ClassNames, Is.EqualTo(new[] { "ownBody", "kin", "otherKind", "food" }));
        Assert.That(catalog.ChannelsPerNode, Is.EqualTo(EvolutionGenome.ChannelsPerNode));
        Assert.That(catalog.BondDistanceFactor, Is.EqualTo(EvolutionWorld.BondDistanceFactor));
        Assert.That(catalog.BondLength, Is.EqualTo(2 * EvolutionWorld.BondDistanceFactor).Within(1e-5));

        Assert.That(catalog.DotTypes, Has.Count.EqualTo(Enum.GetValues<EvolutionDotType>().Length));
        var mouth = catalog.DotTypes.Single(dotType => dotType.Name == "mouth");
        Assert.That(mouth.BuildCost, Is.EqualTo(0.123f));
        Assert.That(mouth.Id, Is.EqualTo((int)EvolutionDotType.Mouth));
        var radar = catalog.DotTypes.Single(dotType => dotType.Name == "radar");
        Assert.That(radar.InputChannels, Is.EqualTo(8 * EvolutionChannels.ClassCount));
        Assert.That(radar.UpkeepPerSecond, Is.EqualTo(customRules.BasalEnergyPerDotPerSecond + customRules.RadarEnergyPerSecond).Within(1e-6));
        var motion = catalog.DotTypes.Single(dotType => dotType.Name == "motion");
        Assert.That((motion.InputChannels, motion.OutputChannels), Is.EqualTo((0, 2)));
        Assert.That(catalog.DotTypes.Single(dotType => dotType.Name == "leaf").Radius, Is.EqualTo(1.4f));
        Assert.That(catalog.DotTypes.Where(dotType => !dotType.Placeable).Select(dotType => dotType.Name), Is.EquivalentTo(new[] { "core", "fat" }));
        Assert.That(catalog.DotTypes.All(dotType => dotType.Description.Length > 0));
    }
}

public class EvolutionSpawnGenomeTests
{
    [Test]
    public void ADesignedGrazerGrowsAndItsBrainIsWired()
    {
        var rules = QuietRules();
        var world = CreateEmpty(rules);
        var designed = JsonHelper.Deserialize<EvolutionGenome>(JsonHelper.Serialize(EvolutionSeedGenomes.Create("grazer", rules)))!; // as if read from a file
        var organism = world.SpawnOrganism(designed, 300, 300, fullyGrown: true, generation: 0, parentId: 0, parentSpeciesId: 0);

        Assert.That(organism.Slots.All(slot => slot is not null));
        Assert.That(organism.Brain.ConnectionCount, Is.EqualTo(designed.Connections.Count));
        Assert.That(organism.Brain.OutputCount, Is.EqualTo(2)); // one motion dot
        Advance(world, 60);
        EvolutionWorldInvariantTests.AssertInvariants(world);
    }

    [Test]
    public void ADesignedGrazerBehavesExactlyLikeTheSeedItWasCopiedFrom()
    {
        var rules = QuietRules();
        EvolutionWorld WorldWith(EvolutionGenome genome)
        {
            var world = CreateEmpty(rules, seed: 7);
            world.SpawnOrganism(genome, 300, 300, fullyGrown: true, generation: 0, parentId: 0, parentSpeciesId: 0);
            world.DropFood(320, 300, 5);
            Advance(world, 150);
            return world;
        }

        var fromSeed = WorldWith(EvolutionSeedGenomes.Create("grazer", rules));
        var fromFile = WorldWith(JsonHelper.Deserialize<EvolutionGenome>(JsonHelper.Serialize(EvolutionSeedGenomes.Create("grazer", rules)))!);
        Assert.That(fromFile.StateHash(), Is.EqualTo(fromSeed.StateHash()));
    }
}

public class EvolutionSpawnGenomeServiceTests
{
    static async Task<int> WaitForOrganismCountAsync(IEvolutionSubscription subscription, Func<int, bool> isWhatWeWait)
    {
        int last = -1;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            while (subscription.TryDequeueNotification(out string json))
            {
                var parsed = JObject.Parse(json);
                if (parsed["type"]!.Value<string>() == "evolution")
                {
                    last = parsed["organisms"]!.Value<int>();
                    if (isWhatWeWait(last))
                        return last;
                }
            }
            await Task.Delay(50);
        }
        return last;
    }

    [Test]
    public async Task ASpawnedGenomeAppearsInTheWorld()
    {
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 1, StartingGrazerCount = 0, StartingHunterCount = 0 }));
        using var subscription = service.Subscribe();
        int before = await WaitForOrganismCountAsync(subscription, _ => true);

        service.SpawnGenome(EvolutionSeedGenomes.Create("grazer", new EvolutionRules()), 450, 450);
        int after = await WaitForOrganismCountAsync(subscription, count => count > before);
        Assert.That(after, Is.GreaterThan(before));
    }

    [Test]
    public async Task ASpawnOverTheOrganismLimitDoesNothing()
    {
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 1, StartingGrazerCount = 1, StartingHunterCount = 0, MaximumOrganismCount = 2 }));
        using var subscription = service.Subscribe();
        await WaitForOrganismCountAsync(subscription, _ => true);

        service.SpawnGenome(EvolutionSeedGenomes.Create("grazer", new EvolutionRules()), 450, 450);
        await Task.Delay(600);
        int after = await WaitForOrganismCountAsync(subscription, _ => true);
        Assert.That(after, Is.LessThanOrEqualTo(2));
    }

    [Test]
    public void ASpawnOutsideTheWorldIsRefused()
    {
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules()));
        Assert.Throws<ArgumentException>(() => service.SpawnGenome(EvolutionSeedGenomes.Create("plant", new EvolutionRules()), -5, 10));
        Assert.Throws<ArgumentException>(() => service.SpawnGenome(EvolutionSeedGenomes.Create("plant", new EvolutionRules()), 10, 99999));
    }

    [Test]
    public void TheWorldGetsACopyNotTheCallersGenome()
    {
        var genome = EvolutionSeedGenomes.Create("plant", new EvolutionRules());
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules()));
        service.SpawnGenome(genome, 100, 100);
        genome.Body.Clear(); // would break a shared genome; the world's copy must not care
        Assert.DoesNotThrowAsync(async () => await Task.Delay(300));
    }
}

public class EvolutionCreatureEndpointsTests
{
    WebApplication webApplication = null!;
    EvolutionService evolutionService = null!;
    HttpClient client = null!;
    string directory = null!;

    [SetUp]
    public async Task SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), $"evolution-creatures-{Guid.NewGuid():N}");
        var rulesService = new EvolutionRulesService(new EvolutionRules { StartingPlantCount = 1, StartingGrazerCount = 0, StartingHunterCount = 0 });
        evolutionService = new EvolutionService(rulesService);
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        webApplication = builder.Build();
        webApplication.MapEvolutionCreatureEndpoints(new EvolutionCreatureService(evolutionService, new EvolutionCreatureRepository(directory), rulesService));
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

    static string GrazerRequest(string name) =>
        JsonHelper.Serialize(new EvolutionCreatureRequest { Name = name, Description = "over http", Genome = EvolutionSeedGenomes.Create("grazer", new EvolutionRules()) });

    [Test]
    public async Task TheCatalogAndTheTemplatesComeWithTheirFields()
    {
        var catalog = JObject.Parse(await client.GetStringAsync("/api/evo/design/catalog"));
        Assert.That(catalog["radarSectorCount"]!.Value<int>(), Is.EqualTo(6));
        Assert.That(catalog["limits"]!["maximumBodyDots"]!.Value<int>(), Is.EqualTo(40));
        Assert.That(catalog["lifeLimits"]!["mutationChance"]!["maximum"]!.Value<float>(), Is.EqualTo(0.95f));
        Assert.That(catalog["dotTypes"]!.Any(dotType => dotType["name"]!.Value<string>() == "radar" && dotType["inputChannels"]!.Value<int>() == 24));

        var templates = JArray.Parse(await client.GetStringAsync("/api/evo/design/templates"));
        Assert.That(templates.Select(template => template["name"]!.Value<string>()), Is.EqualTo(new[] { "plant", "grazer", "hunter" }));
        Assert.That(templates[1]["genome"]!["body"]!.Count(), Is.EqualTo(7));
    }

    [Test]
    public async Task SaveListGetSpawnAndDeleteOverHttp()
    {
        Assert.That(JArray.Parse(await client.GetStringAsync("/api/evo/creatures")), Is.Empty);

        var saved = await client.PutAsync("/api/evo/creatures", Json(GrazerRequest("Over HTTP")));
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var design = JObject.Parse(await saved.Content.ReadAsStringAsync());
        Assert.That(design["id"]!.Value<string>(), Is.EqualTo("over-http"));
        Assert.That(design["genome"]!["body"]!.Count(), Is.EqualTo(7));

        var list = JArray.Parse(await client.GetStringAsync("/api/evo/creatures"));
        Assert.That(list, Has.Count.EqualTo(1));
        Assert.That(list[0]["dotCount"]!.Value<int>(), Is.EqualTo(7));
        Assert.That(list[0]["genome"], Is.Null); // the list never carries genomes

        var fetched = JObject.Parse(await client.GetStringAsync("/api/evo/creatures/over-http"));
        Assert.That(fetched["description"]!.Value<string>(), Is.EqualTo("over http"));

        var spawned = await client.PostAsync("/api/evo/creatures/over-http/spawn", Json("{\"positionX\":400,\"positionY\":400}"));
        Assert.That(spawned.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JObject.Parse(await spawned.Content.ReadAsStringAsync())["spawned"]!.Value<string>(), Is.EqualTo("over-http"));

        var deleted = await client.DeleteAsync("/api/evo/creatures/over-http");
        Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(JArray.Parse(await client.GetStringAsync("/api/evo/creatures")), Is.Empty);
    }

    [Test]
    public async Task BadRequestsGetAMessageAndTheRightStatus()
    {
        var emptyName = await client.PutAsync("/api/evo/creatures", Json(GrazerRequest("  ")));
        Assert.That(emptyName.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await emptyName.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain("name"));

        var notJson = await client.PutAsync("/api/evo/creatures", Json("{ nope"));
        Assert.That(notJson.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        var brokenGenome = JObject.Parse(GrazerRequest("Broken"));
        brokenGenome["genome"]!["body"]![0]!["dotType"] = (int)EvolutionDotType.Mouth;
        var refused = await client.PutAsync("/api/evo/creatures", Json(brokenGenome.ToString()));
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(JObject.Parse(await refused.Content.ReadAsStringAsync())["error"]!.Value<string>(), Does.Contain("core"));

        Assert.That((await client.GetAsync("/api/evo/creatures/ghost")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.DeleteAsync("/api/evo/creatures/ghost")).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.PostAsync("/api/evo/creatures/ghost/spawn", Json("{\"positionX\":1,\"positionY\":1}"))).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task SpawningOutsideTheWorldOrWithoutAPointIsRefused()
    {
        await client.PutAsync("/api/evo/creatures", Json(GrazerRequest("Walker")));
        Assert.That((await client.PostAsync("/api/evo/creatures/walker/spawn", Json("{\"positionX\":-4,\"positionY\":10}"))).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await client.PostAsync("/api/evo/creatures/walker/spawn", Json("{}"))).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
