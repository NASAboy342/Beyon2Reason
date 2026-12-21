namespace Beyon2Reason.Models;

/// <summary>A creature the user designed: a name, a note and the genome the world builds it from.</summary>
public class EvolutionCreatureDesign
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public EvolutionGenome Genome { get; set; } = new();
}

/// <summary>One row of the creature list.</summary>
public class EvolutionCreatureInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int DotCount { get; set; }
    public int HiddenNeuronCount { get; set; }
    public int ConnectionCount { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class EvolutionCreatureRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public EvolutionGenome? Genome { get; set; }
}

public class EvolutionSpawnCreatureRequest
{
    public float? PositionX { get; set; }
    public float? PositionY { get; set; }
}

/// <summary>A seed organism as an editable genome (a starting point for a design).</summary>
public class EvolutionCreatureTemplate
{
    public string Name { get; set; } = "";
    public EvolutionGenome Genome { get; set; } = new();
}

public class EvolutionDesignDotType
{
    public string Name { get; set; } = "";
    public int Id { get; set; }
    /// <summary>False for the core (always the first dot, added by the designer itself) and for fat (made by the world).</summary>
    public bool Placeable { get; set; }
    public float BuildCost { get; set; }
    /// <summary>Energy per second the dot costs just by existing, including what its kind of sense or brain adds. Thrust and torque cost extra while used.</summary>
    public float UpkeepPerSecond { get; set; }
    public float Health { get; set; }
    public float Weight { get; set; }
    public float Radius { get; set; }
    public float Nutrition { get; set; }
    public bool IsRigid { get; set; }
    public int InputChannels { get; set; }
    public int OutputChannels { get; set; }
    public string Description { get; set; } = "";
}

public class EvolutionDesignLimits
{
    public int MaximumBodyDots { get; set; }
    public int MaximumHiddenNeurons { get; set; }
    public int MaximumConnections { get; set; }
    public float MaximumConnectionWeight { get; set; }
    public int MaximumNameLength { get; set; }
    public int MaximumDescriptionLength { get; set; }
}

public class EvolutionRange
{
    public float Minimum { get; set; }
    public float Maximum { get; set; }
}

public class EvolutionLifeLimits
{
    public EvolutionRange ReproductionFraction { get; set; } = new();
    public EvolutionRange ReproductionCooldownSeconds { get; set; } = new();
    public EvolutionRange OffspringEnergy { get; set; } = new();
    public EvolutionRange DispersalDistance { get; set; } = new();
    public EvolutionRange MutationChance { get; set; } = new();
}

/// <summary>Everything the designer UI needs to know about the rules, so it never copies a number.</summary>
public class EvolutionDesignCatalog
{
    public List<EvolutionDesignDotType> DotTypes { get; set; } = new();
    /// <summary>Distance between a dot and its parent, per pair of radii: (parent radius + child radius) × this factor.</summary>
    public float BondDistanceFactor { get; set; }
    /// <summary>Distance between two dots of radius 1 (the usual case), for a quick layout.</summary>
    public float BondLength { get; set; }
    public int RadarSectorCount { get; set; }
    public List<string> ClassNames { get; set; } = new();
    public int HiddenNeuronsPerBrainDot { get; set; }
    public int ChannelsPerNode { get; set; }
    public float CoreEnergyCapacity { get; set; }
    public float EnergyStorageCapacity { get; set; }
    public EvolutionDesignLimits Limits { get; set; } = new();
    public EvolutionLifeLimits LifeLimits { get; set; } = new();
}
