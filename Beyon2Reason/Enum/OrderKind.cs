namespace Beyon2Reason.Enums;

/// <summary>The order a unit is carrying out. Only moving exists in M1; attack, build, assist and reclaim come with later milestones.</summary>
public enum OrderKind : byte
{
    None = 0,
    Move = 1,
}
