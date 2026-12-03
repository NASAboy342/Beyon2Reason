using Newtonsoft.Json;

namespace Beyon2Reason.Models;

/// <summary>
/// GET /api/sim/info: lets the UI check that it understands the snapshot format.
/// The JSON names "tickRateHz" and "maxUnits" are the UI's contract and stay as they are.
/// </summary>
public record SimulationInformation(
    float WorldWidth,
    float WorldHeight,
    [property: JsonProperty("tickRateHz")] int TicksPerSecond,
    [property: JsonProperty("maxUnits")] int MaximumUnitCount,
    int SnapshotVersion,
    int HeaderBytes,
    int UnitBytes);
