using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Services;

/// <summary>Loads and checks GameData/evolutionRules.json. A missing file means the built-in defaults; a broken one stops the start with every problem listed.</summary>
public class EvolutionRulesService : IEvolutionRulesService
{
    public EvolutionRules Rules { get; }

    public EvolutionRulesService(EvolutionRules rules)
    {
        List<string> problems = FindProblems(rules);
        if (problems.Count > 0)
            throw new InvalidOperationException("The evolution rules are not valid:\n - " + string.Join("\n - ", problems));
        Rules = rules;
    }

    public static EvolutionRulesService LoadFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            return new EvolutionRulesService(new EvolutionRules());

        var settings = new JsonSerializerSettings
        {
            ContractResolver = JsonHelper.Settings.ContractResolver,
            ObjectCreationHandling = ObjectCreationHandling.Replace, // a dictionary in the file replaces the default one instead of being merged into it
            MissingMemberHandling = MissingMemberHandling.Error, // a misspelt number must not be silently ignored
        };
        try
        {
            EvolutionRules rules = JsonConvert.DeserializeObject<EvolutionRules>(File.ReadAllText(filePath), settings) ?? new EvolutionRules();
            foreach (var (dotType, defaultRules) in EvolutionRules.CreateDefaultDotTypes())
                rules.DotTypes.TryAdd(dotType, defaultRules); // a type left out of the file keeps its defaults
            return new EvolutionRulesService(rules);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The evolution rules file '{filePath}' cannot be read: {exception.Message}");
        }
    }

    public static List<string> FindProblems(EvolutionRules rules)
    {
        var problems = new List<string>();
        void Require(bool condition, string message)
        {
            if (!condition) problems.Add(message);
        }

        Require(rules.WorldWidth >= 100 && rules.WorldHeight >= 100, "The world must be at least 100 × 100.");
        Require(rules.PhysicsStepsPerTick is >= 1 and <= 8, "physicsStepsPerTick must be 1 to 8.");
        Require(rules.RadarSectorCount is >= 3 and <= 16, "radarSectorCount must be 3 to 16 (a radar has that many × 4 inputs).");
        Require(rules.ThinkIntervalTicks >= 1, "thinkIntervalTicks must be at least 1.");
        Require(rules.MaximumPhotonCount >= 0 && rules.PhotonSpeed > 0, "Photons need a speed above 0 and a count of 0 or more.");
        Require(rules.DecayPhotonsMinimum >= 0 && rules.DecayPhotonsMaximum >= rules.DecayPhotonsMinimum, "decayPhotonsMinimum must be 0 or more and decayPhotonsMaximum at least as big.");
        Require(rules.CoreEnergyCapacity > 0 && rules.EnergyStorageCapacity > 0, "Energy capacities must be above 0.");
        Require(rules.MaximumDotsPerGenome >= 1, "maximumDotsPerGenome must be at least 1.");
        Require(rules.SameKindDistance > 0, "sameKindDistance must be above 0.");
        Require(rules.MouthBiteCooldownSeconds > 0, "mouthBiteCooldownSeconds must be above 0.");
        Require(rules.MaximumOrganismCount >= 1 && rules.MaximumDotCount >= 1, "Organism and dot limits must be at least 1.");

        foreach (EvolutionDotType dotType in Enum.GetValues<EvolutionDotType>())
        {
            if (!rules.DotTypes.TryGetValue(dotType, out EvolutionDotTypeRules? typeRules))
            {
                problems.Add($"Dot type '{dotType}' has no rules.");
                continue;
            }
            Require(typeRules.Health > 0 && typeRules.Weight > 0 && typeRules.Radius > 0, $"Dot type '{dotType}': health, weight and radius must be above 0.");
            Require(typeRules.BuildCost >= 0 && typeRules.Nutrition >= 0 && typeRules.HealCooldownSeconds > 0, $"Dot type '{dotType}': costs cannot be negative and the heal cool-down must be above 0.");
        }
        return problems;
    }
}
