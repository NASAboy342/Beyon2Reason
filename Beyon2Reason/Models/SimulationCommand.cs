namespace Beyon2Reason.Models;

/// <summary>A JSON text frame sent by the client over /sim: setCount, pause, resume, reset or move.</summary>
public class SimulationCommand
{
    public string? Type { get; set; }
    public int? Count { get; set; }

    /// <summary>For "move": the units to order, by index. Left out means every unit.</summary>
    public int[]? UnitIndices { get; set; }

    /// <summary>For "move": where the units walk to.</summary>
    public float? DestinationX { get; set; }
    public float? DestinationY { get; set; }
}
