namespace Beyon2Reason.Models;

/// <summary>The bounds a genome stays inside: used by mutation (it clamps to them) and by the creature designer (it rejects anything outside).</summary>
public static class EvolutionGenomeLimits
{
    public const int MaximumHiddenNeuronCount = 32;
    public const int MaximumConnectionCount = 400;
    /// <summary>Mutation keeps weights within ±4; hand-wired seeds use up to 8, so a designer may go to 10.</summary>
    public const float MaximumConnectionWeight = 10;

    public const float MinimumReproductionFraction = 0.3f;
    public const float MaximumReproductionFraction = 1f;
    public const float MinimumOffspringEnergy = 0.4f;
    public const float MaximumOffspringEnergy = 8f;
    public const float MinimumDispersalDistance = 3f;
    public const float MaximumDispersalDistance = 40f;
    public const float MinimumMutationChance = 0.1f;
    public const float MaximumMutationChance = 0.95f;
}
