namespace Beyon2Reason.Models;

/// <summary>A client message on /evo. Which fields are needed depends on <see cref="Type"/> (see Api/EvolutionEndpoints.cs).</summary>
public class EvolutionCommand
{
    public string? Type { get; set; }
    public float? PositionX { get; set; }
    public float? PositionY { get; set; }
    public float? Radius { get; set; }
    public int? Count { get; set; }
    public int? Speed { get; set; }
    public int? OrganismId { get; set; }
    public string? Organism { get; set; }
}
