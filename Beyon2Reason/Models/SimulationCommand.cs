namespace Beyon2Reason.Models;

/// <summary>A JSON text frame sent by the client over /sim: setCount, pause, resume or reset.</summary>
public class SimulationCommand
{
    public string? Type { get; set; }
    public int? Count { get; set; }
}
