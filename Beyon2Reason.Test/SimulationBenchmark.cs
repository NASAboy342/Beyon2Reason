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

    /// <summary>
    /// Every unit gets one move order to the middle of the world (one shared flow field). Prints the tick time while the units are
    /// walking and again when most of them have stopped, next to the plain wandering tick of the same size.
    /// </summary>
    [TestCase(10_000)]
    [TestCase(100_000)]
    [TestCase(250_000)]
    public void GroupMoveTickTime(int unitCount)
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        int raiderTypeIndex = catalog.GetIndexOfIdentifier("raider");

        foreach (int threadCount in new[] { 1, Environment.ProcessorCount })
        {
            var world = new SimulationWorld(1, 0, 4096f, 4096f, threadCount, catalog, IdleBehavior.Stand);
            var random = new Random(5);
            for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
                world.AddUnit(raiderTypeIndex, 0, (float)random.NextDouble() * 4095f, (float)random.NextDouble() * 4095f);

            long orderStartTimestamp = Stopwatch.GetTimestamp();
            world.IssueMoveOrder(null, 2048f, 2048f);
            double orderMilliseconds = (Stopwatch.GetTimestamp() - orderStartTimestamp) * 1000.0 / Stopwatch.Frequency;

            double walkingMedian = MedianTickMilliseconds(world, 30);
            for (int tickIndex = 0; tickIndex < 1500; tickIndex++)
                world.AdvanceOneTick(SecondsPerTick);
            int settledCount = Enumerable.Range(0, unitCount).Count(world.IsSettled);
            double settledMedian = MedianTickMilliseconds(world, 30);

            TestContext.Progress.WriteLine(
                $"{unitCount,9:N0} units, {threadCount,2} thread(s): order {orderMilliseconds,6:F1} ms (flow field + {unitCount:N0} order writes), " +
                $"walking tick median {walkingMedian,7:F2} ms, after 1500 ticks {settledCount:N0} settled, tick median {settledMedian,7:F2} ms (33.33 ms budget)");
        }
    }

    static double MedianTickMilliseconds(SimulationWorld world, int measuredTickCount)
    {
        var tickMilliseconds = new double[measuredTickCount];
        for (int tickIndex = 0; tickIndex < measuredTickCount; tickIndex++)
        {
            long startTimestamp = Stopwatch.GetTimestamp();
            world.AdvanceOneTick(SecondsPerTick);
            tickMilliseconds[tickIndex] = (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;
        }
        Array.Sort(tickMilliseconds);
        return tickMilliseconds[measuredTickCount / 2];
    }

    /// <summary>
    /// Two armies of raiders mixed in one area, all fighting (target search, shots, projectiles, deaths). Prints the median tick time
    /// of ticks 100 to 130 of the fight and how many units are still alive then.
    /// </summary>
    [TestCase(10_000)]
    [TestCase(100_000)]
    public void FightTickTime(int unitCount)
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        var rules = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), catalog).Rules;
        int raiderTypeIndex = catalog.GetIndexOfIdentifier("raider");
        float areaSide = Math.Min(4095f, MathF.Sqrt(unitCount * 600f)); // about 600 square units per unit

        foreach (int threadCount in new[] { 1, Environment.ProcessorCount })
        {
            var world = new SimulationWorld(1, 0, 4096f, 4096f, threadCount, catalog, IdleBehavior.Stand, rules, combatEnabled: true);
            var random = new Random(5);
            for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
            {
                float positionX = 2048f - areaSide / 2 + (float)random.NextDouble() * areaSide;
                float positionY = 2048f - areaSide / 2 + (float)random.NextDouble() * areaSide;
                world.AddUnit(raiderTypeIndex, unitIndex % 2, positionX, positionY);
            }

            for (int tickIndex = 0; tickIndex < 100; tickIndex++)
                world.AdvanceOneTick(SecondsPerTick);
            double fightMedian = MedianTickMilliseconds(world, 30);

            TestContext.Progress.WriteLine(
                $"{unitCount,9:N0} units fighting, {threadCount,2} thread(s): tick median {fightMedian,7:F2} ms (33.33 ms budget), " +
                $"{unitCount - world.DeadUnitCount:N0} alive, {world.ProjectileCount:N0} projectiles in the air");
        }
    }

    /// <summary>
    /// A realistic game load: two armies (60% raiders, 25% assault tanks, 15% artillery) mixed in one area, all fighting, with the
    /// whole game on (economy, endless loop). Prints where the tick goes (average of ticks 150 to 210 of the fight) and the snapshot cost.
    /// </summary>
    [TestCase(20_000)]
    [TestCase(50_000)]
    [TestCase(100_000)]
    [TestCase(200_000)]
    public void GameScaleTickBreakdown(int unitCount)
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        var rules = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), catalog).Rules;
        int[] typeIndexes = { catalog.GetIndexOfIdentifier("raider"), catalog.GetIndexOfIdentifier("assaultTank"), catalog.GetIndexOfIdentifier("artilleryTank") };
        float areaSide = Math.Min(4095f, MathF.Sqrt(unitCount * 600f));

        foreach (int threadCount in new[] { 1, Environment.ProcessorCount })
        {
            var world = new SimulationWorld(1, 0, 4096f, 4096f, threadCount, catalog, IdleBehavior.Stand, rules, combatEnabled: true);
            var random = new Random(5);
            for (int unitIndex = 0; unitIndex < unitCount; unitIndex++)
            {
                double roll = random.NextDouble();
                int typeIndex = roll < 0.6 ? typeIndexes[0] : roll < 0.85 ? typeIndexes[1] : typeIndexes[2];
                world.AddUnit(typeIndex, unitIndex % 2, 2048f - areaSide / 2 + (float)random.NextDouble() * areaSide, 2048f - areaSide / 2 + (float)random.NextDouble() * areaSide);
            }
            var snapshotBuffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];

            for (int tickIndex = 0; tickIndex < 150; tickIndex++)
                world.AdvanceOneTick(SecondsPerTick);

            var timings = new TickPhaseTimings();
            world.Timings = timings;
            var snapshotMilliseconds = new double[60];
            for (int tickIndex = 0; tickIndex < 60; tickIndex++)
            {
                world.AdvanceOneTick(SecondsPerTick);
                long snapshotStart = Stopwatch.GetTimestamp();
                world.WriteSnapshot(snapshotBuffer, 0, SimulationFlags.None, 30);
                snapshotMilliseconds[tickIndex] = (Stopwatch.GetTimestamp() - snapshotStart) * 1000.0 / Stopwatch.Frequency;
            }
            world.Timings = null;
            Array.Sort(snapshotMilliseconds);

            double Average(long phase) => timings.AverageMilliseconds(phase);
            double total = Average(timings.SpatialGridBuild) + Average(timings.Separation) + Average(timings.Movement) + Average(timings.EconomyAndConstruction)
                + Average(timings.TargetGridBuild) + Average(timings.TargetSearch) + Average(timings.Firing) + Average(timings.Projectiles) + Average(timings.Deaths) + Average(timings.EndlessLoop);
            TestContext.Progress.WriteLine(
                $"{unitCount,9:N0} units ({world.UnitCount - world.DeadUnitCount:N0} alive), {threadCount,2} thread(s): tick {total,6:F2} ms = grid {Average(timings.SpatialGridBuild),5:F2} + separation {Average(timings.Separation),5:F2} + move {Average(timings.Movement),5:F2} " +
                $"+ economy {Average(timings.EconomyAndConstruction),4:F2} + target grid {Average(timings.TargetGridBuild),4:F2} + target search {Average(timings.TargetSearch),5:F2} + firing {Average(timings.Firing),5:F2} " +
                $"+ projectiles {Average(timings.Projectiles),5:F2} + deaths {Average(timings.Deaths),4:F2} + endless {Average(timings.EndlessLoop),4:F2}; snapshot {snapshotMilliseconds[30],5:F2} ms, {snapshotBuffer.Length / 1024.0 / 1024.0,5:F1} MB = {snapshotBuffer.Length * 30 / 1024.0 / 1024.0,6:F0} MB/s");
        }
    }

    /// <summary>
    /// What fog of war costs: two armies march at each other (spawnArmies), once without and once with fog. Prints the average tick
    /// (with the part that is the visibility update) and the snapshot time, ticks 300 to 360 (the armies are close to meeting).
    /// </summary>
    [TestCase(5_000)]
    [TestCase(20_000)]
    [TestCase(50_000)]
    public void FogOfWarCost(int unitsPerSide)
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        var rules = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), catalog).Rules;

        foreach (bool fogIsOn in new[] { false, true })
        {
            var world = new SimulationWorld(1, 0, 4096f, 4096f, Environment.ProcessorCount, catalog, IdleBehavior.Stand, rules, combatEnabled: true);
            world.SpawnArmies(unitsPerSide, 1);
            if (fogIsOn)
                world.EnableFogOfWar(0);
            var snapshotBuffer = new byte[SnapshotLayout.TotalSizeInBytes(world.UnitCount)];
            for (int tickIndex = 0; tickIndex < 300; tickIndex++)
                world.AdvanceOneTick(SecondsPerTick);

            var timings = new TickPhaseTimings();
            world.Timings = timings;
            double snapshotMilliseconds = 0;
            double wholeTickMilliseconds = 0;
            for (int tickIndex = 0; tickIndex < 60; tickIndex++)
            {
                long start = Stopwatch.GetTimestamp();
                world.AdvanceOneTick(SecondsPerTick);
                long afterTick = Stopwatch.GetTimestamp();
                world.WriteSnapshot(snapshotBuffer, 0, SimulationFlags.None, 30);
                long afterSnapshot = Stopwatch.GetTimestamp();
                wholeTickMilliseconds += (afterTick - start) * 1000.0 / Stopwatch.Frequency;
                snapshotMilliseconds += (afterSnapshot - afterTick) * 1000.0 / Stopwatch.Frequency;
            }
            world.Timings = null;

            TestContext.Progress.WriteLine(
                $"{unitsPerSide * 2,7:N0} units, fog {(fogIsOn ? "on " : "off")}: tick {wholeTickMilliseconds / 60,6:F2} ms (of it the visibility update {timings.AverageMilliseconds(timings.FogOfWar),5:F2} ms), snapshot {snapshotMilliseconds / 60,5:F2} ms");
        }
    }
}
