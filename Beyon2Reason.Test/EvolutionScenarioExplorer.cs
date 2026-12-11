using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>Not a test of correctness: runs the default world for a while and prints how it develops, so the numbers in evolutionRules.json can be tuned by looking.</summary>
[Explicit("Prints how a default world develops; used for tuning")]
[Category("Benchmark")]
public class EvolutionScenarioExplorer
{
    [TestCase(1, 30 * 600)]
    public void PrintHowTheDefaultWorldDevelops(int seed, int tickCount)
    {
        var world = new EvolutionWorld(new EvolutionRules(), seed);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        for (int tick = 1; tick <= tickCount; tick++)
        {
            world.AdvanceOneTick(1f / 30);
            if (tick % 300 != 0)
                continue;
            EvolutionStatistics statistics = world.GetStatistics();
            TestContext.Out.WriteLine(
                $"t={tick / 30,4}s orgs={statistics.Organisms,3} kinds={statistics.Species,3} dots={statistics.Dots,5} photons={statistics.Photons,5} " +
                $"plants={statistics.OrganismsWith["leaf"],3} mouths={statistics.OrganismsWith["mouth"],3} brains={statistics.OrganismsWith["brain"],3} " +
                $"births={statistics.Births} eaten={statistics.DeathsByEating} starved={statistics.DeathsByStarvation} old={statistics.DeathsByAge} gen={statistics.MaximumGeneration} " +
                $"energy={statistics.AverageEnergyFraction:F2} ms/tick={stopwatch.Elapsed.TotalMilliseconds / tick:F2}");
        }
    }
}

[Explicit("Prints how one grazer behaves near a plant")]
[Category("Benchmark")]
public class EvolutionGrazerExplorer
{
    [Test]
    public void PrintOneGrazerAmongPlants()
    {
        var rules = new EvolutionRules();
        var world = new EvolutionWorld(rules, 5, populate: false);
        var grazer = world.SpawnSeedOrganism("grazer", 450, 450);
        for (int plantIndex = 0; plantIndex < 3; plantIndex++)
            world.SpawnSeedOrganism("plant", 450 + 9 * (float)Math.Cos(plantIndex * 2.1), 450 + 9 * (float)Math.Sin(plantIndex * 2.1) + 6);
        for (int tick = 1; tick <= 30 * 60; tick++)
        {
            world.AdvanceOneTick(1f / 30);
            if (tick % 120 != 0) continue;
            if (false) TestContext.Out.WriteLine("  dots: " + string.Join(" ", grazer.Slots.Select(d => d == null ? "-" : $"{d.DotType}(a={d.Angle:F2},w={d.AngularVelocity:F2},v={d.VelocityX:F1},{d.VelocityY:F1},T={d.AppliedThrustX:F2},{d.AppliedThrustY:F2})")));
            TestContext.Out.WriteLine($"t={tick / 30}s grazerEnergy={grazer.Energy:F2} pos=({grazer.Core.PositionX:F0},{grazer.Core.PositionY:F0}) orgs={world.OrganismCount} dots={world.DotCount} alive={grazer.IsAlive} brainWorking={world.DescribeOrganism(grazer.Id).HasWorkingBrain}");
        }
    }
}
