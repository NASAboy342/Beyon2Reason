using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>A living thing: a core, the dots its genome describes, a few extras, an energy pool and maybe a brain.</summary>
public class EvolutionOrganism
{
    public int Id;
    public EvolutionGenome Genome = new();
    public EvolutionBrain Brain = null!;
    public int SpeciesId;
    public int Generation;
    public int ParentId;

    public EvolutionDot Core = null!;
    /// <summary>One entry per node of the body plan; null while that dot is missing (destroyed, or not grown yet).</summary>
    public EvolutionDot?[] Slots = Array.Empty<EvolutionDot?>();
    public List<EvolutionDot> ExtraDots = new();

    public float Energy;
    public float EnergyCapacity;
    public float AgeSeconds;
    public float ReproductionCooldownSeconds;
    public float RegrowTimer;
    public float LeafGrowthTimer;
    public float FatCreateTimer;
    public float StarvingSeconds;
    /// <summary>Energy that did not fit into the pool. A storage dot turns it into fat.</summary>
    public float PendingOverflow;
    public bool IsAlive = true;
    public int Children;

    public int LiveDotCount;
}
