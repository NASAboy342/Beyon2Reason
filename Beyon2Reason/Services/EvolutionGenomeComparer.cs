using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>How different two genomes are. Under <see cref="EvolutionRules.SameKindDistance"/> they are the same kind.</summary>
public static class EvolutionGenomeComparer
{
    public static float Distance(EvolutionGenome first, EvolutionGenome second)
    {
        float distance = 0;

        int nodeCount = Math.Max(first.Body.Count, second.Body.Count);
        for (int nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
        {
            if (nodeIndex >= first.Body.Count || nodeIndex >= second.Body.Count)
            {
                distance += 1; // a dot the other body does not have
                continue;
            }

            EvolutionBodyGene firstGene = first.Body[nodeIndex];
            EvolutionBodyGene secondGene = second.Body[nodeIndex];
            if (firstGene.DotType != secondGene.DotType)
                distance += 1;
            if (firstGene.ParentIndex != secondGene.ParentIndex)
                distance += 0.5f;
            distance += 0.5f * MathF.Abs(WrapAngle(firstGene.Angle - secondGene.Angle)) / MathF.PI;
        }

        distance += 0.3f * MathF.Abs(first.HiddenNeuronCount - second.HiddenNeuronCount);
        distance += BrainDistance(first, second);

        distance += MathF.Abs(first.ReproductionCooldownSeconds - second.ReproductionCooldownSeconds) / Math.Max(first.ReproductionCooldownSeconds, second.ReproductionCooldownSeconds);
        distance += MathF.Abs(first.ReproductionFraction - second.ReproductionFraction);
        distance += MathF.Abs(first.OffspringEnergy - second.OffspringEnergy) / 4;
        return distance;
    }

    static float BrainDistance(EvolutionGenome first, EvolutionGenome second)
    {
        var secondByKey = new Dictionary<(bool, int, bool, int), float>();
        foreach (EvolutionConnectionGene connection in second.Connections)
            secondByKey[(connection.SourceIsHidden, connection.SourceId, connection.TargetIsOutput, connection.TargetId)] = connection.Weight;

        float distance = 0;
        int sharedCount = 0;
        foreach (EvolutionConnectionGene connection in first.Connections)
        {
            if (secondByKey.TryGetValue((connection.SourceIsHidden, connection.SourceId, connection.TargetIsOutput, connection.TargetId), out float otherWeight))
            {
                distance += 0.15f * MathF.Abs(connection.Weight - otherWeight);
                sharedCount++;
            }
            else
            {
                distance += 0.25f;
            }
        }
        distance += 0.25f * (second.Connections.Count - sharedCount);
        return distance;
    }

    public static float WrapAngle(float angle)
    {
        while (angle > MathF.PI) angle -= 2 * MathF.PI;
        while (angle < -MathF.PI) angle += 2 * MathF.PI;
        return angle;
    }
}
