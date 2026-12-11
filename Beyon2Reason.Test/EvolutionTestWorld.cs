using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>Small helpers: an empty world without entropy sources, hand-made genomes, and stepping.</summary>
public static class EvolutionTestWorld
{
    public const float SecondsPerTick = 1f / 30f;

    public static EvolutionRules QuietRules() => new() { StartingEntropySourceCount = 0, MaximumAgeSeconds = 0 };

    public static EvolutionWorld CreateEmpty(EvolutionRules? rules = null, int seed = 1) => new(rules ?? QuietRules(), seed, populate: false);

    public static void Advance(EvolutionWorld world, int tickCount)
    {
        for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            world.AdvanceOneTick(SecondsPerTick);
    }

    public static void AdvanceSeconds(EvolutionWorld world, float seconds) => Advance(world, (int)(seconds * 30));

    /// <summary>A genome that never mutates and does not reproduce on its own (its cool-down is far away).</summary>
    public static EvolutionGenome Genome(params (EvolutionDotType dotType, int parentIndex, float angle)[] nodes)
    {
        var genome = new EvolutionGenome { ReproductionCooldownSeconds = 10000, MutationChance = 0.1f };
        genome.Body.Add(new EvolutionBodyGene { DotType = EvolutionDotType.Core });
        foreach (var (dotType, parentIndex, angle) in nodes)
            genome.Body.Add(new EvolutionBodyGene { DotType = dotType, ParentIndex = parentIndex, Angle = angle });
        return genome;
    }

    public static EvolutionOrganism Spawn(EvolutionWorld world, EvolutionGenome genome, float positionX = 300, float positionY = 300, bool fullyGrown = true, float? energy = null) =>
        world.SpawnOrganism(genome, positionX, positionY, fullyGrown, 0, 0, 0, energy ?? -1);

    public static EvolutionDot First(EvolutionOrganism organism, EvolutionDotType dotType) =>
        organism.Slots.First(dot => dot != null && dot.DotType == dotType)!;
}
