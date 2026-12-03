namespace Beyon2Reason.Enums;

/// <summary>Why the world did not accept a build, assist or production order. The tick thread cannot report it to the client yet.</summary>
public enum OrderRejection
{
    None,
    UnknownUnitType,
    OutsideWorld,
    NoBuilderCanDoIt,
    NotOnFreeMetalSpot,
    UnitDoesNotExist,
    TargetIsNotUnderConstruction,
    NotAFactory,
    FactoryCannotBuildThat,
    InvalidCount,
    QueueIsFull,
}
