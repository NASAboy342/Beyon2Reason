using System.Diagnostics;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>
/// Not a unit test: it prints how long one tick takes. Run it in Release mode for meaningful numbers:
///   dotnet test -c Release --filter "Category=Benchmark" --logger "console;verbosity=detailed"
/// It is [Explicit] so it stays out of normal runs. Timings depend on the machine, so nothing here asserts a speed.
/// </summary>
[Explicit("benchmark"), Category("Benchmark")]
public class SimulationBenchmark
{
    const float SecondsPerTick = 1f / 30f;

    [TestCase(10_000)]
    [TestCase(100_000)]
    [TestCase(250_000)]
    [TestCase(500_000)]
    [TestCase(1_000_000)]
    public void TickTime(int unitCount)
    {
        foreach (int threadCount in new[] { 1, Environment.ProcessorCount })
        {
            var world = new SimulationWorld(1, unitCount, 4096f, 4096f, threadCount);
            var snapshotBuffer = new byte[SnapshotLayout.TotalSizeInBytes(unitCount)];

            // Warm up first: compiling, tiering and page faults would distort the first ticks.
            for (int warmUpIndex = 0; warmUpIndex < 5; warmUpIndex++)
                world.AdvanceOneTick(SecondsPerTick);

            const int measuredTickCount = 30;
            var advanceMilliseconds = new double[measuredTickCount];
            var snapshotMilliseconds = new double[measuredTickCount];
            for (int tickIndex = 0; tickIndex < measuredTickCount; tickIndex++)
            {
                long startTimestamp = Stopwatch.GetTimestamp();
                world.AdvanceOneTick(SecondsPerTick);
                long advancedTimestamp = Stopwatch.GetTimestamp();
                world.WriteSnapshot(snapshotBuffer, 0, SimulationFlags.None, 30);
                long writtenTimestamp = Stopwatch.GetTimestamp();

                advanceMilliseconds[tickIndex] = (advancedTimestamp - startTimestamp) * 1000.0 / Stopwatch.Frequency;
                snapshotMilliseconds[tickIndex] = (writtenTimestamp - advancedTimestamp) * 1000.0 / Stopwatch.Frequency;
            }

            Array.Sort(advanceMilliseconds);
            Array.Sort(snapshotMilliseconds);
            double medianAdvance = advanceMilliseconds[measuredTickCount / 2];
            double ninetyFifthPercentileAdvance = advanceMilliseconds[(int)(measuredTickCount * 0.95)];
            double medianSnapshot = snapshotMilliseconds[measuredTickCount / 2];
            double megabytesPerSnapshot = snapshotBuffer.Length / 1024.0 / 1024.0;

            TestContext.Progress.WriteLine(
                $"{unitCount,9:N0} units, {threadCount,2} thread(s): advance median {medianAdvance,7:F2} ms (95th percentile {ninetyFifthPercentileAdvance,7:F2}), " +
                $"snapshot median {medianSnapshot,6:F2} ms, whole tick {medianAdvance + medianSnapshot,7:F2} ms of 33.33 ms, " +
                $"{megabytesPerSnapshot,5:F1} MB per snapshot = {megabytesPerSnapshot * 30,6:F0} MB/s at 30 ticks per second");
        }
    }
}
