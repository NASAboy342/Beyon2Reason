namespace Beyon2Reason.Enums;

/// <summary>Why the world did not accept a build, assist or production order. The tick thread cannot report it to the client yet.</summary>
public enum OrderRejection
{
    None,
    UnknownUnitType,
    OutsideWorld,
    NoBuilderCanDoIt,

    /// <summary>A move order that no unit could carry out (all dead, or only buildings).</summary>
    NoUnitCanMove,
    NotOnFreeMetalSpot,
    UnitDoesNotExist,
    TargetIsNotUnderConstruction,
    NotAFactory,
    FactoryCannotBuildThat,
    InvalidCount,
    QueueIsFull,
}
