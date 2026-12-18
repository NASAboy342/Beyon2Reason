namespace Beyon2Reason.Models;

/// <summary>Facts about the evolution world and its frame format, for GET /api/evo/info.</summary>
public class EvolutionInformation
{
    public int SnapshotVersion { get; set; }
    public float WorldWidth { get; set; }
    public float WorldHeight { get; set; }
    public int TicksPerSecond { get; set; }
    /// <summary>Side of one cell of the dot grid (the spatial index of the physics), in world units. The grid starts at 0,0 and covers the world.</summary>
    public float GridCellSize { get; set; }
    public int HeaderBytes { get; set; }
    public int DotBytes { get; set; }
    public int MaximumEntropySources { get; set; }
    public int MaximumPhotons { get; set; }
    /// <summary>Organisms that can be dropped into the world.</summary>
    public List<string> SeedNames { get; set; } = new();
    /// <summary>Dot type names (camelCase) in wire order: the number in the dot's meta word is the position in this list.</summary>
    public List<string> DotTypes { get; set; } = new();
    public Dictionary<string, float> DotRadii { get; set; } = new();
    public List<int> AllowedSpeeds { get; set; } = new();
}
