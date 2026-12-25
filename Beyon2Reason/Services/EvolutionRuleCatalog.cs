using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>A rule of <see cref="EvolutionRules"/> the user may change at run time. Only rules the world reads live: nothing that sizes an array or the physics grid (world size, photon limit, radar range).</summary>
public record EvolutionRuleDefinition(string Key, string PropertyName, string Label, string GroupId, string Help, string Unit, double Minimum, double Maximum, double Step, bool IsInteger = false);

/// <summary>The rules that can be changed, their groups and the presets. Numbers of the presets are tuning starting points, not game design: change them when playing says so.</summary>
public static class EvolutionRuleCatalog
{
    public const string Light = "light";
    public const string Life = "life";
    public const string Hunting = "hunting";
    public const string Movement = "movement";

    public static IReadOnlyList<EvolutionRuleGroup> Groups { get; } = new[]
    {
        new EvolutionRuleGroup { Id = Light, Label = "Light" },
        new EvolutionRuleGroup { Id = Life, Label = "Life and death" },
        new EvolutionRuleGroup { Id = Hunting, Label = "Hunting" },
        new EvolutionRuleGroup { Id = Movement, Label = "Movement" },
    };

    public static IReadOnlyList<EvolutionRuleDefinition> Definitions { get; } = new EvolutionRuleDefinition[]
    {
        new("photonsPerSourcePerSecond", nameof(EvolutionRules.PhotonsPerSourcePerSecond), "Light given off", Light, "Photons each entropy source gives off every second. More light, more plants.", "per second", 10, 200, 5),
        new("photonEnergy", nameof(EvolutionRules.PhotonEnergy), "Energy of a photon", Light, "Energy a leaf gets from one photon.", "energy", 0.05, 1, 0.01),
        new("photonSpeed", nameof(EvolutionRules.PhotonSpeed), "Speed of light", Light, "How fast photons fly. Faster light reaches farther before it leaves the world.", "units/s", 10, 80, 1),
        new("photonPush", nameof(EvolutionRules.PhotonPush), "Light pressure", Light, "How hard light pushes leaves away from a source (0 = it does not).", "", 0, 30, 0.5),
        new("decayPhotonsMinimum", nameof(EvolutionRules.DecayPhotonsMinimum), "Light from a fading dot, at least", Light, "A loose dot that fades away gives off at least this many photons.", "photons", 0, 6, 1, true),
        new("decayPhotonsMaximum", nameof(EvolutionRules.DecayPhotonsMaximum), "Light from a fading dot, at most", Light, "...and at most this many.", "photons", 0, 6, 1, true),

        new("corpseDecaySeconds", nameof(EvolutionRules.CorpseDecaySeconds), "How long the dead last", Life, "Seconds a loose dot (what the dead leave, dropped food) lasts before it fades.", "seconds", 5, 3600, 5),
        new("corpseNutritionFraction", nameof(EvolutionRules.CorpseNutritionFraction), "Nutrition of the dead", Life, "Share of its nutrition a dot keeps when it becomes loose food.", "", 0, 1, 0.05),
        new("starvationSecondsBeforeDeath", nameof(EvolutionRules.StarvationSecondsBeforeDeath), "Time to starve", Life, "Seconds an organism survives with no energy.", "seconds", 5, 200, 5),
        new("maximumAgeSeconds", nameof(EvolutionRules.MaximumAgeSeconds), "Lifespan", Life, "Age at which an organism dies of old age (0 = never).", "seconds", 0, 3600, 30),
        new("basalEnergyPerDotPerSecond", nameof(EvolutionRules.BasalEnergyPerDotPerSecond), "Upkeep per dot", Life, "Energy every dot costs each second just by existing.", "energy/s", 0, 0.02, 0.0005),
        new("maximumOrganismCount", nameof(EvolutionRules.MaximumOrganismCount), "Most organisms", Life, "No new organism is born (or dropped) above this many.", "organisms", 50, 100000, 50, true),
        new("unlitSecondsBeforeWood", nameof(EvolutionRules.UnlitSecondsBeforeWood), "Time in the dark before a leaf is wood", Life, "Seconds without light before a leaf turns to wood.", "seconds", 5, 300, 5),

        new("mouthBiteDamage", nameof(EvolutionRules.MouthBiteDamage), "Bite strength", Hunting, "Health a mouth takes off a dot with one bite.", "health", 0.25, 3, 0.05),
        new("mouthBiteCooldownSeconds", nameof(EvolutionRules.MouthBiteCooldownSeconds), "Time between bites", Hunting, "Seconds a mouth waits between two bites.", "seconds", 0.1, 2, 0.05),

        new("thrustEnergyPerSecond", nameof(EvolutionRules.ThrustEnergyPerSecond), "Cost of thrust", Movement, "Energy a motion dot costs each second at full thrust.", "energy/s", 0, 0.3, 0.005),
        new("airDragPerSecond", nameof(EvolutionRules.AirDragPerSecond), "Drag", Movement, "How quickly everything slows down. High drag = syrup, low = ice.", "", 0.2, 5, 0.1),
        new("maximumSpeed", nameof(EvolutionRules.MaximumSpeed), "Top speed", Movement, "No dot moves faster than this.", "units/s", 10, 150, 5),
    };

    public static EvolutionRuleDefinition? Find(string key) => Definitions.FirstOrDefault(definition => definition.Key == key);

    /// <summary>Presets: the factor each listed rule's shipped value is multiplied by (then kept inside the range). Starting points to play from.</summary>
    public static IReadOnlyList<(string Id, string Name, string Description, IReadOnlyDictionary<string, double> Factors)> Presets { get; } = new (string, string, string, IReadOnlyDictionary<string, double>)[]
    {
        ("lush-garden", "Lush garden", "More and stronger light, the dead fade sooner, nobody starves quickly: plants thrive and herds grow.",
            new Dictionary<string, double> { ["photonsPerSourcePerSecond"] = 1.6, ["photonEnergy"] = 1.2, ["corpseDecaySeconds"] = 0.7, ["starvationSecondsBeforeDeath"] = 1.5, ["basalEnergyPerDotPerSecond"] = 0.7 }),
        ("harsh-desert", "Harsh desert", "Weak light, costly upkeep, quick starvation and poor leftovers: only the thrifty survive.",
            new Dictionary<string, double> { ["photonsPerSourcePerSecond"] = 0.5, ["photonEnergy"] = 0.8, ["corpseNutritionFraction"] = 0.7, ["starvationSecondsBeforeDeath"] = 0.7, ["basalEnergyPerDotPerSecond"] = 1.3 }),
        ("hunters-paradise", "Hunters' paradise", "Harder bites, faster bites, faster animals: predators do well, prey must adapt.",
            new Dictionary<string, double> { ["mouthBiteDamage"] = 1.5, ["mouthBiteCooldownSeconds"] = 0.7, ["maximumSpeed"] = 1.3 }),
        ("slow-motion-life", "Slow-motion life", "Thick air and a low speed limit: everything drifts, chases are slow and patient.",
            new Dictionary<string, double> { ["airDragPerSecond"] = 1.6, ["maximumSpeed"] = 0.6 }),
    };
}
