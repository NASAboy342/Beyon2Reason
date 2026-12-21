using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Copies a genome and changes it a little: weights, connections, hidden neurons, the body plan, the life settings.
/// Input and output neurons are never mutated directly: they follow the sensing and moving dots the body has.
/// </summary>
public class EvolutionGenomeMutator
{
    const int MaximumHiddenNeuronCount = EvolutionGenomeLimits.MaximumHiddenNeuronCount;
    const int MaximumConnectionCount = EvolutionGenomeLimits.MaximumConnectionCount;

    readonly EvolutionRules rules;
    readonly Random random;

    public EvolutionGenomeMutator(EvolutionRules rules, Random random)
    {
        this.rules = rules;
        this.random = random;
    }

    /// <summary>The offspring's genome: an exact copy, or (by the genome's own mutation chance) one to three small changes.</summary>
    public EvolutionGenome CreateOffspringGenome(EvolutionGenome parentGenome)
    {
        EvolutionGenome offspringGenome = parentGenome.Clone();
        if (random.NextDouble() >= parentGenome.MutationChance)
            return offspringGenome;

        int mutationCount = 1 + (random.NextDouble() < 0.35 ? 1 : 0) + (random.NextDouble() < 0.1 ? 1 : 0);
        for (int mutationIndex = 0; mutationIndex < mutationCount; mutationIndex++)
            ApplyOneMutation(offspringGenome);
        return offspringGenome;
    }

    void ApplyOneMutation(EvolutionGenome genome)
    {
        double roll = random.NextDouble();
        if (roll < 0.28) PerturbWeight(genome);
        else if (roll < 0.40) AddConnection(genome);
        else if (roll < 0.45) RemoveConnection(genome);
        else if (roll < 0.51) AddHiddenNeuron(genome);
        else if (roll < 0.54) RemoveHiddenNeuron(genome);
        else if (roll < 0.62) AddBodyNode(genome);
        else if (roll < 0.70) TurnBodyNode(genome);
        else if (roll < 0.75) ChangeBodyNodeType(genome);
        else if (roll < 0.79) RemoveBodyNode(genome);
        else ChangeLifeSetting(genome);
    }

    void PerturbWeight(EvolutionGenome genome)
    {
        if (genome.Connections.Count == 0)
        {
            AddConnection(genome);
            return;
        }
        EvolutionConnectionGene connection = genome.Connections[random.Next(genome.Connections.Count)];
        connection.Weight = Math.Clamp(connection.Weight + Gaussian() * 0.4f, -4, 4);
    }

    void AddConnection(EvolutionGenome genome)
    {
        if (genome.Connections.Count >= MaximumConnectionCount)
            return;
        List<int> inputIds = ListNeuronIds(genome, isInput: true);
        List<int> outputIds = ListNeuronIds(genome, isInput: false);
        if (outputIds.Count == 0 && genome.HiddenNeuronCount == 0)
            return;

        bool sourceIsHidden = genome.HiddenNeuronCount > 0 && (inputIds.Count == 0 || random.NextDouble() < 0.3);
        int sourceId = sourceIsHidden ? random.Next(genome.HiddenNeuronCount) : inputIds[random.Next(inputIds.Count)];

        bool targetIsOutput;
        int targetId;
        if (sourceIsHidden && sourceId == genome.HiddenNeuronCount - 1)
        {
            targetIsOutput = true; // the last hidden neuron has nobody after it
            if (outputIds.Count == 0) return;
            targetId = outputIds[random.Next(outputIds.Count)];
        }
        else if (genome.HiddenNeuronCount > 0 && (outputIds.Count == 0 || random.NextDouble() < 0.4))
        {
            targetIsOutput = false;
            int lowest = sourceIsHidden ? sourceId + 1 : 0;
            targetId = lowest + random.Next(genome.HiddenNeuronCount - lowest);
        }
        else
        {
            targetIsOutput = true;
            targetId = outputIds[random.Next(outputIds.Count)];
        }

        bool alreadyThere = genome.Connections.Any(connection =>
            connection.SourceIsHidden == sourceIsHidden && connection.SourceId == sourceId && connection.TargetIsOutput == targetIsOutput && connection.TargetId == targetId);
        if (alreadyThere)
            return;
        genome.Connections.Add(new EvolutionConnectionGene
        {
            SourceIsHidden = sourceIsHidden,
            SourceId = sourceId,
            TargetIsOutput = targetIsOutput,
            TargetId = targetId,
            Weight = Gaussian(),
        });
    }

    void RemoveConnection(EvolutionGenome genome)
    {
        if (genome.Connections.Count > 0)
            genome.Connections.RemoveAt(random.Next(genome.Connections.Count));
    }

    void AddHiddenNeuron(EvolutionGenome genome)
    {
        bool hasBrain = genome.Body.Any(gene => gene.DotType == EvolutionDotType.Brain);
        if (!hasBrain || genome.HiddenNeuronCount >= MaximumHiddenNeuronCount)
            return;
        int newHiddenId = genome.HiddenNeuronCount++;
        List<int> inputIds = ListNeuronIds(genome, isInput: true);
        List<int> outputIds = ListNeuronIds(genome, isInput: false);
        if (inputIds.Count > 0)
            genome.Connections.Add(new EvolutionConnectionGene { SourceId = inputIds[random.Next(inputIds.Count)], TargetId = newHiddenId, Weight = Gaussian() });
        if (outputIds.Count > 0)
            genome.Connections.Add(new EvolutionConnectionGene { SourceIsHidden = true, SourceId = newHiddenId, TargetIsOutput = true, TargetId = outputIds[random.Next(outputIds.Count)], Weight = Gaussian() });
    }

    void RemoveHiddenNeuron(EvolutionGenome genome)
    {
        if (genome.HiddenNeuronCount == 0)
            return;
        int removedId = --genome.HiddenNeuronCount;
        genome.Connections.RemoveAll(connection =>
            (connection.SourceIsHidden && connection.SourceId == removedId) || (!connection.TargetIsOutput && connection.TargetId == removedId));
    }

    void AddBodyNode(EvolutionGenome genome)
    {
        if (genome.Body.Count >= rules.MaximumDotsPerGenome)
            return;
        genome.Body.Add(new EvolutionBodyGene
        {
            DotType = RandomBuildingBlock(),
            ParentIndex = random.Next(genome.Body.Count),
            Angle = (float)(random.NextDouble() * 2 * Math.PI - Math.PI),
        });
    }

    void TurnBodyNode(EvolutionGenome genome)
    {
        if (genome.Body.Count < 2)
            return;
        EvolutionBodyGene gene = genome.Body[1 + random.Next(genome.Body.Count - 1)];
        gene.Angle = EvolutionGenomeComparer.WrapAngle(gene.Angle + Gaussian() * 0.5f);
    }

    void ChangeBodyNodeType(EvolutionGenome genome)
    {
        int nodeIndex = PickChildlessNode(genome);
        if (nodeIndex > 0)
            genome.Body[nodeIndex].DotType = RandomBuildingBlock();
    }

    void RemoveBodyNode(EvolutionGenome genome)
    {
        int removedIndex = PickChildlessNode(genome);
        if (removedIndex <= 0)
            return;
        genome.Body.RemoveAt(removedIndex);
        foreach (EvolutionBodyGene gene in genome.Body)
            if (gene.ParentIndex > removedIndex)
                gene.ParentIndex--;

        // Neuron ids carry the node index: drop the connections of the removed dot, shift the ones of later dots.
        genome.Connections.RemoveAll(connection =>
            (!connection.SourceIsHidden && NodeOf(connection.SourceId) == removedIndex) || (connection.TargetIsOutput && NodeOf(connection.TargetId) == removedIndex));
        foreach (EvolutionConnectionGene connection in genome.Connections)
        {
            if (!connection.SourceIsHidden && NodeOf(connection.SourceId) > removedIndex)
                connection.SourceId -= EvolutionGenome.ChannelsPerNode;
            if (connection.TargetIsOutput && NodeOf(connection.TargetId) > removedIndex)
                connection.TargetId -= EvolutionGenome.ChannelsPerNode;
        }
    }

    void ChangeLifeSetting(EvolutionGenome genome)
    {
        switch (random.Next(5))
        {
            case 0:
                genome.ReproductionFraction = Math.Clamp(genome.ReproductionFraction + Gaussian() * 0.05f, EvolutionGenomeLimits.MinimumReproductionFraction, EvolutionGenomeLimits.MaximumReproductionFraction);
                break;
            case 1:
                genome.ReproductionCooldownSeconds = Math.Clamp(genome.ReproductionCooldownSeconds * (1 + Gaussian() * 0.15f),
                    rules.MinimumReproductionCooldownSeconds, rules.MaximumReproductionCooldownSeconds);
                break;
            case 2:
                genome.OffspringEnergy = Math.Clamp(genome.OffspringEnergy + Gaussian() * 0.25f, EvolutionGenomeLimits.MinimumOffspringEnergy, EvolutionGenomeLimits.MaximumOffspringEnergy);
                break;
            case 3:
                genome.DispersalDistance = Math.Clamp(genome.DispersalDistance + Gaussian() * 2f, EvolutionGenomeLimits.MinimumDispersalDistance, EvolutionGenomeLimits.MaximumDispersalDistance);
                break;
            default:
                genome.MutationChance = Math.Clamp(genome.MutationChance + Gaussian() * 0.05f, EvolutionGenomeLimits.MinimumMutationChance, EvolutionGenomeLimits.MaximumMutationChance);
                break;
        }
    }

    static int NodeOf(int neuronId) => neuronId / EvolutionGenome.ChannelsPerNode;

    int PickChildlessNode(EvolutionGenome genome)
    {
        var parentIndices = new HashSet<int>(genome.Body.Select(gene => gene.ParentIndex));
        var candidates = Enumerable.Range(1, Math.Max(0, genome.Body.Count - 1)).Where(nodeIndex => !parentIndices.Contains(nodeIndex)).ToList();
        return candidates.Count == 0 ? -1 : candidates[random.Next(candidates.Count)];
    }

    EvolutionDotType RandomBuildingBlock()
    {
        EvolutionDotType[] blocks =
        {
            EvolutionDotType.Mouth, EvolutionDotType.EnergyStorage, EvolutionDotType.Brain, EvolutionDotType.Motor, EvolutionDotType.Radar,
            EvolutionDotType.TouchSensor, EvolutionDotType.Armor, EvolutionDotType.Motion, EvolutionDotType.Leaf, EvolutionDotType.Wood,
        };
        return blocks[random.Next(blocks.Length)];
    }

    List<int> ListNeuronIds(EvolutionGenome genome, bool isInput)
    {
        var neuronIds = new List<int>();
        for (int nodeIndex = 0; nodeIndex < genome.Body.Count; nodeIndex++)
        {
            EvolutionDotType dotType = genome.Body[nodeIndex].DotType;
            int channelCount = isInput ? EvolutionChannels.InputChannelCount(dotType, rules) : EvolutionChannels.OutputChannelCount(dotType);
            for (int channel = 0; channel < channelCount; channel++)
                neuronIds.Add(EvolutionGenome.NeuronId(nodeIndex, channel));
        }
        return neuronIds;
    }

    float Gaussian()
    {
        double first = 1 - random.NextDouble();
        double second = random.NextDouble();
        return (float)(Math.Sqrt(-2 * Math.Log(first)) * Math.Cos(2 * Math.PI * second));
    }
}
