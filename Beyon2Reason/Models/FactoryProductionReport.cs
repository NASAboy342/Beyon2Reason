namespace Beyon2Reason.Models;

/// <summary>What one factory is making: shown to the player in the factory's panel.</summary>
public class FactoryProductionReport
{
    /// <summary>The factory's unit index in the snapshot.</summary>
    public int UnitIndex { get; set; }
    public int Team { get; set; }

    /// <summary>The unit at the front of the queue (being built now), or null when the queue is empty.</summary>
    public string? CurrentUnitTypeIdentifier { get; set; }

    /// <summary>How much of the current unit is done, 0 to 1.</summary>
    public float Progress { get; set; }

    /// <summary>How long the current unit still needs at the speed it is built now (the stock of metal and energy included); null when nothing is being built.</summary>
    public float? SecondsLeft { get; set; }

    /// <summary>The team cannot pay for the work this tick: the factory is slowed down by missing metal or energy.</summary>
    public bool IsWaitingForResources { get; set; }

    /// <summary>The whole queue in order, the current unit included, as runs of the same unit type: [2 raiders, 1 artillery, 3 raiders].</summary>
    public List<QueuedProduction> Queue { get; set; } = new();
}

/// <summary>A run of units of one type in a factory's queue.</summary>
public class QueuedProduction
{
    public string UnitTypeIdentifier { get; set; } = "";
    public int Count { get; set; }
}
