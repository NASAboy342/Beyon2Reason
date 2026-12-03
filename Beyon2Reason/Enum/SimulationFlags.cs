namespace Beyon2Reason.Enums;

/// <summary>Bit flags carried in the snapshot header.</summary>
[Flags]
public enum SimulationFlags : uint
{
    None = 0,
    Paused = 1,
}
