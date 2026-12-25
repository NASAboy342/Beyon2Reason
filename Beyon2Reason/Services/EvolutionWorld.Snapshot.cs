using System.Buffers.Binary;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    public int FrameSizeInBytes()
    {
        int bondCount = CountBonds();
        return EvolutionSnapshotLayout.TotalSizeInBytes(dots.Count, bondCount, photonCount, entropySources.Count);
    }

    int CountBonds()
    {
        int bondCount = 0;
        foreach (EvolutionDot dot in dots)
            if (dot.Parent is { IsDestroyed: false })
                bondCount++;
        return bondCount;
    }

    /// <summary>Writes the frame into the buffer (at least <see cref="FrameSizeInBytes"/> long) and returns the number of bytes used.</summary>
    public int WriteFrame(byte[] buffer, uint lastTickMicroseconds, bool isPaused, uint speed, uint ticksPerSecond)
    {
        int bondCount = CountBonds();
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span[0..], EvolutionSnapshotLayout.Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)tickNumber);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)dots.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)bondCount);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], (uint)photonCount);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)entropySources.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], lastTickMicroseconds);
        BinaryPrimitives.WriteSingleLittleEndian(span[28..], rules.WorldWidth);
        BinaryPrimitives.WriteSingleLittleEndian(span[32..], rules.WorldHeight);
        BinaryPrimitives.WriteUInt32LittleEndian(span[36..], ticksPerSecond);
        BinaryPrimitives.WriteUInt32LittleEndian(span[40..], isPaused ? EvolutionSnapshotLayout.PausedFlag : 0);
        BinaryPrimitives.WriteUInt32LittleEndian(span[44..], speed);

        int offset = EvolutionSnapshotLayout.HeaderSizeInBytes;
        for (int dotIndex = 0; dotIndex < dots.Count; dotIndex++)
        {
            EvolutionDot dot = dots[dotIndex];
            dot.SnapshotIndex = dotIndex;
            int healthSteps = dot.Health <= 0 ? 0 : (int)MathF.Ceiling(dot.Health / dot.MaximumHealth * 7);
            uint meta = EvolutionSnapshotLayout.BuildMeta((int)dot.DotType, healthSteps, dot.Organism is null, dot.Organism?.SpeciesId ?? 0);
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], dot.PositionX);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 4)..], dot.PositionY);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 8)..], dot.Angle);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 12)..], meta);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 16)..], dot.Organism is null ? EvolutionSnapshotLayout.NoOrganism : (uint)dot.Organism.Id);
            offset += EvolutionSnapshotLayout.DotSizeInBytes;
        }

        foreach (EvolutionDot dot in dots)
        {
            if (dot.Parent is not { IsDestroyed: false } parent)
                continue;
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)dot.SnapshotIndex);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], (uint)parent.SnapshotIndex);
            offset += EvolutionSnapshotLayout.BondSizeInBytes;
        }

        for (int photonIndex = 0; photonIndex < photonCount; photonIndex++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], photonPositionX[photonIndex]);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 4)..], photonPositionY[photonIndex]);
            offset += EvolutionSnapshotLayout.PointSizeInBytes;
        }

        foreach (EvolutionEntropySource source in entropySources)
        {
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], source.PositionX);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 4)..], source.PositionY);
            offset += EvolutionSnapshotLayout.PointSizeInBytes;
        }
        return offset;
    }

    public static string CamelCaseName(EvolutionDotType dotType)
    {
        string name = dotType.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public EvolutionStatistics GetStatistics()
    {
        var statistics = new EvolutionStatistics
        {
            Tick = tickNumber,
            Seconds = seconds,
            Organisms = organisms.Count,
            Species = speciesPopulation.Count,
            Dots = dots.Count,
            Photons = photonCount,
            EntropySources = entropySources.Count,
            Births = birthCount,
            MutatedBirths = mutatedBirthCount,
            DeathsByEating = deathsByEating,
            DeathsByStarvation = deathsByStarvation,
            DeathsByAge = deathsByAge,
        };

        foreach (EvolutionDotType dotType in Enum.GetValues<EvolutionDotType>())
        {
            statistics.DotsByType[CamelCaseName(dotType)] = 0;
            statistics.OrganismsWith[CamelCaseName(dotType)] = 0;
        }
        foreach (EvolutionDot dot in dots)
            statistics.DotsByType[CamelCaseName(dot.DotType)]++;

        var summaries = new Dictionary<int, EvolutionSpeciesSummary>();
        float energyFractionSum = 0;
        foreach (EvolutionOrganism organism in organisms)
        {
            statistics.MaximumGeneration = Math.Max(statistics.MaximumGeneration, organism.Generation);
            energyFractionSum += organism.Energy / organism.EnergyCapacity;

            var typesPresent = new HashSet<EvolutionDotType>();
            foreach (EvolutionDot? dot in organism.Slots)
                if (dot is not null)
                    typesPresent.Add(dot.DotType);
            foreach (EvolutionDotType dotType in typesPresent)
                statistics.OrganismsWith[CamelCaseName(dotType)]++;

            if (!summaries.TryGetValue(organism.SpeciesId, out EvolutionSpeciesSummary? summary))
            {
                summary = new EvolutionSpeciesSummary { SpeciesId = organism.SpeciesId, DotsPerOrganism = organism.Genome.Body.Count };
                foreach (EvolutionBodyGene gene in organism.Genome.Body)
                {
                    string name = CamelCaseName(gene.DotType);
                    summary.Body[name] = summary.Body.GetValueOrDefault(name) + 1;
                }
                summaries[organism.SpeciesId] = summary;
            }
            summary.Population++;
            summary.MaximumGeneration = Math.Max(summary.MaximumGeneration, organism.Generation);
        }

        statistics.AverageEnergyFraction = organisms.Count == 0 ? 0 : energyFractionSum / organisms.Count;
        statistics.TopSpecies = summaries.Values.OrderByDescending(summary => summary.Population).ThenBy(summary => summary.SpeciesId).Take(8).ToList();
        return statistics;
    }

    /// <summary>A copy of a living organism's genome, or null when there is no such organism.</summary>
    public EvolutionOrganismGenome? CopyGenomeOf(int organismId)
    {
        EvolutionOrganism? organism = FindOrganism(organismId);
        if (organism is null || !organism.IsAlive)
            return null;
        return new EvolutionOrganismGenome { OrganismId = organism.Id, SpeciesId = organism.SpeciesId, Genome = organism.Genome.Clone() };
    }

    public EvolutionOrganismDetail DescribeOrganism(int organismId)
    {
        EvolutionOrganism? organism = FindOrganism(organismId);
        if (organism is null)
            return new EvolutionOrganismDetail { Found = false, Id = organismId };

        var detail = new EvolutionOrganismDetail
        {
            Found = true,
            Id = organism.Id,
            SpeciesId = organism.SpeciesId,
            Generation = organism.Generation,
            ParentId = organism.ParentId,
            Children = organism.Children,
            AgeSeconds = organism.AgeSeconds,
            Energy = organism.Energy,
            EnergyCapacity = organism.EnergyCapacity,
            LiveDots = organism.LiveDotCount,
            MissingDots = organism.Slots.Count(dot => dot is null || dot.IsDestroyed),
            ExtraDots = organism.ExtraDots.Count,
            HasWorkingBrain = HasWorkingBrain(organism),
            InputNeurons = organism.Brain.InputCount,
            HiddenNeurons = organism.Brain.HiddenCount,
            OutputNeurons = organism.Brain.OutputCount,
            Connections = organism.Brain.ConnectionCount,
            ReproductionFraction = organism.Genome.ReproductionFraction,
            ReproductionCooldownSeconds = organism.Genome.ReproductionCooldownSeconds,
            OffspringEnergy = organism.Genome.OffspringEnergy,
            DispersalDistance = organism.Genome.DispersalDistance,
            MutationChance = organism.Genome.MutationChance,
            CoreX = organism.Core.PositionX,
            CoreY = organism.Core.PositionY,
            Activations = organism.Brain.GetActivations(),
        };
        foreach (EvolutionBodyGene gene in organism.Genome.Body)
        {
            string name = CamelCaseName(gene.DotType);
            detail.Body[name] = detail.Body.GetValueOrDefault(name) + 1;
        }
        return detail;
    }

    /// <summary>A number that is equal for two worlds that did exactly the same (tests of determinism).</summary>
    public ulong StateHash()
    {
        ulong hash = 14695981039346656037UL;
        void Mix(ulong value) { hash = (hash ^ value) * 1099511628211UL; }
        Mix((ulong)tickNumber);
        foreach (EvolutionDot dot in dots)
        {
            Mix(BitConverter.SingleToUInt32Bits(dot.PositionX));
            Mix(BitConverter.SingleToUInt32Bits(dot.PositionY));
            Mix((ulong)dot.DotType);
        }
        Mix((ulong)photonCount);
        foreach (EvolutionOrganism organism in organisms)
            Mix(BitConverter.SingleToUInt32Bits(organism.Energy));
        return hash;
    }
}
