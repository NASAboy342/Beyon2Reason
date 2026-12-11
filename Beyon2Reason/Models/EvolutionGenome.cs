using Beyon2Reason.Enums;

namespace Beyon2Reason.Models;

/// <summary>One dot of the body plan. Node 0 is always the core; every other node hangs on an earlier node.</summary>
public class EvolutionBodyGene
{
    public EvolutionDotType DotType { get; set; }
    /// <summary>Index of the node this one is bonded to (-1 for the core). Always smaller than this node's own index.</summary>
    public int ParentIndex { get; set; } = -1;
    /// <summary>Where the dot sits around its parent and how it is turned, relative to the parent's facing (radians).</summary>
    public float Angle { get; set; }

    public EvolutionBodyGene Clone() => new() { DotType = DotType, ParentIndex = ParentIndex, Angle = Angle };
}

/// <summary>
/// One synapse. A neuron id is stable under body changes: an input or output is (node index × ChannelsPerNode + channel),
/// so a connection to a dot the body no longer has is simply ignored, and the neuron count never has to mutate.
/// </summary>
public class EvolutionConnectionGene
{
    public bool SourceIsHidden { get; set; }
    public int SourceId { get; set; }
    public bool TargetIsOutput { get; set; }
    public int TargetId { get; set; }
    public float Weight { get; set; }

    public EvolutionConnectionGene Clone() => new()
    {
        SourceIsHidden = SourceIsHidden,
        SourceId = SourceId,
        TargetIsOutput = TargetIsOutput,
        TargetId = TargetId,
        Weight = Weight,
    };
}

/// <summary>Everything a core stores about how to build and run its organism. Copied (and maybe mutated) into every offspring.</summary>
public class EvolutionGenome
{
    public const int ChannelsPerNode = 64;

    public List<EvolutionBodyGene> Body { get; set; } = new();
    public int HiddenNeuronCount { get; set; }
    public List<EvolutionConnectionGene> Connections { get; set; } = new();

    /// <summary>Fraction of the energy capacity the core wants before it makes a copy of itself.</summary>
    public float ReproductionFraction { get; set; } = 0.9f;
    public float ReproductionCooldownSeconds { get; set; } = 30;
    /// <summary>Energy handed to the offspring's core.</summary>
    public float OffspringEnergy { get; set; } = 1.2f;
    /// <summary>How far from the parent the offspring appears.</summary>
    public float DispersalDistance { get; set; } = 8;
    /// <summary>Chance that an offspring is a mutated copy and not an exact one (it evolves with the genome).</summary>
    public float MutationChance { get; set; } = 0.6f;

    public EvolutionGenome Clone() => new()
    {
        Body = Body.Select(gene => gene.Clone()).ToList(),
        HiddenNeuronCount = HiddenNeuronCount,
        Connections = Connections.Select(connection => connection.Clone()).ToList(),
        ReproductionFraction = ReproductionFraction,
        ReproductionCooldownSeconds = ReproductionCooldownSeconds,
        OffspringEnergy = OffspringEnergy,
        DispersalDistance = DispersalDistance,
        MutationChance = MutationChance,
    };

    public static int NeuronId(int nodeIndex, int channel) => nodeIndex * ChannelsPerNode + channel;
}
