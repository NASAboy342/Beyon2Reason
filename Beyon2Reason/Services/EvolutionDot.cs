using Beyon2Reason.Enums;

namespace Beyon2Reason.Services;

/// <summary>One dot of the evolution world: a part of an organism, or loose food (fat, or what is left of a dead organism).</summary>
public class EvolutionDot
{
    public int Id;
    public EvolutionDotType DotType;
    public EvolutionOrganism? Organism; // null: loose food
    /// <summary>The dot this one hangs on (its bond), or null for a core and for loose food.</summary>
    public EvolutionDot? Parent;
    /// <summary>Index in the organism's body plan, or -1 for an extra dot (fat, a leaf that grew by itself).</summary>
    public int NodeIndex = -1;
    public float RestAngle;

    public float PositionX, PositionY, VelocityX, VelocityY;
    public float Angle, AngularVelocity;
    public float ForceX, ForceY, Torque;
    public float Radius, Weight, MomentOfInertia;

    public float Health, MaximumHealth;
    public float LastDamageSeconds;
    public bool IsDestroyed;

    // behaviour
    public float BiteCooldown;
    public float SecondsSinceLit;
    public float RandomActionTimer;
    public float RandomThrustX, RandomThrustY, RandomTorque;
    public float ThrustX, ThrustY, TorqueCommand; // what the brain (or chance) asked for
    public float AppliedThrustX, AppliedThrustY, AppliedTorque; // what the energy in the pool allowed
    public float DecaySecondsLeft;
    public float NutritionValue;

    public int SnapshotIndex; // position in the last frame, for the bonds

    public bool IsBondedToParent => Parent is { IsDestroyed: false };
}
