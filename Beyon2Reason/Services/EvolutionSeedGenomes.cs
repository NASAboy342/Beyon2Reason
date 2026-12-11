using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// The first organisms of a world, written by hand: a plant, a grazer and an armoured hunter. Evolution starts from these (or from whatever the user drops in).
/// The animals' brains are wired by hand to steer toward what the radar sees; mutation then reshapes them.
/// </summary>
public static class EvolutionSeedGenomes
{
    public const string PlantName = "plant";
    public const string GrazerName = "grazer";
    public const string HunterName = "hunter";

    public static IReadOnlyList<string> Names { get; } = new[] { PlantName, GrazerName, HunterName };

    public static EvolutionGenome Create(string name, EvolutionRules rules) => name switch
    {
        PlantName => CreatePlant(),
        GrazerName => CreateGrazer(rules),
        HunterName => CreateHunter(rules),
        _ => throw new ArgumentException($"Unknown organism '{name}'. Choose one of: {string.Join(", ", Names)}."),
    };

    static EvolutionGenome CreatePlant()
    {
        var genome = NewGenome(reproductionFraction: 0.9f, cooldownSeconds: 22, offspringEnergy: 1.1f, dispersalDistance: 14, mutationChance: 0.5f);
        AddNode(genome, EvolutionDotType.Wood, 0, 0);
        AddNode(genome, EvolutionDotType.Leaf, 1, 0.5f);
        AddNode(genome, EvolutionDotType.Leaf, 1, -0.5f);
        AddNode(genome, EvolutionDotType.Leaf, 0, MathF.PI / 2);
        AddNode(genome, EvolutionDotType.Leaf, 0, -MathF.PI / 2);
        AddNode(genome, EvolutionDotType.Leaf, 0, MathF.PI);
        return genome;
    }

    // The six places around a core, as multiples of 60 degrees: 0 front, 1 front-left, 2 back-left, 3 behind, 4 back-right, 5 front-right.
    // The motion dot sits at the front, between two mouths: pulling at the nose swings the nose toward where the push points
    // (a push at the tail would swing the nose away), and the other dots are placed in mirrored pairs, so the push goes through the
    // centre of mass.
    const float Sixth = MathF.PI / 3;

    static EvolutionGenome CreateGrazer(EvolutionRules rules)
    {
        var genome = NewGenome(reproductionFraction: 0.7f, cooldownSeconds: 30, offspringEnergy: 3.7f, dispersalDistance: 6, mutationChance: 0.6f);
        int motion = AddNode(genome, EvolutionDotType.Motion, 0, 0);
        AddNode(genome, EvolutionDotType.Mouth, 0, Sixth);
        AddNode(genome, EvolutionDotType.Mouth, 0, -Sixth);
        int radar = AddNode(genome, EvolutionDotType.Radar, 0, 2 * Sixth);
        AddNode(genome, EvolutionDotType.Brain, 0, -2 * Sixth);
        AddNode(genome, EvolutionDotType.EnergyStorage, 0, 3 * Sixth);
        WireSteering(genome, rules, radar, motion, genome.Body[radar].Angle, genome.Body[motion].Angle, EvolutionSenseClass.OtherKind, 6f);
        WireSteering(genome, rules, radar, motion, genome.Body[radar].Angle, genome.Body[motion].Angle, EvolutionSenseClass.Food, 6f);
        WireSearching(genome, motion, genome.Body[motion].Angle, 0.8f);
        return genome;
    }

    static EvolutionGenome CreateHunter(EvolutionRules rules)
    {
        var genome = NewGenome(reproductionFraction: 0.75f, cooldownSeconds: 45, offspringEnergy: 5.2f, dispersalDistance: 7, mutationChance: 0.6f);
        int motion = AddNode(genome, EvolutionDotType.Motion, 0, 0);
        AddNode(genome, EvolutionDotType.Mouth, 0, Sixth);
        AddNode(genome, EvolutionDotType.Mouth, 0, -Sixth);
        int radar = AddNode(genome, EvolutionDotType.Radar, 0, 2 * Sixth);
        AddNode(genome, EvolutionDotType.Brain, 0, -2 * Sixth);
        int armor = AddNode(genome, EvolutionDotType.Armor, 0, 3 * Sixth);
        AddNode(genome, EvolutionDotType.EnergyStorage, armor, Sixth);
        AddNode(genome, EvolutionDotType.EnergyStorage, armor, -Sixth);
        WireSteering(genome, rules, radar, motion, genome.Body[radar].Angle, genome.Body[motion].Angle, EvolutionSenseClass.OtherKind, 8f);
        WireSteering(genome, rules, radar, motion, genome.Body[radar].Angle, genome.Body[motion].Angle, EvolutionSenseClass.Food, 3f);
        WireSearching(genome, motion, genome.Body[motion].Angle, 0.8f);
        return genome;
    }

    static EvolutionGenome NewGenome(float reproductionFraction, float cooldownSeconds, float offspringEnergy, float dispersalDistance, float mutationChance)
    {
        var genome = new EvolutionGenome
        {
            ReproductionFraction = reproductionFraction,
            ReproductionCooldownSeconds = cooldownSeconds,
            OffspringEnergy = offspringEnergy,
            DispersalDistance = dispersalDistance,
            MutationChance = mutationChance,
        };
        genome.Body.Add(new EvolutionBodyGene { DotType = EvolutionDotType.Core });
        return genome;
    }

    static int AddNode(EvolutionGenome genome, EvolutionDotType dotType, int parentIndex, float angle)
    {
        genome.Body.Add(new EvolutionBodyGene { DotType = dotType, ParentIndex = parentIndex, Angle = angle });
        return genome.Body.Count - 1;
    }

    /// <summary>
    /// Each radar sector of one class pushes the motion dot toward that sector. A sector's direction is turned from the radar's frame
    /// into the motion dot's frame, because a motion dot thrusts along its own facing.
    /// </summary>
    static void WireSteering(
        EvolutionGenome genome, EvolutionRules rules, int radarNode, int motionNode,
        float radarFacing, float motionFacing, EvolutionSenseClass senseClass, float gain)
    {
        for (int sector = 0; sector < rules.RadarSectorCount; sector++)
        {
            float sectorCenter = (sector + 0.5f) * 2 * MathF.PI / rules.RadarSectorCount;
            float localDirection = radarFacing + sectorCenter - motionFacing;
            int inputId = EvolutionGenome.NeuronId(radarNode, sector * EvolutionChannels.ClassCount + (int)senseClass);
            genome.Connections.Add(new EvolutionConnectionGene { SourceId = inputId, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(motionNode, 0), Weight = gain * MathF.Cos(localDirection) });
            genome.Connections.Add(new EvolutionConnectionGene { SourceId = inputId, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(motionNode, 1), Weight = gain * MathF.Sin(localDirection) });
        }
    }

    /// <summary>
    /// The radar only sees ten radii far, so with nothing in sight a hand-wired animal walks slowly forward (the bias input pushes the
    /// motion dot toward the mouth) instead of standing still. Evolution is free to change that.
    /// </summary>
    static void WireSearching(EvolutionGenome genome, int motionNode, float motionFacing, float gain)
    {
        float forwardInMotionFrame = 0 - motionFacing; // the mouth faces along the core's own direction
        int biasInput = EvolutionGenome.NeuronId(0, EvolutionChannels.CoreBiasChannel);
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = biasInput, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(motionNode, 0), Weight = gain * MathF.Cos(forwardInMotionFrame) });
        genome.Connections.Add(new EvolutionConnectionGene { SourceId = biasInput, TargetIsOutput = true, TargetId = EvolutionGenome.NeuronId(motionNode, 1), Weight = gain * MathF.Sin(forwardInMotionFrame) });
    }
}
