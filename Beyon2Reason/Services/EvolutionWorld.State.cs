using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public partial class EvolutionWorld
{
    /// <summary>Copies the whole world into a plain object that can be written to a file.</summary>
    public EvolutionWorldState ExportState()
    {
        var state = new EvolutionWorldState
        {
            WorldWidth = rules.WorldWidth,
            WorldHeight = rules.WorldHeight,
            Tick = tickNumber,
            Seconds = seconds,
            NextDotId = nextDotId,
            NextOrganismId = nextOrganismId,
            NextSpeciesId = nextSpeciesId,
            BirthCount = birthCount,
            MutatedBirthCount = mutatedBirthCount,
            DeathsByEating = deathsByEating,
            DeathsByStarvation = deathsByStarvation,
            DeathsByAge = deathsByAge,
            ResumeSeed = random.Next(),
        };
        foreach (var (speciesId, representative) in speciesRepresentatives)
            state.SpeciesRepresentatives[speciesId] = representative.Clone();

        foreach (EvolutionDot dot in dots)
        {
            state.Dots.Add(new EvolutionDotState
            {
                Id = dot.Id,
                DotType = (int)dot.DotType,
                OrganismId = dot.Organism?.Id ?? 0,
                // A dot whose parent was destroyed keeps the stale pointer until the core regrows the parent; the bond is gone, so it is saved as none.
                ParentDotId = dot.Parent is { IsDestroyed: false } ? dot.Parent.Id : 0,
                NodeIndex = dot.NodeIndex,
                RestAngle = dot.RestAngle,
                PositionX = dot.PositionX,
                PositionY = dot.PositionY,
                VelocityX = dot.VelocityX,
                VelocityY = dot.VelocityY,
                Angle = dot.Angle,
                AngularVelocity = dot.AngularVelocity,
                Health = dot.Health,
                LastDamageSeconds = dot.LastDamageSeconds,
                BiteCooldown = dot.BiteCooldown,
                SecondsSinceLit = dot.SecondsSinceLit,
                RandomActionTimer = dot.RandomActionTimer,
                RandomThrustX = dot.RandomThrustX,
                RandomThrustY = dot.RandomThrustY,
                RandomTorque = dot.RandomTorque,
                ThrustX = dot.ThrustX,
                ThrustY = dot.ThrustY,
                TorqueCommand = dot.TorqueCommand,
                DecaySecondsLeft = dot.DecaySecondsLeft,
                NutritionValue = dot.NutritionValue,
            });
        }

        foreach (EvolutionOrganism organism in organisms)
        {
            state.Organisms.Add(new EvolutionOrganismState
            {
                Id = organism.Id,
                Genome = organism.Genome.Clone(),
                SpeciesId = organism.SpeciesId,
                Generation = organism.Generation,
                ParentId = organism.ParentId,
                CoreDotId = organism.Core.Id,
                SlotDotIds = organism.Slots.Select(slot => slot is { IsDestroyed: false } ? slot.Id : 0).ToList(),
                ExtraDotIds = organism.ExtraDots.Where(extra => !extra.IsDestroyed).Select(extra => extra.Id).ToList(),
                Energy = organism.Energy,
                AgeSeconds = organism.AgeSeconds,
                ReproductionCooldownSeconds = organism.ReproductionCooldownSeconds,
                RegrowTimer = organism.RegrowTimer,
                LeafGrowthTimer = organism.LeafGrowthTimer,
                FatCreateTimer = organism.FatCreateTimer,
                StarvingSeconds = organism.StarvingSeconds,
                PendingOverflow = organism.PendingOverflow,
                Children = organism.Children,
            });
        }

        for (int photonIndex = 0; photonIndex < photonCount; photonIndex++)
        {
            state.Photons.Add(photonPositionX[photonIndex]);
            state.Photons.Add(photonPositionY[photonIndex]);
            state.Photons.Add(photonVelocityX[photonIndex]);
            state.Photons.Add(photonVelocityY[photonIndex]);
        }
        foreach (EvolutionEntropySource source in entropySources)
        {
            state.EntropySources.Add(source.PositionX);
            state.EntropySources.Add(source.PositionY);
            state.EntropySources.Add(source.EmissionRemainder);
        }
        return state;
    }

    /// <summary>
    /// Replaces this world by a saved one. The state is checked first and the world is only touched when it is whole,
    /// so a damaged save leaves the running world as it was.
    /// </summary>
    /// <exception cref="InvalidOperationException">The state does not fit this world or refers to things that are not in it.</exception>
    public void RestoreState(EvolutionWorldState state)
    {
        ValidateState(state);

        dots.Clear();
        organisms.Clear();
        entropySources.Clear();
        speciesRepresentatives.Clear();
        speciesPopulation.Clear();

        tickNumber = state.Tick;
        seconds = state.Seconds;
        nextDotId = state.NextDotId;
        nextOrganismId = state.NextOrganismId;
        nextSpeciesId = state.NextSpeciesId;
        birthCount = state.BirthCount;
        mutatedBirthCount = state.MutatedBirthCount;
        deathsByEating = state.DeathsByEating;
        deathsByStarvation = state.DeathsByStarvation;
        deathsByAge = state.DeathsByAge;
        random = new Random(state.ResumeSeed);
        foreach (var (speciesId, representative) in state.SpeciesRepresentatives)
            speciesRepresentatives[speciesId] = representative.Clone();

        var organismsById = new Dictionary<int, EvolutionOrganism>();
        foreach (EvolutionOrganismState organismState in state.Organisms)
        {
            var organism = new EvolutionOrganism
            {
                Id = organismState.Id,
                Genome = organismState.Genome,
                SpeciesId = organismState.SpeciesId,
                Generation = organismState.Generation,
                ParentId = organismState.ParentId,
                Slots = new EvolutionDot?[organismState.Genome.Body.Count],
                Energy = organismState.Energy,
                AgeSeconds = organismState.AgeSeconds,
                ReproductionCooldownSeconds = organismState.ReproductionCooldownSeconds,
                RegrowTimer = organismState.RegrowTimer,
                LeafGrowthTimer = organismState.LeafGrowthTimer,
                FatCreateTimer = organismState.FatCreateTimer,
                StarvingSeconds = organismState.StarvingSeconds,
                PendingOverflow = organismState.PendingOverflow,
                Children = organismState.Children,
            };
            organism.Brain = new EvolutionBrain(organism.Genome, rules);
            organismsById[organism.Id] = organism;
            organisms.Add(organism);
            speciesPopulation[organism.SpeciesId] = speciesPopulation.GetValueOrDefault(organism.SpeciesId) + 1;
        }

        var dotsById = new Dictionary<int, EvolutionDot>();
        foreach (EvolutionDotState dotState in state.Dots)
        {
            var dotType = (EvolutionDotType)dotState.DotType;
            var dot = new EvolutionDot
            {
                Id = dotState.Id,
                DotType = dotType,
                Organism = dotState.OrganismId == 0 ? null : organismsById[dotState.OrganismId],
                NodeIndex = dotState.NodeIndex,
                RestAngle = dotState.RestAngle,
                PositionX = dotState.PositionX,
                PositionY = dotState.PositionY,
                VelocityX = dotState.VelocityX,
                VelocityY = dotState.VelocityY,
                Angle = dotState.Angle,
                AngularVelocity = dotState.AngularVelocity,
                LastDamageSeconds = dotState.LastDamageSeconds,
                BiteCooldown = dotState.BiteCooldown,
                SecondsSinceLit = dotState.SecondsSinceLit,
                RandomActionTimer = dotState.RandomActionTimer,
                RandomThrustX = dotState.RandomThrustX,
                RandomThrustY = dotState.RandomThrustY,
                RandomTorque = dotState.RandomTorque,
                ThrustX = dotState.ThrustX,
                ThrustY = dotState.ThrustY,
                TorqueCommand = dotState.TorqueCommand,
                DecaySecondsLeft = dotState.DecaySecondsLeft,
            };
            ApplyTypeRules(dot, rules.For(dotType));
            dot.Health = Math.Clamp(dotState.Health, 0.0001f, dot.MaximumHealth);
            dot.NutritionValue = dotState.NutritionValue; // a corpse is worth less than a living dot
            dotsById[dot.Id] = dot;
            dots.Add(dot);
        }
        foreach (EvolutionDotState dotState in state.Dots)
            if (dotState.ParentDotId != 0 && dotsById.TryGetValue(dotState.ParentDotId, out EvolutionDot? parent))
                dotsById[dotState.Id].Parent = parent; // a parent that is not saved (older saves kept pointers to destroyed dots) means no bond

        foreach (EvolutionOrganismState organismState in state.Organisms)
        {
            EvolutionOrganism organism = organismsById[organismState.Id];
            organism.Core = dotsById[organismState.CoreDotId];
            for (int nodeIndex = 0; nodeIndex < organismState.SlotDotIds.Count; nodeIndex++)
                organism.Slots[nodeIndex] = organismState.SlotDotIds[nodeIndex] == 0 ? null : dotsById[organismState.SlotDotIds[nodeIndex]];
            organism.ExtraDots = organismState.ExtraDotIds.Select(dotId => dotsById[dotId]).ToList();
            RecountBody(organism);
        }

        photonCount = state.Photons.Count / 4;
        for (int photonIndex = 0; photonIndex < photonCount; photonIndex++)
        {
            photonPositionX[photonIndex] = state.Photons[photonIndex * 4];
            photonPositionY[photonIndex] = state.Photons[photonIndex * 4 + 1];
            photonVelocityX[photonIndex] = state.Photons[photonIndex * 4 + 2];
            photonVelocityY[photonIndex] = state.Photons[photonIndex * 4 + 3];
            photonIsAbsorbed[photonIndex] = false;
        }
        for (int sourceIndex = 0; sourceIndex < state.EntropySources.Count / 3; sourceIndex++)
        {
            entropySources.Add(new EvolutionEntropySource
            {
                PositionX = state.EntropySources[sourceIndex * 3],
                PositionY = state.EntropySources[sourceIndex * 3 + 1],
                EmissionRemainder = state.EntropySources[sourceIndex * 3 + 2],
            });
        }
    }

    void ValidateState(EvolutionWorldState state)
    {
        void Require(bool condition, string problem)
        {
            if (!condition)
                throw new InvalidOperationException($"This save cannot be loaded: {problem}");
        }

        Require(state.WorldWidth == rules.WorldWidth && state.WorldHeight == rules.WorldHeight,
            $"it is a {state.WorldWidth} × {state.WorldHeight} world and this one is {rules.WorldWidth} × {rules.WorldHeight}.");
        Require(state.Dots.Count <= rules.MaximumDotCount && state.Organisms.Count <= rules.MaximumOrganismCount, "it holds more dots or organisms than the rules allow.");
        Require(state.Photons.Count % 4 == 0 && state.Photons.Count / 4 <= rules.MaximumPhotonCount, "its photons do not fit.");
        Require(state.EntropySources.Count % 3 == 0 && state.EntropySources.Count / 3 <= rules.MaximumEntropySourceCount, "its entropy sources do not fit.");

        var dotIds = new HashSet<int>();
        foreach (EvolutionDotState dot in state.Dots)
        {
            Require(Enum.IsDefined(typeof(EvolutionDotType), dot.DotType), $"dot {dot.Id} has an unknown type.");
            Require(dotIds.Add(dot.Id), $"dot {dot.Id} appears twice.");
            Require(float.IsFinite(dot.PositionX) && float.IsFinite(dot.PositionY), $"dot {dot.Id} has no position.");
        }
        var organismIds = new HashSet<int>(state.Organisms.Select(organism => organism.Id));
        Require(organismIds.Count == state.Organisms.Count, "an organism appears twice.");
        foreach (EvolutionDotState dot in state.Dots)
        {
            Require(dot.OrganismId == 0 || organismIds.Contains(dot.OrganismId), $"dot {dot.Id} belongs to an organism that is not saved.");
        }
        foreach (EvolutionOrganismState organism in state.Organisms)
        {
            Require(organism.Genome.Body.Count > 0 && organism.Genome.Body[0].DotType == EvolutionDotType.Core, $"organism {organism.Id} has no core in its genome.");
            Require(organism.SlotDotIds.Count == organism.Genome.Body.Count, $"organism {organism.Id} has a body that does not match its genome.");
            Require(dotIds.Contains(organism.CoreDotId), $"organism {organism.Id} has no core dot.");
            Require(organism.SlotDotIds.All(dotId => dotId == 0 || dotIds.Contains(dotId)) && organism.ExtraDotIds.All(dotIds.Contains), $"organism {organism.Id} refers to dots that are not saved.");
            Require(organism.Energy >= 0 && float.IsFinite(organism.Energy), $"organism {organism.Id} has no valid energy.");
        }
    }
}
