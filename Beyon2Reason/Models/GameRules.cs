namespace Beyon2Reason.Models;

/// <summary>
/// The rules and the map of one game. Loaded from GameData/gameRules.json.
/// There is deliberately no win or lose rule: the war never ends. A Commander that dies respawns, and a team that loses
/// everything starts again from its fallback start (see GamePlan.md, section 0).
/// </summary>
public record GameRules
{
    public float MapWidth { get; init; }
    public float MapHeight { get; init; }
    public IReadOnlyList<TeamStart> TeamStarts { get; init; } = Array.Empty<TeamStart>();
    public ResourceAmount StartingResources { get; init; } = new();

    /// <summary>What every team can store before any storage building or unit adds to it.</summary>
    public ResourceAmount BaseStorage { get; init; } = new();

    /// <summary>Fraction (0 to 1) of a dead unit's metal cost that its wreck holds. A balance placeholder: reclaiming wrecks is not built yet.</summary>
    public float WreckMetalFraction { get; init; }
    public IReadOnlyList<MetalSpot> MetalSpots { get; init; } = Array.Empty<MetalSpot>();
    public CommanderRespawnRules CommanderRespawn { get; init; } = new();
    public DominanceSettings Dominance { get; init; } = new();
    public FallbackStartKit FallbackStartKit { get; init; } = new();
}

public record TeamStart
{
    public int TeamIndex { get; init; }
    public float PositionX { get; init; }
    public float PositionY { get; init; }

    /// <summary>Where the team starts again after it lost everything.</summary>
    public float FallbackPositionX { get; init; }
    public float FallbackPositionY { get; init; }
}

public record ResourceAmount
{
    public float Metal { get; init; }
    public float Energy { get; init; }
}

public record MetalSpot
{
    public float PositionX { get; init; }
    public float PositionY { get; init; }
    public float MetalPerSecond { get; init; }
}

public record CommanderRespawnRules
{
    /// <summary>Seconds between the Commander's death and its respawn.</summary>
    public float DelaySeconds { get; init; }

    /// <summary>Fraction (0 to 1) of the victim's metal and energy stock lost when its Commander dies.</summary>
    public float StockPenaltyFraction { get; init; }

    /// <summary>Fraction (0 to 1) of the dead Commander's metal cost paid to the killer.</summary>
    public float BountyFraction { get; init; }
}

/// <summary>Dominance is the only score: it rises with territory and kills, and decays so nobody can rest.</summary>
public record DominanceSettings
{
    public float PointsPerMetalSpotPerSecond { get; init; }
    public float PointsPerCommanderKill { get; init; }
    public float PointsPerDestroyedMetalCost { get; init; }

    /// <summary>Fraction (0 to 1) of a team's Dominance lost each second.</summary>
    public float DecayFractionPerSecond { get; init; }

    /// <summary>Fraction (0 to 1) of its Dominance a team loses when its Commander dies (a humiliation, not an ending).</summary>
    public float CommanderDeathLossFraction { get; init; }
}

/// <summary>What a team that lost everything starts again with (the Commander always comes with it).</summary>
public record FallbackStartKit
{
    public ResourceAmount Resources { get; init; } = new();
    public IReadOnlyList<string> UnitIdentifiers { get; init; } = Array.Empty<string>();
}
