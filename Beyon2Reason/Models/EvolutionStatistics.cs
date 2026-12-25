namespace Beyon2Reason.Models;

/// <summary>One line of the kinds table: how many organisms of a kind live and what they are made of.</summary>
public class EvolutionSpeciesSummary
{
    public int SpeciesId { get; set; }
    public int Population { get; set; }
    public int DotsPerOrganism { get; set; }
    public int MaximumGeneration { get; set; }
    /// <summary>The dot types of the kind's first organism, as camelCase names with counts.</summary>
    public Dictionary<string, int> Body { get; set; } = new();
}

/// <summary>What the statistics panel shows. Sent as a text frame {"type":"evolution", ...} about four times a second.</summary>
public class EvolutionStatistics
{
    public string Type { get; set; } = "evolution";
    public long Tick { get; set; }
    public float Seconds { get; set; }
    public int Organisms { get; set; }
    public int Species { get; set; }
    public int Dots { get; set; }
    public int Photons { get; set; }
    public int EntropySources { get; set; }
    public long Births { get; set; }
    public long MutatedBirths { get; set; }
    public long DeathsByEating { get; set; }
    public long DeathsByStarvation { get; set; }
    public long DeathsByAge { get; set; }
    public int MaximumGeneration { get; set; }
    public float AverageEnergyFraction { get; set; }
    /// <summary>Organisms that have each ability, by camelCase dot type name: how many have a mouth, a leaf, a brain...</summary>
    public Dictionary<string, int> OrganismsWith { get; set; } = new();
    public Dictionary<string, int> DotsByType { get; set; } = new();
    public List<EvolutionSpeciesSummary> TopSpecies { get; set; } = new();
}

/// <summary>One organism seen from outside, for the inspector. Sent as {"type":"organism", ...} when a client inspects one.</summary>
public class EvolutionOrganismDetail
{
    public string Type { get; set; } = "organism";
    public bool Found { get; set; }
    public int Id { get; set; }
    public int SpeciesId { get; set; }
    public int Generation { get; set; }
    public int ParentId { get; set; }
    public int Children { get; set; }
    public float AgeSeconds { get; set; }
    public float Energy { get; set; }
    public float EnergyCapacity { get; set; }
    public int LiveDots { get; set; }
    public int MissingDots { get; set; }
    public int ExtraDots { get; set; }
    public bool HasWorkingBrain { get; set; }
    public int InputNeurons { get; set; }
    public int HiddenNeurons { get; set; }
    public int OutputNeurons { get; set; }
    public int Connections { get; set; }
    public float ReproductionFraction { get; set; }
    public float ReproductionCooldownSeconds { get; set; }
    public float OffspringEnergy { get; set; }
    public float DispersalDistance { get; set; }
    public float MutationChance { get; set; }
    public float CoreX { get; set; }
    public float CoreY { get; set; }
    public Dictionary<string, int> Body { get; set; } = new();
    /// <summary>Every neuron's value now, in the brain's order: inputs, then hidden, then outputs (counts: InputNeurons, HiddenNeurons, OutputNeurons).</summary>
    public float[]? Activations { get; set; }
}

/// <summary>A copy of a living organism's genome, to keep it as a design or to read its brain.</summary>
public class EvolutionOrganismGenome
{
    public int OrganismId { get; set; }
    public int SpeciesId { get; set; }
    public EvolutionGenome Genome { get; set; } = new();
}
