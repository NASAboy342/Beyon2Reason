namespace Beyon2Reason.Models;

public class EvolutionDotState
{
    public int Id { get; set; }
    public int DotType { get; set; }
    /// <summary>0 for loose food.</summary>
    public int OrganismId { get; set; }
    /// <summary>Id of the dot this one hangs on, or 0.</summary>
    public int ParentDotId { get; set; }
    public int NodeIndex { get; set; }
    public float RestAngle { get; set; }
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float VelocityX { get; set; }
    public float VelocityY { get; set; }
    public float Angle { get; set; }
    public float AngularVelocity { get; set; }
    public float Health { get; set; }
    public float LastDamageSeconds { get; set; }
    public float BiteCooldown { get; set; }
    public float SecondsSinceLit { get; set; }
    public float RandomActionTimer { get; set; }
    public float RandomThrustX { get; set; }
    public float RandomThrustY { get; set; }
    public float RandomTorque { get; set; }
    public float ThrustX { get; set; }
    public float ThrustY { get; set; }
    public float TorqueCommand { get; set; }
    public float DecaySecondsLeft { get; set; }
    public float NutritionValue { get; set; }
}

public class EvolutionOrganismState
{
    public int Id { get; set; }
    public EvolutionGenome Genome { get; set; } = new();
    public int SpeciesId { get; set; }
    public int Generation { get; set; }
    public int ParentId { get; set; }
    public int CoreDotId { get; set; }
    /// <summary>One dot id per body-plan node; 0 where the dot is missing.</summary>
    public List<int> SlotDotIds { get; set; } = new();
    public List<int> ExtraDotIds { get; set; } = new();
    public float Energy { get; set; }
    public float AgeSeconds { get; set; }
    public float ReproductionCooldownSeconds { get; set; }
    public float RegrowTimer { get; set; }
    public float LeafGrowthTimer { get; set; }
    public float FatCreateTimer { get; set; }
    public float StarvingSeconds { get; set; }
    public float PendingOverflow { get; set; }
    public int Children { get; set; }
}

/// <summary>Everything needed to carry a world on: the dots, organisms (with genomes), kinds, photons and entropy sources.</summary>
public class EvolutionWorldState
{
    public float WorldWidth { get; set; }
    public float WorldHeight { get; set; }
    public long Tick { get; set; }
    public float Seconds { get; set; }
    public int NextDotId { get; set; }
    public int NextOrganismId { get; set; }
    public int NextSpeciesId { get; set; }
    public long BirthCount { get; set; }
    public long MutatedBirthCount { get; set; }
    public long DeathsByEating { get; set; }
    public long DeathsByStarvation { get; set; }
    public long DeathsByAge { get; set; }
    /// <summary>The random generator cannot be saved; a loaded world continues with a generator started from this number.</summary>
    public int ResumeSeed { get; set; }
    public Dictionary<int, EvolutionGenome> SpeciesRepresentatives { get; set; } = new();
    public List<EvolutionDotState> Dots { get; set; } = new();
    public List<EvolutionOrganismState> Organisms { get; set; } = new();
    /// <summary>x, y, velocityX, velocityY for every photon.</summary>
    public List<float> Photons { get; set; } = new();
    /// <summary>x, y, emission remainder for every entropy source.</summary>
    public List<float> EntropySources { get; set; } = new();
}

/// <summary>What the list of saves shows. Stored next to the save (name.meta.json) so listing never reads a whole world.</summary>
public class EvolutionSaveInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime SavedAtUtc { get; set; }
    public float Seconds { get; set; }
    public int Organisms { get; set; }
    public int Species { get; set; }
    public int Dots { get; set; }
    public int MaximumGeneration { get; set; }
    public long SizeInBytes { get; set; }
}

public class EvolutionSaveRequest
{
    public string? Name { get; set; }
}
