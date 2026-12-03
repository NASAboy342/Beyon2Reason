using Beyon2Reason.Enums;

namespace Beyon2Reason.Models;

/// <summary>Start-up settings of the simulation. The defaults are the benchmark baseline.</summary>
public record SimulationOptions
{
    public int TicksPerSecond { get; init; } = 30;
    public int InitialUnitCount { get; init; } = 10_000;
    public int MaximumUnitCount { get; init; } = 1_000_000;
    public uint Seed { get; init; } = 1;
    public float WorldSize { get; init; } = 4096f;

    /// <summary>Wander is the stress-test default (the UI demo and the benchmark); the game uses Stand.</summary>
    public IdleBehavior IdleBehavior { get; init; } = IdleBehavior.Wander;

    /// <summary>Whether armed units shoot each other. Off for the wandering UI demo, on for the game.</summary>
    public bool CombatEnabled { get; init; }

    /// <summary>-1 means "use every processor core".</summary>
    public int MaximumDegreeOfParallelism { get; init; } = -1;
}
