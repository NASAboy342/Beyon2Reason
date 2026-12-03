namespace Beyon2Reason.Enums;

/// <summary>What a unit without an order does.</summary>
public enum IdleBehavior
{
    /// <summary>It keeps walking in random directions. This is the stress-test mode the UI demo and the benchmark use.</summary>
    Wander,

    /// <summary>It stands still. This is what a game needs.</summary>
    Stand,
}
