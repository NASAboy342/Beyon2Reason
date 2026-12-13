using System.Diagnostics;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

[TestFixture]
public class EvolutionParallelTests
{
    static EvolutionWorld CreateCrowdedWorld(int maximumThreads, int seed)
    {
        var rules = new EvolutionRules { StartingEntropySourceCount = 5, PhotonPush = 2 };
        var world = new EvolutionWorld(rules, seed) { MaximumThreads = maximumThreads, ParallelMinimumItems = 0 };
        return world;
    }

    [TestCase(2)]
    [TestCase(8)]
    public void Many_threads_give_exactly_the_same_world_as_one_thread(int threads)
    {
        EvolutionWorld single = CreateCrowdedWorld(1, 11);
        EvolutionWorld parallel = CreateCrowdedWorld(threads, 11);

        for (int tickIndex = 0; tickIndex < 400; tickIndex++)
        {
            single.AdvanceOneTick(EvolutionTestWorld.SecondsPerTick);
            parallel.AdvanceOneTick(EvolutionTestWorld.SecondsPerTick);
            if (tickIndex % 100 == 99)
                Assert.That(parallel.StateHash(), Is.EqualTo(single.StateHash()), $"tick {tickIndex + 1}");
        }
        Assert.That(single.DotCount, Is.GreaterThan(100));
        EvolutionWorldInvariantTests.AssertInvariants(parallel);
    }

    [Test]
    public void The_same_seed_with_many_threads_repeats_exactly()
    {
        EvolutionWorld first = CreateCrowdedWorld(0, 5);
        EvolutionWorld second = CreateCrowdedWorld(0, 5);
        EvolutionTestWorld.Advance(first, 300);
        EvolutionTestWorld.Advance(second, 300);
        Assert.That(second.StateHash(), Is.EqualTo(first.StateHash()));
    }

    [Test, Explicit("Prints how long a tick takes on one thread and on all cores")]
    public void Benchmark()
    {
        foreach (int threads in new[] { 1, 0 })
        {
            EvolutionWorld world = CreateCrowdedWorld(threads, 3);
            world.ParallelMinimumItems = 1500;
            var placer = new Random(1);
            string[] kinds = { "plant", "grazer", "hunter" };
            for (int organismIndex = 0; organismIndex < 500; organismIndex++)
                world.SpawnSeedOrganism(kinds[organismIndex % 3], 50 + placer.Next(world.Rules.WorldWidth > 100 ? (int)world.Rules.WorldWidth - 100 : 1), 50 + placer.Next((int)world.Rules.WorldHeight - 100));
            EvolutionTestWorld.Advance(world, 100);
            var stopwatch = Stopwatch.StartNew();
            EvolutionTestWorld.Advance(world, 200);
            TestContext.Out.WriteLine($"threads={(threads == 0 ? Environment.ProcessorCount : threads)} dots={world.DotCount} {stopwatch.Elapsed.TotalMilliseconds / 200:F2} ms/tick");
        }
    }
}

[TestFixture]
public class EvolutionSaveProfile
{
    [Test, Explicit("Set EVO_PROFILE_SAVE to a copy of a save file")]
    public void Profile()
    {
        string path = Environment.GetEnvironmentVariable("EVO_PROFILE_SAVE") ?? throw new InvalidOperationException("EVO_PROFILE_SAVE");
        foreach (int threads in new[] { 1, 0 })
        {
            var state = Beyon2Reason.Helper.JsonHelper.Deserialize<EvolutionWorldState>(File.ReadAllText(path))!;
            var world = new EvolutionWorld(new EvolutionRules { PhotonPush = 10, StartingEntropySourceCount = 0 }, 1, populate: false) { MaximumThreads = threads };
            world.RestoreState(state);
            for (int block = 0; block < 8; block++)
            {
                var stopwatch = Stopwatch.StartNew();
                for (int tickIndex = 0; tickIndex < 250; tickIndex++)
                    world.AdvanceOneTick(EvolutionTestWorld.SecondsPerTick);
                var frameTimer = Stopwatch.StartNew();
                var buffer = new byte[world.FrameSizeInBytes()];
                for (int repeat = 0; repeat < 20; repeat++) world.WriteFrame(buffer, 0, false, 1, 30);
                double frameMs = frameTimer.Elapsed.TotalMilliseconds / 20;
                frameTimer.Restart();
                for (int repeat = 0; repeat < 20; repeat++) Beyon2Reason.Helper.JsonHelper.Serialize(world.GetStatistics());
                double statisticsMs = frameTimer.Elapsed.TotalMilliseconds / 20;
                TestContext.Out.WriteLine($"frame={frameMs:F2}ms statistics={statisticsMs:F2}ms");
                TestContext.Out.WriteLine($"threads={threads} tick={world.TickNumber} dots={world.DotCount} photons={world.PhotonCount} {stopwatch.Elapsed.TotalMilliseconds / 250:F2} ms/tick");
            }
        }
    }
}

[TestFixture]
public class EvolutionServiceProfile
{
    [Test, Explicit("Set EVO_PROFILE_SAVE to a copy of a save file")]
    public async Task LiveLoop()
    {
        string path = Environment.GetEnvironmentVariable("EVO_PROFILE_SAVE")!;
        var state = Beyon2Reason.Helper.JsonHelper.Deserialize<EvolutionWorldState>(File.ReadAllText(path))!;
        int threads = int.Parse(Environment.GetEnvironmentVariable("EVO_THREADS") ?? "0");
        using var service = new EvolutionService(new EvolutionRulesService(new EvolutionRules { PhotonPush = 10 }), threads);
        using var subscription = service.Subscribe();
        await service.RestoreStateAsync(state);
        foreach (int speed in new[] { 1, 8 })
        {
            service.SetSpeed(speed);
            long sequence = 0;
            var samples = new List<uint>();
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 4)
            {
                await service.WaitForFrameAsync(sequence, CancellationToken.None);
                if (!service.TryAcquireLatestFrame(sequence, out var lease)) continue;
                using (lease)
                {
                    sequence = lease.SequenceNumber;
                    samples.Add(BitConverter.ToUInt32(lease.Data.Span.Slice(24, 4)));
                }
            }
            samples.RemoveRange(0, Math.Min(5, samples.Count));
            TestContext.Out.WriteLine($"threads={threads} speed={speed} frames={samples.Count} serverTick avg={samples.Average(v => v) / 1000:F2}ms max={samples.Max() / 1000.0:F2}ms");
        }
    }
}
