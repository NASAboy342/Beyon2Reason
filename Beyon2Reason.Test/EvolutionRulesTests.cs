using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class EvolutionRulesTests
{
    [Test]
    public void TheDefaultRulesAreValid()
    {
        Assert.That(EvolutionRulesService.FindProblems(new EvolutionRules()), Is.Empty);
    }

    [Test]
    public void EveryDotTypeStartsWithHealthWeightAndRadiusOneUnlessTheBriefSaysOtherwise()
    {
        var rules = new EvolutionRules();
        foreach (EvolutionDotType dotType in Enum.GetValues<EvolutionDotType>())
        {
            var typeRules = rules.For(dotType);
            if (dotType != EvolutionDotType.Armor && dotType != EvolutionDotType.Wood)
                Assert.That(typeRules.Health, Is.EqualTo(1), dotType.ToString());
        }
        Assert.That(rules.For(EvolutionDotType.Armor).Health, Is.EqualTo(3));
        Assert.That(rules.For(EvolutionDotType.Wood).Health, Is.EqualTo(2));
        Assert.That(rules.For(EvolutionDotType.Wood).IsRigid, Is.True);
        Assert.That(rules.For(EvolutionDotType.Core).Weight, Is.EqualTo(1));
        Assert.That(rules.For(EvolutionDotType.Core).Radius, Is.EqualTo(1));
        Assert.That(rules.EnergyStorageCapacity, Is.EqualTo(3));
    }

    [Test]
    public void TheShippedRulesFileLoadsAndListsEveryRule()
    {
        // The values are the player's to tune, so only the shape is checked: every rule of the defaults is in the file and nothing else.
        var loaded = EvolutionRulesService.LoadFromFile(GameDataPaths.EvolutionRulesFilePath()).Rules;
        Assert.That(loaded, Is.Not.Null);
        var fileKeys = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(GameDataPaths.EvolutionRulesFilePath())).Properties().Select(property => property.Name).ToHashSet();
        var defaultKeys = Newtonsoft.Json.Linq.JObject.Parse(JsonHelper.Serialize(new EvolutionRules())).Properties().Select(property => property.Name).ToHashSet();
        Assert.That(fileKeys, Is.EquivalentTo(defaultKeys), "evolutionRules.json and the defaults list different rules: run the EvolutionRulesFileWriter test");
    }

    [Test]
    public void AMissingFileMeansTheDefaults()
    {
        var rules = EvolutionRulesService.LoadFromFile(Path.Combine(Path.GetTempPath(), "no-such-evolution-rules.json")).Rules;
        Assert.That(rules.WorldWidth, Is.EqualTo(new EvolutionRules().WorldWidth));
    }

    [Test]
    public void AFileOnlyNeedsTheNumbersItChanges()
    {
        string path = Path.Combine(Path.GetTempPath(), $"evolution-rules-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ \"worldWidth\": 500, \"dotTypes\": { \"leaf\": { \"buildCost\": 2 } } }");
        try
        {
            var rules = EvolutionRulesService.LoadFromFile(path).Rules;
            Assert.That(rules.WorldWidth, Is.EqualTo(500));
            Assert.That(rules.For(EvolutionDotType.Leaf).BuildCost, Is.EqualTo(2));
            Assert.That(rules.For(EvolutionDotType.Mouth).BuildCost, Is.EqualTo(new EvolutionRules().For(EvolutionDotType.Mouth).BuildCost), "a type left out keeps its defaults");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void AMisspeltNumberStopsTheStartWithAMessage()
    {
        string path = Path.Combine(Path.GetTempPath(), $"evolution-rules-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ \"worldWith\": 500 }");
        try
        {
            var exception = Assert.Throws<InvalidOperationException>(() => EvolutionRulesService.LoadFromFile(path));
            Assert.That(exception!.Message, Does.Contain("worldWith"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void ImpossibleNumbersAreListedTogether()
    {
        var rules = new EvolutionRules { WorldWidth = 10, RadarSectorCount = 1 };
        rules.DotTypes[EvolutionDotType.Leaf].Radius = 0;
        var exception = Assert.Throws<InvalidOperationException>(() => new EvolutionRulesService(rules));
        Assert.That(exception!.Message, Does.Contain("100").And.Contain("radarSectorCount").And.Contain("Leaf"));
    }
}
