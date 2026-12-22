using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    /// <summary>
    /// Energy goes into the organism's pool. What does not fit waits as overflow: a storage dot turns it into fat around itself.
    /// An organism without a storage dot simply loses it.
    /// </summary>
    void AddEnergy(EvolutionOrganism organism, float amount)
    {
        organism.Energy += amount;
        if (organism.Energy <= organism.EnergyCapacity)
            return;
        organism.PendingOverflow = Math.Min(organism.PendingOverflow + organism.Energy - organism.EnergyCapacity, rules.FatEnergy * 2);
        organism.Energy = organism.EnergyCapacity;
    }

    void LiveAndGrow(float deltaSeconds)
    {
        int organismCount = organisms.Count; // children born in this pass start living next tick
        for (int organismIndex = 0; organismIndex < organismCount; organismIndex++)
        {
            EvolutionOrganism organism = organisms[organismIndex];
            if (!organism.IsAlive || organism.Core.IsDestroyed)
                continue;

            RecountBody(organism);
            PayUpkeep(organism, deltaSeconds);
            if (!organism.IsAlive)
                continue;

            organism.AgeSeconds += deltaSeconds;
            if (rules.MaximumAgeSeconds > 0 && organism.AgeSeconds > rules.MaximumAgeSeconds)
            {
                deathsByAge++;
                KillOrganism(organism);
                continue;
            }

            HealDots(organism);
            TurnUnlitLeavesIntoWood(organism, deltaSeconds);
            TickTimers(organism, deltaSeconds);
            ConsumeFatWhenHungry(organism);
            RegrowOneMissingDot(organism);
            TryReproduce(organism);
            TryGrowNewLeaf(organism);
            TryMakeFat(organism);
        }

        DecayLooseDots(deltaSeconds);
    }

    void TickTimers(EvolutionOrganism organism, float deltaSeconds)
    {
        organism.RegrowTimer -= deltaSeconds;
        organism.ReproductionCooldownSeconds -= deltaSeconds;
        organism.LeafGrowthTimer -= deltaSeconds;
        organism.FatCreateTimer -= deltaSeconds;
    }

    /// <summary>The pool capacity and the number of live dots, from what the body really has now.</summary>
    void RecountBody(EvolutionOrganism organism)
    {
        int liveCount = 0;
        float capacity = rules.CoreEnergyCapacity;
        foreach (EvolutionDot? dot in organism.Slots)
        {
            if (dot is null || dot.IsDestroyed)
                continue;
            liveCount++;
            if (dot.DotType == EvolutionDotType.EnergyStorage)
                capacity += rules.EnergyStorageCapacity;
        }
        foreach (EvolutionDot extra in organism.ExtraDots)
            if (!extra.IsDestroyed)
                liveCount++;
        organism.LiveDotCount = liveCount;
        organism.EnergyCapacity = capacity;
        organism.Energy = Math.Min(organism.Energy, capacity);
    }

    /// <summary>
    /// Being alive costs energy: every dot a little, brain dots, their neurons and connections, radar and touch dots more.
    /// An empty pool for too long kills the organism.
    /// </summary>
    void PayUpkeep(EvolutionOrganism organism, float deltaSeconds)
    {
        float perSecond = organism.LiveDotCount * rules.BasalEnergyPerDotPerSecond;
        foreach (EvolutionDot? dot in organism.Slots)
        {
            if (dot is null)
                continue;
            switch (dot.DotType)
            {
                case EvolutionDotType.Brain:
                    perSecond += rules.BrainEnergyPerDotPerSecond
                        + organism.Brain.HiddenCount * rules.BrainEnergyPerNeuronPerSecond / Math.Max(1, CountBrainDots(organism))
                        + organism.Brain.ConnectionCount * rules.BrainEnergyPerConnectionPerSecond / Math.Max(1, CountBrainDots(organism));
                    break;
                case EvolutionDotType.Radar:
                    perSecond += rules.RadarEnergyPerSecond;
                    break;
                case EvolutionDotType.TouchSensor:
                    perSecond += rules.TouchEnergyPerSecond;
                    break;
            }
        }

        organism.Energy -= perSecond * deltaSeconds;
        if (organism.Energy > 0)
        {
            organism.StarvingSeconds = Math.Max(0, organism.StarvingSeconds - deltaSeconds * 2);
            return;
        }

        organism.Energy = 0;
        organism.StarvingSeconds += deltaSeconds;
        if (organism.StarvingSeconds >= rules.StarvationSecondsBeforeDeath)
        {
            deathsByStarvation++;
            KillOrganism(organism);
        }
    }

    static int CountBrainDots(EvolutionOrganism organism)
    {
        int count = 0;
        foreach (EvolutionDot? dot in organism.Slots)
            if (dot is { DotType: EvolutionDotType.Brain })
                count++;
        return count;
    }

    /// <summary>A damaged dot heals one health point after its own cool-down without new damage; armor takes much longer than the rest.</summary>
    void HealDots(EvolutionOrganism organism)
    {
        foreach (EvolutionDot? dot in organism.Slots)
            HealDot(dot);
        foreach (EvolutionDot extra in organism.ExtraDots)
            HealDot(extra);
    }

    void HealDot(EvolutionDot? dot)
    {
        if (dot is null || dot.IsDestroyed || dot.Health >= dot.MaximumHealth)
            return;
        if (seconds - dot.LastDamageSeconds < rules.For(dot.DotType).HealCooldownSeconds)
            return;
        dot.Health = Math.Min(dot.MaximumHealth, dot.Health + 1);
        dot.LastDamageSeconds = seconds;
    }

    /// <summary>A leaf that no photon has touched for a while hardens into wood (health 2, rigid bonds).</summary>
    void TurnUnlitLeavesIntoWood(EvolutionOrganism organism, float deltaSeconds)
    {
        foreach (EvolutionDot? dot in organism.Slots)
            TurnIntoWoodWhenUnlit(dot, deltaSeconds);
        foreach (EvolutionDot extra in organism.ExtraDots)
            TurnIntoWoodWhenUnlit(extra, deltaSeconds);
    }

    void TurnIntoWoodWhenUnlit(EvolutionDot? dot, float deltaSeconds)
    {
        if (dot is not { DotType: EvolutionDotType.Leaf, IsDestroyed: false })
            return;
        dot.SecondsSinceLit += deltaSeconds;
        if (dot.SecondsSinceLit < rules.UnlitSecondsBeforeWood)
            return;
        dot.DotType = EvolutionDotType.Wood;
        ApplyTypeRules(dot, rules.For(EvolutionDotType.Wood));
        dot.Health = dot.MaximumHealth;
    }

    /// <summary>Fat is the organism's reserve: when the pool runs low the newest fat dot is burnt for its energy.</summary>
    void ConsumeFatWhenHungry(EvolutionOrganism organism)
    {
        if (organism.Energy >= organism.EnergyCapacity * rules.FatConsumeBelowFraction)
            return;
        for (int extraIndex = organism.ExtraDots.Count - 1; extraIndex >= 0; extraIndex--)
        {
            EvolutionDot extra = organism.ExtraDots[extraIndex];
            if (extra.DotType != EvolutionDotType.Fat || extra.IsDestroyed)
                continue;
            extra.IsDestroyed = true;
            AddEnergy(organism, rules.FatEnergy);
            return;
        }
    }

    /// <summary>
    /// The core rebuilds, in body-plan order, the first dot that is missing and whose parent exists, when it can pay for it.
    /// A newborn is a single core, so growing up is the same thing as healing.
    /// </summary>
    void RegrowOneMissingDot(EvolutionOrganism organism)
    {
        if (organism.RegrowTimer > 0 || dots.Count >= rules.MaximumDotCount)
            return;

        for (int nodeIndex = 1; nodeIndex < organism.Slots.Length; nodeIndex++)
        {
            if (organism.Slots[nodeIndex] is { IsDestroyed: false })
                continue;
            EvolutionDot? parent = organism.Slots[organism.Genome.Body[nodeIndex].ParentIndex];
            if (parent is null || parent.IsDestroyed)
                continue;

            float cost = rules.For(organism.Genome.Body[nodeIndex].DotType).BuildCost;
            if (organism.Energy < cost)
                return; // wait until it can be paid; cheaper dots further on do not jump the queue
            organism.Energy -= cost;
            organism.RegrowTimer = rules.RegrowIntervalSeconds;
            GrowSlot(organism, nodeIndex);
            RecountBody(organism);
            return;
        }
    }

    bool IsBodyComplete(EvolutionOrganism organism)
    {
        foreach (EvolutionDot? dot in organism.Slots)
            if (dot is null || dot.IsDestroyed)
                return false;
        return true;
    }

    /// <summary>
    /// With nothing to restore, enough energy and the cool-down over, the core makes a copy of itself: exact, or slightly mutated
    /// (the genome's own mutation chance decides). The offspring is a bare core with the energy it was given and grows its own body.
    /// </summary>
    void TryReproduce(EvolutionOrganism organism)
    {
        EvolutionGenome genome = organism.Genome;
        if (organism.ReproductionCooldownSeconds > 0 || !IsBodyComplete(organism))
            return;
        if (organisms.Count >= rules.MaximumOrganismCount || dots.Count >= rules.MaximumDotCount - 2)
            return;
        float neededEnergy = Math.Max(genome.ReproductionFraction * organism.EnergyCapacity, genome.OffspringEnergy);
        if (organism.Energy < neededEnergy || neededEnergy > organism.EnergyCapacity)
            return;

        organism.Energy -= genome.OffspringEnergy;
        organism.ReproductionCooldownSeconds = genome.ReproductionCooldownSeconds * (0.9f + 0.2f * (float)random.NextDouble());
        organism.Children++;

        EvolutionGenome offspringGenome = mutator.CreateOffspringGenome(genome);
        if (EvolutionGenomeComparer.Distance(offspringGenome, genome) > 0)
            mutatedBirthCount++;

        double direction = random.NextDouble() * 2 * Math.PI;
        float distance = genome.DispersalDistance * (0.6f + 0.4f * (float)random.NextDouble());
        float childX = Math.Clamp(organism.Core.PositionX + (float)Math.Cos(direction) * distance, 2, rules.WorldWidth - 2);
        float childY = Math.Clamp(organism.Core.PositionY + (float)Math.Sin(direction) * distance, 2, rules.WorldHeight - 2);
        EvolutionOrganism child = SpawnOrganism(offspringGenome, childX, childY, fullyGrown: false, organism.Generation + 1, organism.Id, organism.SpeciesId, genome.OffspringEnergy);
        child.ReproductionCooldownSeconds = offspringGenome.ReproductionCooldownSeconds;
        birthCount++;
    }

    /// <summary>
    /// A lit leaf of an organism whose pool is nearly full grows another leaf beside itself (energy has nowhere else to go).
    /// The new leaf is an extra dot, not part of the genome.
    /// </summary>
    void TryGrowNewLeaf(EvolutionOrganism organism)
    {
        float leafCost = rules.For(EvolutionDotType.Leaf).BuildCost;
        if (organism.LeafGrowthTimer > 0 || organism.ExtraDots.Count >= rules.MaximumExtraDotsPerOrganism || dots.Count >= rules.MaximumDotCount)
            return;
        if (organism.Energy < organism.EnergyCapacity * rules.LeafGrowthFullnessFraction || organism.Energy < leafCost)
            return;

        EvolutionDot? host = PickLitLeaf(organism);
        if (host is null)
            return;

        organism.LeafGrowthTimer = rules.LeafGrowthCooldownSeconds;
        float leafRadius = rules.For(EvolutionDotType.Leaf).Radius;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            float direction = (float)(random.NextDouble() * 2 * Math.PI);
            float distance = (host.Radius + leafRadius) * 1.05f;
            float leafX = host.PositionX + MathF.Cos(direction) * distance;
            float leafY = host.PositionY + MathF.Sin(direction) * distance;
            if (!IsSpaceFree(leafX, leafY, leafRadius))
                continue;

            organism.Energy -= leafCost;
            EvolutionDot leaf = CreateDot(organism, EvolutionDotType.Leaf, leafX, leafY, direction, host, -1, EvolutionGenomeComparer.WrapAngle(direction - host.Angle));
            leaf.SecondsSinceLit = 0;
            organism.ExtraDots.Add(leaf);
            return;
        }
    }

    EvolutionDot? PickLitLeaf(EvolutionOrganism organism)
    {
        EvolutionDot? chosen = null;
        int seen = 0;
        void Consider(EvolutionDot? dot)
        {
            if (dot is not { DotType: EvolutionDotType.Leaf, IsDestroyed: false } || dot.SecondsSinceLit > 5)
                return;
            seen++;
            if (random.Next(seen) == 0)
                chosen = dot;
        }
        foreach (EvolutionDot? dot in organism.Slots)
            Consider(dot);
        foreach (EvolutionDot extra in organism.ExtraDots)
            Consider(extra);
        return chosen;
    }

    /// <summary>
    /// A full pool with a storage dot makes fat: a dot of stored energy beside the storage dot. If there is no room it is stacked in a chain
    /// on the fat that is already there. Fat is food for anybody and is burnt by its owner when energy runs low.
    /// </summary>
    void TryMakeFat(EvolutionOrganism organism)
    {
        if (organism.PendingOverflow < rules.FatEnergy || organism.FatCreateTimer > 0)
            return;
        if (organism.ExtraDots.Count >= rules.MaximumExtraDotsPerOrganism || dots.Count >= rules.MaximumDotCount)
            return;

        var storageDots = new List<EvolutionDot>();
        foreach (EvolutionDot? dot in organism.Slots)
            if (dot is { DotType: EvolutionDotType.EnergyStorage, IsDestroyed: false })
                storageDots.Add(dot);
        if (storageDots.Count == 0)
            return;

        organism.FatCreateTimer = rules.FatCreateCooldownSeconds;
        EvolutionDot storage = storageDots[random.Next(storageDots.Count)];
        if (TryPlaceFatAround(organism, storage))
            return;
        for (int extraIndex = organism.ExtraDots.Count - 1; extraIndex >= 0; extraIndex--)
        {
            EvolutionDot chainEnd = organism.ExtraDots[extraIndex];
            if (chainEnd.DotType == EvolutionDotType.Fat && !chainEnd.IsDestroyed && TryPlaceFatAround(organism, chainEnd))
                return;
        }
    }

    bool TryPlaceFatAround(EvolutionOrganism organism, EvolutionDot host)
    {
        float fatRadius = rules.For(EvolutionDotType.Fat).Radius;
        float firstDirection = (float)(random.NextDouble() * 2 * Math.PI);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float direction = firstDirection + attempt * MathF.PI / 4;
            float distance = (host.Radius + fatRadius) * 1.05f;
            float fatX = host.PositionX + MathF.Cos(direction) * distance;
            float fatY = host.PositionY + MathF.Sin(direction) * distance;
            if (!IsSpaceFree(fatX, fatY, fatRadius))
                continue;

            EvolutionDot fat = CreateDot(organism, EvolutionDotType.Fat, fatX, fatY, direction, host, -1, EvolutionGenomeComparer.WrapAngle(direction - host.Angle));
            organism.ExtraDots.Add(fat);
            organism.PendingOverflow -= rules.FatEnergy;
            return true;
        }
        return false;
    }

    /// <summary>Loose dots (fat, what is left of the dead) fade away after a while, and as they go they give off a few photons (see <see cref="EvolutionRules.DecayPhotonsMinimum"/>).</summary>
    void DecayLooseDots(float deltaSeconds)
    {
        foreach (EvolutionDot dot in dots)
        {
            if (dot.Organism is not null || dot.IsDestroyed)
                continue;
            dot.DecaySecondsLeft -= deltaSeconds;
            if (dot.DecaySecondsLeft > 0)
                continue;
            dot.IsDestroyed = true;
            ReleasePhotonsFromDecay(dot);
        }
    }

    // ---------------------------------------------------------------- death

    /// <summary>Takes destroyed dots out of the world and their organisms. A destroyed core kills its organism.</summary>
    void RemoveDestroyedDots()
    {
        bool anyDestroyed = false;
        foreach (EvolutionDot dot in dots)
        {
            if (!dot.IsDestroyed)
                continue;
            anyDestroyed = true;
            if (dot.Organism is not { IsAlive: true } organism)
                continue;

            if (dot.NodeIndex >= 0 && organism.Slots[dot.NodeIndex] == dot)
                organism.Slots[dot.NodeIndex] = null;
            if (dot == organism.Core)
            {
                deathsByEating++;
                KillOrganism(organism);
            }
        }

        if (anyDestroyed)
        {
            foreach (EvolutionOrganism organism in organisms)
                if (organism.IsAlive)
                    ReleaseOrphanedExtras(organism);
            dots.RemoveAll(dot => dot.IsDestroyed);
        }
        organisms.RemoveAll(organism => !organism.IsAlive);
    }

    /// <summary>Fat or a leaf whose host was destroyed no longer belongs to the body: it becomes loose food.</summary>
    void ReleaseOrphanedExtras(EvolutionOrganism organism)
    {
        for (int extraIndex = organism.ExtraDots.Count - 1; extraIndex >= 0; extraIndex--)
        {
            EvolutionDot extra = organism.ExtraDots[extraIndex];
            if (extra.IsDestroyed)
            {
                organism.ExtraDots.RemoveAt(extraIndex);
            }
            else if (extra.Parent is null || extra.Parent.IsDestroyed)
            {
                organism.ExtraDots.RemoveAt(extraIndex);
                BecomeLooseFood(extra);
            }
        }
    }

    /// <summary>The organism is gone; every dot it still has is left behind as loose food that fades.</summary>
    void KillOrganism(EvolutionOrganism organism)
    {
        if (!organism.IsAlive)
            return;
        organism.IsAlive = false;
        LeaveSpecies(organism);
        foreach (EvolutionDot? dot in organism.Slots)
            if (dot is { IsDestroyed: false })
                BecomeLooseFood(dot);
        foreach (EvolutionDot extra in organism.ExtraDots)
            if (!extra.IsDestroyed)
                BecomeLooseFood(extra);
        organism.ExtraDots.Clear();
    }

    void BecomeLooseFood(EvolutionDot dot)
    {
        dot.Organism = null;
        dot.Parent = null;
        dot.NodeIndex = -1;
        dot.DecaySecondsLeft = rules.CorpseDecaySeconds * (0.7f + 0.6f * (float)random.NextDouble());
        if (dot.DotType != EvolutionDotType.Fat)
            dot.NutritionValue *= rules.CorpseNutritionFraction;
        dot.ThrustX = dot.ThrustY = dot.TorqueCommand = 0;
        dot.AppliedThrustX = dot.AppliedThrustY = dot.AppliedTorque = 0;
    }
}
