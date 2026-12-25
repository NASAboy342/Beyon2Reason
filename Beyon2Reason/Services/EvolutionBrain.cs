using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// The neural network of one organism, built from its genome: inputs come from the sensing dots, outputs go to the motion and motor dots.
/// The shape (how many inputs and outputs) follows the body; only the hidden neurons and the connections come from mutation.
/// </summary>
public class EvolutionBrain
{
    readonly float[] activations;
    readonly int inputCount;
    readonly int hiddenCount;
    readonly int[] sourceIndices;
    readonly float[] weights;
    readonly int[] connectionRangeStart; // per hidden or output neuron (in activation order, offset by inputCount), plus an end marker
    readonly int[] firstInputIndexOfNode;
    readonly int[] firstOutputIndexOfNode;

    public int HiddenCount => hiddenCount;
    public int ConnectionCount => weights.Length;
    public int OutputCount => activations.Length - inputCount - hiddenCount;
    public int InputCount => inputCount;

    public EvolutionBrain(EvolutionGenome genome, EvolutionRules rules)
    {
        int nodeCount = genome.Body.Count;
        firstInputIndexOfNode = new int[nodeCount];
        firstOutputIndexOfNode = new int[nodeCount];
        inputCount = 0;
        int outputTotal = 0;
        int brainDotCount = 0;
        for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
        {
            EvolutionDotType dotType = genome.Body[nodeIndex].DotType;
            int inputChannels = EvolutionChannels.InputChannelCount(dotType, rules);
            int outputChannels = EvolutionChannels.OutputChannelCount(dotType);
            firstInputIndexOfNode[nodeIndex] = inputChannels > 0 ? inputCount : -1;
            firstOutputIndexOfNode[nodeIndex] = outputChannels > 0 ? outputTotal : -1;
            inputCount += inputChannels;
            outputTotal += outputChannels;
            if (dotType == EvolutionDotType.Brain)
                brainDotCount++;
        }

        hiddenCount = Math.Min(genome.HiddenNeuronCount, brainDotCount * rules.HiddenNeuronsPerBrainDot);
        activations = new float[inputCount + hiddenCount + outputTotal];

        var compiled = new List<(int target, int source, float weight)>();
        foreach (EvolutionConnectionGene connection in genome.Connections)
        {
            int source = ResolveSource(genome, rules, connection);
            int target = ResolveTarget(genome, connection);
            if (source < 0 || target < 0)
                continue;
            compiled.Add((target, source, connection.Weight));
        }
        compiled.Sort((left, right) => left.target != right.target ? left.target.CompareTo(right.target) : left.source.CompareTo(right.source));

        sourceIndices = new int[compiled.Count];
        weights = new float[compiled.Count];
        connectionRangeStart = new int[hiddenCount + outputTotal + 1];
        int connectionIndex = 0;
        for (int neuronOffset = 0; neuronOffset < hiddenCount + outputTotal; neuronOffset++)
        {
            connectionRangeStart[neuronOffset] = connectionIndex;
            while (connectionIndex < compiled.Count && compiled[connectionIndex].target == inputCount + neuronOffset)
            {
                sourceIndices[connectionIndex] = compiled[connectionIndex].source;
                weights[connectionIndex] = compiled[connectionIndex].weight;
                connectionIndex++;
            }
        }
        connectionRangeStart[hiddenCount + outputTotal] = connectionIndex;
    }

    /// <summary>The activation index of an input channel of a node, or -1 when the node has no such input.</summary>
    public int InputIndexOf(int nodeIndex, int channel)
    {
        int first = firstInputIndexOfNode[nodeIndex];
        return first < 0 ? -1 : first + channel;
    }

    public int OutputIndexOf(int nodeIndex, int channel)
    {
        int first = firstOutputIndexOfNode[nodeIndex];
        return first < 0 ? -1 : inputCount + hiddenCount + first + channel;
    }

    /// <summary>A copy of every neuron's current value in the brain's own order: the inputs, then the hidden neurons, then the outputs (for the inspector).</summary>
    public float[] GetActivations() => (float[])activations.Clone();

    public void SetInput(int activationIndex, float value) => activations[activationIndex] = value;

    public float GetActivation(int activationIndex) => activations[activationIndex];

    /// <summary>Runs the network once: hidden neurons in order (a hidden neuron only listens to lower ones), then the outputs.</summary>
    public void Think()
    {
        int neuronTotal = activations.Length - inputCount;
        for (int neuronOffset = 0; neuronOffset < neuronTotal; neuronOffset++)
        {
            float sum = 0;
            for (int connectionIndex = connectionRangeStart[neuronOffset]; connectionIndex < connectionRangeStart[neuronOffset + 1]; connectionIndex++)
                sum += activations[sourceIndices[connectionIndex]] * weights[connectionIndex];
            activations[inputCount + neuronOffset] = MathF.Tanh(sum);
        }
    }

    int ResolveSource(EvolutionGenome genome, EvolutionRules rules, EvolutionConnectionGene connection)
    {
        if (connection.SourceIsHidden)
            return connection.SourceId >= 0 && connection.SourceId < hiddenCount ? inputCount + connection.SourceId : -1;

        int nodeIndex = connection.SourceId / EvolutionGenome.ChannelsPerNode;
        int channel = connection.SourceId % EvolutionGenome.ChannelsPerNode;
        if (nodeIndex < 0 || nodeIndex >= genome.Body.Count || channel >= EvolutionChannels.InputChannelCount(genome.Body[nodeIndex].DotType, rules))
            return -1;
        return firstInputIndexOfNode[nodeIndex] + channel;
    }

    int ResolveTarget(EvolutionGenome genome, EvolutionConnectionGene connection)
    {
        if (!connection.TargetIsOutput)
        {
            // A hidden neuron may only listen to a lower hidden neuron, so one pass in order is enough.
            bool listensToLaterNeuron = connection.SourceIsHidden && connection.SourceId >= connection.TargetId;
            if (connection.TargetId < 0 || connection.TargetId >= hiddenCount || listensToLaterNeuron)
                return -1;
            return inputCount + connection.TargetId;
        }

        int nodeIndex = connection.TargetId / EvolutionGenome.ChannelsPerNode;
        int channel = connection.TargetId % EvolutionGenome.ChannelsPerNode;
        if (nodeIndex < 0 || nodeIndex >= genome.Body.Count || channel >= EvolutionChannels.OutputChannelCount(genome.Body[nodeIndex].DotType))
            return -1;
        return inputCount + hiddenCount + firstOutputIndexOfNode[nodeIndex] + channel;
    }
}

/// <summary>How many input and output channels each dot type has. Core: bias and energy. Radar: sectors × classes. Touch: one per class.</summary>
public static class EvolutionChannels
{
    public const int ClassCount = 4;
    public const int CoreBiasChannel = 0;
    public const int CoreEnergyChannel = 1;

    public static int InputChannelCount(EvolutionDotType dotType, EvolutionRules rules) => dotType switch
    {
        EvolutionDotType.Core => 2,
        EvolutionDotType.Radar => rules.RadarSectorCount * ClassCount,
        EvolutionDotType.TouchSensor => ClassCount,
        _ => 0,
    };

    public static int OutputChannelCount(EvolutionDotType dotType) => dotType switch
    {
        EvolutionDotType.Motion => 2,
        EvolutionDotType.Motor => 1,
        _ => 0,
    };
}
