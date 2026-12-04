using Beyon2Reason.Enums;

namespace Beyon2Reason.Models;

/// <summary>
/// Everything the game needs to know about one unit or building type. Loaded from GameData/unitDefinitions.json.
/// Distances are world units (the map is 4096 wide), times are seconds. The numbers in the shipped file are
/// balance placeholders inspired by Beyond All Reason, to be tuned by playing.
/// </summary>
public record UnitDefinition
{
    /// <summary>Unique, human readable key used by build lists and rules, for example "metalExtractor".</summary>
    public string Identifier { get; init; } = "";
    public string Name { get; init; } = "";
    public int TechLevel { get; init; } = 1;
    public UnitKind Kind { get; init; }

    public float Health { get; init; }

    /// <summary>World units per second. Zero for buildings.</summary>
    public float Speed { get; init; }

    /// <summary>Radians per second. Zero for buildings.</summary>
    public float TurnRate { get; init; }

    /// <summary>Collision radius in world units.</summary>
    public float Radius { get; init; }

    public float MetalCost { get; init; }
    public float EnergyCost { get; init; }

    /// <summary>Work needed to build it. A builder advances progress by its build power per second.</summary>
    public float BuildTime { get; init; }

    /// <summary>Work per second this unit contributes when building, assisting, repairing or reclaiming.</summary>
    public float BuildPower { get; init; }

    /// <summary>How far from the builder the target may be. Used by constructors, the Commander and nano turrets.</summary>
    public float BuildRange { get; init; }

    public float SightRange { get; init; }

    /// <summary>How far it detects units as anonymous dots (radar), beyond what it can see. 0 for most units.</summary>
    public float RadarRange { get; init; }

    public float MetalIncomePerSecond { get; init; }
    public float EnergyIncomePerSecond { get; init; }
    public float EnergyUpkeepPerSecond { get; init; }
    public float MetalStorage { get; init; }
    public float EnergyStorage { get; init; }

    /// <summary>
    /// Greater than zero for metal extractors: the metal they produce is this multiplier times the metal per second of the
    /// metal spot they stand on, and they can only be placed on a spot.
    /// </summary>
    public float MetalSpotMultiplier { get; init; }

    /// <summary>Set for energy converters: spends energy, makes metal.</summary>
    public EnergyConversion? ConvertsEnergyToMetal { get; init; }

    /// <summary>Identifiers of the unit types this unit can build.</summary>
    public IReadOnlyList<string> BuildList { get; init; } = Array.Empty<string>();

    public IReadOnlyList<WeaponDefinition> Weapons { get; init; } = Array.Empty<WeaponDefinition>();
}

public record WeaponDefinition
{
    public string Name { get; init; } = "";
    public float Damage { get; init; }
    public float Range { get; init; }
    public float ReloadSeconds { get; init; }

    /// <summary>Zero means the damage hits only what the projectile touches.</summary>
    public float SplashRadius { get; init; }

    /// <summary>World units per second.</summary>
    public float ProjectileSpeed { get; init; }
}

public record EnergyConversion
{
    public float EnergyPerSecond { get; init; }
    public float MetalPerSecond { get; init; }
}
