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
