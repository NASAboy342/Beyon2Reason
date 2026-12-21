using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>An entropy source: a spot that gives off photons.</summary>
public class EvolutionEntropySource
{
    public float PositionX, PositionY;
    public float EmissionRemainder;
}

/// <summary>
/// The evolution simulation: organisms made of soft-bonded dots, photons from entropy sources, mutation at birth.
/// No ASP.NET types, so it is tested and benchmarked alone. Deterministic for a seed. The heavy passes (bonds, collisions, moving, light pressure, brains) share the work across cores, and the result is the same whatever the thread count (`MaximumThreads`).
/// </summary>
public partial class EvolutionWorld
{
    readonly EvolutionRules rules;
    readonly EvolutionGenomeMutator mutator;
    Random random;

    readonly List<EvolutionDot> dots = new();
    readonly List<EvolutionOrganism> organisms = new();
    readonly List<EvolutionEntropySource> entropySources = new();
    readonly Dictionary<int, EvolutionGenome> speciesRepresentatives = new();
    readonly Dictionary<int, int> speciesPopulation = new();

    int nextDotId = 1;
    int nextOrganismId = 1;
    int nextSpeciesId = 1;
    long tickNumber;
    float seconds;

    public EvolutionRules Rules => rules;
    public long TickNumber => tickNumber;
    public float Seconds => seconds;
    public int DotCount => dots.Count;
    public int OrganismCount => organisms.Count;
    public int SpeciesCount => speciesPopulation.Count;
    public int PhotonCount => photonCount;
    public int EntropySourceCount => entropySources.Count;
    public IReadOnlyList<EvolutionDot> Dots => dots;
    public IReadOnlyList<EvolutionOrganism> Organisms => organisms;

    // lifetime counters for the statistics frame
    long birthCount;
    long deathsByEating;
    long deathsByStarvation;
    long deathsByAge;
    long mutatedBirthCount;

    public EvolutionWorld(EvolutionRules rules, int seed, bool populate = true)
    {
        this.rules = rules;
        random = new Random(seed);
        mutator = new EvolutionGenomeMutator(rules, new RandomProxy(this));
        InitializePhotons();
        InitializeGrid();
        if (populate)
            Populate();
    }

    /// <summary>The mutator must keep using the world's current random after a reset, so it asks the world each time.</summary>
    sealed class RandomProxy : Random
    {
        readonly EvolutionWorld world;
        public RandomProxy(EvolutionWorld world) => this.world = world;
        public override int Next(int maxValue) => world.random.Next(maxValue);
        public override double NextDouble() => world.random.NextDouble();
        protected override double Sample() => world.random.NextDouble();
    }

    /// <summary>Starts again from nothing: the same seed gives the same world.</summary>
    public void Reset(int seed, bool populate = true)
    {
        random = new Random(seed);
        dots.Clear();
        organisms.Clear();
        entropySources.Clear();
        speciesRepresentatives.Clear();
        speciesPopulation.Clear();
        nextDotId = 1;
        nextOrganismId = 1;
        nextSpeciesId = 1;
        tickNumber = 0;
        seconds = 0;
        birthCount = deathsByEating = deathsByStarvation = deathsByAge = mutatedBirthCount = 0;
        photonCount = 0;
        if (populate)
            Populate();
    }

    void Populate()
    {
        for (int sourceIndex = 0; sourceIndex < rules.StartingEntropySourceCount; sourceIndex++)
            AddEntropySource(
                rules.WorldWidth * (0.12f + 0.76f * (float)random.NextDouble()),
                rules.WorldHeight * (0.12f + 0.76f * (float)random.NextDouble()));

        SpawnSeedGroup(EvolutionSeedGenomes.PlantName, rules.StartingPlantCount, nearExisting: false);
        SpawnSeedGroup(EvolutionSeedGenomes.GrazerName, rules.StartingGrazerCount, nearExisting: true);
        SpawnSeedGroup(EvolutionSeedGenomes.HunterName, rules.StartingHunterCount, nearExisting: true);
    }

    /// <summary>Plants are scattered; animals start beside a plant, so the first generation has something to eat.</summary>
    void SpawnSeedGroup(string seedName, int count, bool nearExisting)
    {
        for (int index = 0; index < count; index++)
        {
            float positionX = 20 + (float)random.NextDouble() * (rules.WorldWidth - 40);
            float positionY = 20 + (float)random.NextDouble() * (rules.WorldHeight - 40);
            if (nearExisting && organisms.Count > 0)
            {
                EvolutionDot anchor = organisms[random.Next(organisms.Count)].Core;
                positionX = Math.Clamp(anchor.PositionX + (float)(random.NextDouble() - 0.5) * 30, 5, rules.WorldWidth - 5);
                positionY = Math.Clamp(anchor.PositionY + (float)(random.NextDouble() - 0.5) * 30, 5, rules.WorldHeight - 5);
            }
            SpawnSeedOrganism(seedName, positionX, positionY);
        }
    }

    // ---------------------------------------------------------------- the tick

    public void AdvanceOneTick(float deltaSeconds)
    {
        tickNumber++;
        seconds += deltaSeconds;

        EmitAndMovePhotons(deltaSeconds);
        BuildDotGrid();
        AbsorbPhotonsIntoLeaves();

        bool isThinkingTick = tickNumber % Math.Max(1, rules.ThinkIntervalTicks) == 0;
        UpdateBrainsAndRandomActions(deltaSeconds, isThinkingTick);
        ApplyActuatorEnergyCosts(deltaSeconds);
        MouthsBite(deltaSeconds);

        int stepCount = Math.Max(1, rules.PhysicsStepsPerTick);
        for (int stepIndex = 0; stepIndex < stepCount; stepIndex++)
            StepPhysics(deltaSeconds / stepCount);

        LiveAndGrow(deltaSeconds);
        RemoveDestroyedDots();
    }

    // ---------------------------------------------------------------- creating organisms and dots

    /// <summary>A ready-made organism (fully grown, half full of energy) of one of the hand-written kinds.</summary>
    public EvolutionOrganism SpawnSeedOrganism(string seedName, float positionX, float positionY)
    {
        EvolutionGenome genome = EvolutionSeedGenomes.Create(seedName, rules);
        return SpawnOrganism(genome, positionX, positionY, fullyGrown: true, generation: 0, parentId: 0, parentSpeciesId: 0);
    }

    public EvolutionOrganism SpawnOrganism(EvolutionGenome genome, float positionX, float positionY, bool fullyGrown, int generation, int parentId, int parentSpeciesId, float startEnergy = -1)
    {
        var organism = new EvolutionOrganism
        {
            Id = nextOrganismId++,
            Genome = genome,
            Generation = generation,
            ParentId = parentId,
            Slots = new EvolutionDot?[genome.Body.Count],
        };
        organism.Brain = new EvolutionBrain(genome, rules);
        organism.SpeciesId = AssignSpecies(genome, parentSpeciesId);
        speciesPopulation[organism.SpeciesId] = speciesPopulation.GetValueOrDefault(organism.SpeciesId) + 1;

        float coreAngle = (float)(random.NextDouble() * 2 * Math.PI);
        organism.Core = CreateDot(organism, EvolutionDotType.Core, positionX, positionY, coreAngle, null, 0, 0);
        organism.Slots[0] = organism.Core;

        if (fullyGrown)
        {
            for (int nodeIndex = 1; nodeIndex < genome.Body.Count; nodeIndex++)
                GrowSlot(organism, nodeIndex);
        }

        RecountBody(organism);
        organism.Energy = startEnergy >= 0 ? Math.Min(startEnergy, organism.EnergyCapacity) : organism.EnergyCapacity * 0.5f;
        organism.ReproductionCooldownSeconds = genome.ReproductionCooldownSeconds * (0.5f + (float)random.NextDouble() * 0.5f);
        organisms.Add(organism);
        return organism;
    }

    /// <summary>Puts the dot of one body-plan node next to its parent. The parent must exist.</summary>
    EvolutionDot GrowSlot(EvolutionOrganism organism, int nodeIndex)
    {
        EvolutionBodyGene gene = organism.Genome.Body[nodeIndex];
        EvolutionDot parent = organism.Slots[gene.ParentIndex]!;
        EvolutionDot dot = CreateDot(organism, gene.DotType, parent.PositionX, parent.PositionY, parent.Angle + gene.Angle, parent, nodeIndex, gene.Angle);
        PlaceOnBond(dot, parent);
        dot.Angle = parent.Angle + gene.Angle;
        organism.Slots[nodeIndex] = dot;

        // Dots that hung on this node while it was missing are bonded to it again.
        for (int childIndex = nodeIndex + 1; childIndex < organism.Slots.Length; childIndex++)
        {
            EvolutionDot? child = organism.Slots[childIndex];
            if (child != null && organism.Genome.Body[childIndex].ParentIndex == nodeIndex)
                child.Parent = dot;
        }
        return dot;
    }

    EvolutionDot CreateDot(EvolutionOrganism? organism, EvolutionDotType dotType, float positionX, float positionY, float angle, EvolutionDot? parent, int nodeIndex, float restAngle)
    {
        EvolutionDotTypeRules typeRules = rules.For(dotType);
        var dot = new EvolutionDot
        {
            Id = nextDotId++,
            DotType = dotType,
            Organism = organism,
            Parent = parent,
            NodeIndex = nodeIndex,
            RestAngle = restAngle,
            PositionX = positionX,
            PositionY = positionY,
            Angle = angle,
            LastDamageSeconds = seconds,
            RandomActionTimer = (float)random.NextDouble() * rules.RandomActionChangeSeconds,
            BiteCooldown = (float)random.NextDouble() * rules.MouthBiteCooldownSeconds,
        };
        ApplyTypeRules(dot, typeRules);
        dot.Health = dot.MaximumHealth;
        dots.Add(dot);
        return dot;
    }

    void ApplyTypeRules(EvolutionDot dot, EvolutionDotTypeRules typeRules)
    {
        dot.Radius = typeRules.Radius;
        dot.Weight = typeRules.Weight;
        dot.MomentOfInertia = 0.5f * typeRules.Weight * typeRules.Radius * typeRules.Radius; // a disc
        dot.MaximumHealth = typeRules.Health;
        dot.NutritionValue = typeRules.Nutrition;
    }

    /// <summary>A bond rests at (both radii added) × this; the designer reads it so its picture matches the physics.</summary>
    public const float BondDistanceFactor = 1.05f;

    static float BondRestDistance(EvolutionDot parent, EvolutionDot child) => (parent.Radius + child.Radius) * BondDistanceFactor;

    static void PlaceOnBond(EvolutionDot dot, EvolutionDot parent)
    {
        float restDistance = BondRestDistance(parent, dot);
        float direction = parent.Angle + dot.RestAngle;
        dot.PositionX = parent.PositionX + MathF.Cos(direction) * restDistance;
        dot.PositionY = parent.PositionY + MathF.Sin(direction) * restDistance;
        dot.VelocityX = parent.VelocityX;
        dot.VelocityY = parent.VelocityY;
    }

    // ---------------------------------------------------------------- kinds

    /// <summary>Same kind as the parent while close to the parent's kind; otherwise the nearest known kind within range, or a new kind.</summary>
    int AssignSpecies(EvolutionGenome genome, int parentSpeciesId)
    {
        if (parentSpeciesId != 0 && speciesRepresentatives.TryGetValue(parentSpeciesId, out EvolutionGenome? parentRepresentative)
            && EvolutionGenomeComparer.Distance(genome, parentRepresentative) <= rules.SameKindDistance)
            return parentSpeciesId;

        int nearestSpeciesId = 0;
        float nearestDistance = rules.SameKindDistance;
        foreach (var (speciesId, representative) in speciesRepresentatives)
        {
            float distance = EvolutionGenomeComparer.Distance(genome, representative);
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearestSpeciesId = speciesId;
            }
        }
        if (nearestSpeciesId != 0)
            return nearestSpeciesId;

        int newSpeciesId = nextSpeciesId++;
        speciesRepresentatives[newSpeciesId] = genome.Clone();
        return newSpeciesId;
    }

    void LeaveSpecies(EvolutionOrganism organism)
    {
        int remaining = speciesPopulation.GetValueOrDefault(organism.SpeciesId) - 1;
        if (remaining > 0)
        {
            speciesPopulation[organism.SpeciesId] = remaining;
            return;
        }
        speciesPopulation.Remove(organism.SpeciesId);
        speciesRepresentatives.Remove(organism.SpeciesId);
    }

    // ---------------------------------------------------------------- god powers

    public void AddEntropySource(float positionX, float positionY)
    {
        if (entropySources.Count >= rules.MaximumEntropySourceCount)
            throw new InvalidOperationException($"There are already {rules.MaximumEntropySourceCount} entropy sources.");
        entropySources.Add(new EvolutionEntropySource
        {
            PositionX = Math.Clamp(positionX, 0, rules.WorldWidth),
            PositionY = Math.Clamp(positionY, 0, rules.WorldHeight),
        });
    }

    /// <summary>Removes the entropy source nearest to the point if one is within the distance. Returns whether one was removed.</summary>
    public bool RemoveEntropySourceNear(float positionX, float positionY, float maximumDistance)
    {
        int nearestIndex = -1;
        float nearestDistance = maximumDistance;
        for (int sourceIndex = 0; sourceIndex < entropySources.Count; sourceIndex++)
        {
            float distance = MathF.Sqrt(Square(entropySources[sourceIndex].PositionX - positionX) + Square(entropySources[sourceIndex].PositionY - positionY));
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearestIndex = sourceIndex;
            }
        }
        if (nearestIndex < 0)
            return false;
        entropySources.RemoveAt(nearestIndex);
        return true;
    }

    /// <summary>A disaster: every dot within the radius is destroyed on the spot.</summary>
    public int Smite(float positionX, float positionY, float radius)
    {
        int destroyedCount = 0;
        foreach (EvolutionDot dot in dots)
        {
            if (dot.IsDestroyed || Square(dot.PositionX - positionX) + Square(dot.PositionY - positionY) > radius * radius)
                continue;
            dot.IsDestroyed = true;
            destroyedCount++;
        }
        RemoveDestroyedDots();
        return destroyedCount;
    }

    /// <summary>Drops loose fat (food) on the ground.</summary>
    public void DropFood(float positionX, float positionY, int count)
    {
        for (int index = 0; index < count && dots.Count < rules.MaximumDotCount; index++)
        {
            EvolutionDot food = CreateDot(null, EvolutionDotType.Fat, positionX + (float)(random.NextDouble() - 0.5) * 6, positionY + (float)(random.NextDouble() - 0.5) * 6, 0, null, -1, 0);
            food.DecaySecondsLeft = rules.CorpseDecaySeconds * 3;
        }
    }

    public EvolutionOrganism? FindOrganism(int organismId) => organisms.FirstOrDefault(organism => organism.Id == organismId);

    static float Square(float value) => value * value;
}
