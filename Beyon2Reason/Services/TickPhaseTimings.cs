using System.Diagnostics;

namespace Beyon2Reason.Services;

/// <summary>
/// How long each phase of the tick took, summed over the ticks since the last <see cref="Reset"/> (in Stopwatch ticks).
/// Switched on by giving the world one (<see cref="SimulationWorld.Timings"/>); off (null) costs one null check per phase.
/// Used by the benchmark to show where a tick goes.
/// </summary>
public sealed class TickPhaseTimings
{
    public long SpatialGridBuild;
    public long Separation;
    public long Movement;
    public long EconomyAndConstruction;
    public long TargetGridBuild;
    public long TargetSearch;
    public long Firing;
    public long Projectiles;
    public long Deaths;
    public long EndlessLoop;
    public long FogOfWar;
    public int TickCount;

    public void Reset()
    {
        SpatialGridBuild = Separation = Movement = EconomyAndConstruction = 0;
        TargetGridBuild = TargetSearch = Firing = Projectiles = Deaths = EndlessLoop = FogOfWar = 0;
        TickCount = 0;
    }

    /// <summary>Average milliseconds per tick of one phase.</summary>
    public double AverageMilliseconds(long phaseStopwatchTicks) =>
        TickCount == 0 ? 0 : phaseStopwatchTicks * 1000.0 / Stopwatch.Frequency / TickCount;
}
