using Beyon2Reason.Enums;

namespace Beyon2Reason.Models;

/// <summary>What one dot type is: every number the physics, the metabolism and the senses need. Defaults come from the brief: health 1, weight 1, radius 1.</summary>
public class EvolutionDotTypeRules
{
    public float Health { get; set; } = 1;
    public float Weight { get; set; } = 1;
    public float Radius { get; set; } = 1;
    /// <summary>Energy the core pays to grow this dot.</summary>
    public float BuildCost { get; set; } = 1;
    /// <summary>Energy a mouth gets when it eats this dot completely (less than the build cost: eating loses energy).</summary>
    public float Nutrition { get; set; } = 0.7f;
    /// <summary>Seconds without damage before one health point comes back.</summary>
    public float HealCooldownSeconds { get; set; } = 3;
    /// <summary>Rigid bonds (wood) instead of soft ones.</summary>
    public bool IsRigid { get; set; }
}

/// <summary>Every tunable number of the evolution world. Shipped as GameData/evolutionRules.json; any field left out keeps the default below.</summary>
public class EvolutionRules
{
    public float WorldWidth { get; set; } = 900;
    public float WorldHeight { get; set; } = 900;

    // physics
    public float AirDragPerSecond { get; set; } = 1.6f;
    public float AngularDragPerSecond { get; set; } = 1.2f;
    public float SoftBondStiffness { get; set; } = 70;
    public float RigidBondStiffness { get; set; } = 420;
    public float BondDampingRatio { get; set; } = 0.35f;
    public float AngleStiffness { get; set; } = 9;
    public float RigidAngleStiffness { get; set; } = 60;
    public float CollisionStiffness { get; set; } = 220;
    public float WallBounce { get; set; } = 0.4f;
    public float MaximumSpeed { get; set; } = 60;
    public int PhysicsStepsPerTick { get; set; } = 2;

    // photons and entropy sources
    public int MaximumPhotonCount { get; set; } = 7000;
    public float PhotonSpeed { get; set; } = 36;
    public float PhotonEnergy { get; set; } = 0.35f;
    /// <summary>Speed a dot gains (divided by its weight) from every photon that passes through it, in the photon's direction: light pressure, so nothing can sit on an entropy source.</summary>
    public float PhotonPush { get; set; } = 0.8f;
    public float PhotonsPerSourcePerSecond { get; set; } = 70;
    public int StartingEntropySourceCount { get; set; } = 5;
    public int MaximumEntropySourceCount { get; set; } = 32;

    // body
    public float CoreEnergyCapacity { get; set; } = 2;
    public float EnergyStorageCapacity { get; set; } = 3;
    public float FatEnergy { get; set; } = 1;
    public int MaximumExtraDotsPerOrganism { get; set; } = 24;
    public int MaximumDotsPerGenome { get; set; } = 40;
    public float UnlitSecondsBeforeWood { get; set; } = 45;
    public float LeafGrowthFullnessFraction { get; set; } = 0.9f;
    public float LeafGrowthCooldownSeconds { get; set; } = 4;
    public float FatConsumeBelowFraction { get; set; } = 0.35f;
    public float FatCreateCooldownSeconds { get; set; } = 0.5f;

    // actions
    public float MouthBiteCooldownSeconds { get; set; } = 0.5f;
    public float MouthBiteDamage { get; set; } = 1;
    public float MaximumThrust { get; set; } = 60;
    public float ThrustEnergyPerSecond { get; set; } = 0.08f;
    public float MaximumTorque { get; set; } = 14;
    public float TorqueEnergyPerSecond { get; set; } = 0.03f;
    public float RandomActionChangeSeconds { get; set; } = 1.5f;
    public float RandomIdleChance { get; set; } = 0.4f;

    // senses and brain
    public float RadarRangeInRadii { get; set; } = 10;
    public int RadarSectorCount { get; set; } = 6;
    public int ThinkIntervalTicks { get; set; } = 3;
    public int HiddenNeuronsPerBrainDot { get; set; } = 8;
    public float BrainEnergyPerDotPerSecond { get; set; } = 0.008f;
    public float BrainEnergyPerNeuronPerSecond { get; set; } = 0.0015f;
    public float BrainEnergyPerConnectionPerSecond { get; set; } = 0.0004f;
    public float RadarEnergyPerSecond { get; set; } = 0.004f;
    public float TouchEnergyPerSecond { get; set; } = 0.002f;

    // life
    public float BasalEnergyPerDotPerSecond { get; set; } = 0.002f;
    public float StarvationSecondsBeforeDeath { get; set; } = 40;
    public float MaximumAgeSeconds { get; set; } = 900;
    public float RegrowIntervalSeconds { get; set; } = 0.4f;
    public float CorpseDecaySeconds { get; set; } = 40;
    public float CorpseNutritionFraction { get; set; } = 0.6f;
    /// <summary>A loose dot that fades away by itself (not one that was eaten) gives off this many photons, between the two numbers: its energy goes back into the light.</summary>
    public int DecayPhotonsMinimum { get; set; } = 1;
    public int DecayPhotonsMaximum { get; set; } = 3;
    public int MaximumOrganismCount { get; set; } = 450;
    public int MaximumDotCount { get; set; } = 16000;
    public int StartingPlantCount { get; set; } = 70;
    public int StartingGrazerCount { get; set; } = 14;
    public int StartingHunterCount { get; set; } = 3;

    // kinds and mutation
    /// <summary>Two genomes closer than this count as the same kind.</summary>
    public float SameKindDistance { get; set; } = 3;
    public float MinimumReproductionCooldownSeconds { get; set; } = 6;
    public float MaximumReproductionCooldownSeconds { get; set; } = 150;
    public float DefaultSeedEnergy { get; set; } = 1.2f;

    public Dictionary<EvolutionDotType, EvolutionDotTypeRules> DotTypes { get; set; } = CreateDefaultDotTypes();

    public EvolutionDotTypeRules For(EvolutionDotType dotType) => DotTypes[dotType];

    public static Dictionary<EvolutionDotType, EvolutionDotTypeRules> CreateDefaultDotTypes() => new()
    {
        [EvolutionDotType.Core] = new() { BuildCost = 1, Nutrition = 1 },
        [EvolutionDotType.Mouth] = new() { BuildCost = 0.6f, Nutrition = 0.45f },
        [EvolutionDotType.EnergyStorage] = new() { BuildCost = 0.6f, Nutrition = 0.45f },
        [EvolutionDotType.Brain] = new() { BuildCost = 0.8f, Nutrition = 0.55f },
        [EvolutionDotType.Motor] = new() { BuildCost = 0.5f, Nutrition = 0.35f },
        [EvolutionDotType.Radar] = new() { BuildCost = 0.6f, Nutrition = 0.4f },
        [EvolutionDotType.TouchSensor] = new() { BuildCost = 0.4f, Nutrition = 0.3f },
        [EvolutionDotType.Armor] = new() { Health = 3, Weight = 1.5f, BuildCost = 0.8f, Nutrition = 0.55f, HealCooldownSeconds = 9 },
        [EvolutionDotType.Motion] = new() { BuildCost = 0.5f, Nutrition = 0.35f },
        [EvolutionDotType.Leaf] = new() { Radius = 1.4f, BuildCost = 0.3f, Nutrition = 0.25f },
        [EvolutionDotType.Wood] = new() { Health = 2, Weight = 1.2f, BuildCost = 0.4f, Nutrition = 0.3f, IsRigid = true },
        [EvolutionDotType.Fat] = new() { BuildCost = 1, Nutrition = 0.9f },
    };
}
