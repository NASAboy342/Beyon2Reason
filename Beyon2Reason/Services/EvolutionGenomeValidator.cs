using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Decides whether a hand-made genome may enter the world. It only says no (with the reason); it never repairs anything,
/// so the designer sees exactly what is wrong. Every bound comes from the rules or from <see cref="EvolutionGenomeLimits"/>.
/// </summary>
public class EvolutionGenomeValidator
{
    const float MinimumAngleDifference = 0.01f;

    readonly EvolutionRules rules;

    public EvolutionGenomeValidator(EvolutionRules rules) => this.rules = rules;

    /// <exception cref="ArgumentException">With the first problem found.</exception>
    public void Validate(EvolutionGenome? genome)
    {
        if (genome is null)
            throw new ArgumentException("The creature needs a genome.");
        ValidateBody(genome);
        ValidateBrain(genome);
        ValidateLifeSettings(genome);
    }

    void ValidateBody(EvolutionGenome genome)
    {
        if (genome.Body is null || genome.Body.Count == 0)
            throw new ArgumentException("The body needs at least a core.");
        if (genome.Body.Count > rules.MaximumDotsPerGenome)
            throw new ArgumentException($"A body has at most {rules.MaximumDotsPerGenome} dots.");
        if (genome.Body[0].DotType != EvolutionDotType.Core || genome.Body[0].ParentIndex != -1)
            throw new ArgumentException("The first dot must be the core and hang on nothing.");

        for (int nodeIndex = 1; nodeIndex < genome.Body.Count; nodeIndex++)
        {
            EvolutionBodyGene gene = genome.Body[nodeIndex];
            if (!Enum.IsDefined(gene.DotType))
                throw new ArgumentException($"Dot {nodeIndex} has an unknown type.");
            if (gene.DotType == EvolutionDotType.Core)
                throw new ArgumentException($"Dot {nodeIndex} is a second core: a creature has exactly one.");
            if (gene.DotType == EvolutionDotType.Fat)
                throw new ArgumentException($"Dot {nodeIndex} is fat: fat is made by the world, not designed.");
            if (gene.ParentIndex < 0 || gene.ParentIndex >= nodeIndex)
                throw new ArgumentException($"Dot {nodeIndex} must hang on an earlier dot.");
            if (!float.IsFinite(gene.Angle))
                throw new ArgumentException($"Dot {nodeIndex} has an angle that is not a number.");
        }

        for (int nodeIndex = 1; nodeIndex < genome.Body.Count; nodeIndex++)
        {
            for (int earlierIndex = 1; earlierIndex < nodeIndex; earlierIndex++)
            {
                bool sameParent = genome.Body[earlierIndex].ParentIndex == genome.Body[nodeIndex].ParentIndex;
                if (sameParent && AngleDifference(genome.Body[earlierIndex].Angle, genome.Body[nodeIndex].Angle) < MinimumAngleDifference)
                    throw new ArgumentException($"Dots {earlierIndex} and {nodeIndex} sit on the same place around dot {genome.Body[nodeIndex].ParentIndex}.");
            }
        }
    }

    void ValidateBrain(EvolutionGenome genome)
    {
        int brainDotCount = genome.Body.Count(gene => gene.DotType == EvolutionDotType.Brain);
        int hiddenLimit = Math.Min(EvolutionGenomeLimits.MaximumHiddenNeuronCount, brainDotCount * rules.HiddenNeuronsPerBrainDot);
        if (genome.HiddenNeuronCount < 0 || genome.HiddenNeuronCount > hiddenLimit)
            throw new ArgumentException($"This body allows 0 to {hiddenLimit} hidden neurons ({rules.HiddenNeuronsPerBrainDot} for each brain dot).");

        if (genome.Connections is null)
            throw new ArgumentException("The connections list is missing.");
        if (genome.Connections.Count > EvolutionGenomeLimits.MaximumConnectionCount)
            throw new ArgumentException($"A brain has at most {EvolutionGenomeLimits.MaximumConnectionCount} connections.");

        for (int connectionIndex = 0; connectionIndex < genome.Connections.Count; connectionIndex++)
        {
            EvolutionConnectionGene connection = genome.Connections[connectionIndex];
            string label = $"Connection {connectionIndex + 1}";
            if (!float.IsFinite(connection.Weight) || Math.Abs(connection.Weight) > EvolutionGenomeLimits.MaximumConnectionWeight)
                throw new ArgumentException($"{label}: the weight must be a number between -{EvolutionGenomeLimits.MaximumConnectionWeight} and {EvolutionGenomeLimits.MaximumConnectionWeight}.");

            if (connection.SourceIsHidden)
            {
                if (connection.SourceId < 0 || connection.SourceId >= genome.HiddenNeuronCount)
                    throw new ArgumentException($"{label}: it starts at a hidden neuron that does not exist.");
            }
            else if (!IsRealChannel(genome, connection.SourceId, input: true))
                throw new ArgumentException($"{label}: it starts at an input that the body does not have.");

            if (connection.TargetIsOutput)
            {
                if (!IsRealChannel(genome, connection.TargetId, input: false))
                    throw new ArgumentException($"{label}: it ends at an output that the body does not have.");
            }
            else
            {
                if (connection.TargetId < 0 || connection.TargetId >= genome.HiddenNeuronCount)
                    throw new ArgumentException($"{label}: it ends at a hidden neuron that does not exist.");
                if (connection.SourceIsHidden && connection.SourceId >= connection.TargetId)
                    throw new ArgumentException($"{label}: a hidden neuron may only listen to a lower-numbered hidden neuron.");
            }
        }
    }

    void ValidateLifeSettings(EvolutionGenome genome)
    {
        RequireInRange("The reproduction fraction", genome.ReproductionFraction, EvolutionGenomeLimits.MinimumReproductionFraction, EvolutionGenomeLimits.MaximumReproductionFraction);
        RequireInRange("The reproduction cool-down", genome.ReproductionCooldownSeconds, rules.MinimumReproductionCooldownSeconds, rules.MaximumReproductionCooldownSeconds);
        RequireInRange("The offspring energy", genome.OffspringEnergy, EvolutionGenomeLimits.MinimumOffspringEnergy, EvolutionGenomeLimits.MaximumOffspringEnergy);
        RequireInRange("The dispersal distance", genome.DispersalDistance, EvolutionGenomeLimits.MinimumDispersalDistance, EvolutionGenomeLimits.MaximumDispersalDistance);
        RequireInRange("The mutation chance", genome.MutationChance, EvolutionGenomeLimits.MinimumMutationChance, EvolutionGenomeLimits.MaximumMutationChance);
    }

    bool IsRealChannel(EvolutionGenome genome, int neuronId, bool input)
    {
        if (neuronId < 0)
            return false;
        int nodeIndex = neuronId / EvolutionGenome.ChannelsPerNode;
        int channel = neuronId % EvolutionGenome.ChannelsPerNode;
        if (nodeIndex >= genome.Body.Count)
            return false;
        EvolutionDotType dotType = genome.Body[nodeIndex].DotType;
        int channelCount = input ? EvolutionChannels.InputChannelCount(dotType, rules) : EvolutionChannels.OutputChannelCount(dotType);
        return channel < channelCount;
    }

    static void RequireInRange(string label, float value, float minimum, float maximum)
    {
        if (!float.IsFinite(value) || value < minimum || value > maximum)
            throw new ArgumentException($"{label} must be between {minimum} and {maximum}.");
    }

    /// <summary>The smaller turn between two angles, in radians (0 to π).</summary>
    static float AngleDifference(float firstAngle, float secondAngle)
    {
        float difference = MathF.Abs(firstAngle - secondAngle) % (2 * MathF.PI);
        return difference > MathF.PI ? 2 * MathF.PI - difference : difference;
    }
}
