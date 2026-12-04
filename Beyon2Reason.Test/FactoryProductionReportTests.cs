using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// What a factory shows the player. A raider costs 70 metal and 900 energy with build time 1800; the vehicle plant has build power 100,
/// so one raider takes 18 seconds (540 ticks) when the team can pay.
/// </summary>
public class FactoryProductionReportTests
{
    static (SimulationWorld World, int FactoryIndex) WorldWithAPlant(double metal = 500, double energy = 1000)
    {
        var world = Create();
        world.SetResources(0, metal, energy);
        world.AddUnit(TypeIndex("commander"), 0, 3000f, 3000f); // for the income and the storage
        int factoryIndex = world.AddUnit(TypeIndex("vehiclePlant"), 0, 500f, 500f);
        return (world, factoryIndex);
    }

    [Test]
    public void AnIdleFactory_HasNoReport()
    {
        var (world, _) = WorldWithAPlant();

        Assert.That(world.GetFactoryProductionReports(0), Is.Empty);
    }

    [Test]
    public void TheReport_NamesTheCurrentUnit_TheProgress_AndTheQueueAsRuns()
    {
        var (world, factoryIndex) = WorldWithAPlant();
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 2);
        world.TryEnqueueProduction(factoryIndex, TypeIndex("artilleryTank"), 1);
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 1);

        Advance(world, 270); // half of the first raider
        var report = world.GetFactoryProductionReports(0).Single();

        Assert.That(report.UnitIndex, Is.EqualTo(factoryIndex));
        Assert.That(report.CurrentUnitTypeIdentifier, Is.EqualTo("raider"));
        Assert.That(report.Progress, Is.EqualTo(0.5f).Within(0.02f));
        Assert.That(report.SecondsLeft, Is.EqualTo(9f).Within(0.6f));
        Assert.That(report.IsWaitingForResources, Is.False);
        Assert.That(report.Queue.Select(run => (run.UnitTypeIdentifier, run.Count)),
            Is.EqualTo(new[] { ("raider", 2), ("artilleryTank", 1), ("raider", 1) }));
    }

    [Test]
    public void WhenAUnitIsFinished_TheQueueShrinks_AndTheProgressStartsOver()
    {
        var (world, factoryIndex) = WorldWithAPlant();
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 2);

        Advance(world, 560);
        var report = world.GetFactoryProductionReports(0).Single();

        Assert.That(report.Queue.Single().Count, Is.EqualTo(1));
        Assert.That(report.Progress, Is.LessThan(0.1f));
    }

    [Test]
    public void WithoutEnergy_TheFactoryReportsThatItWaitsForResources()
    {
        var (world, factoryIndex) = WorldWithAPlant(metal: 500, energy: 0);
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 1);

        Advance(world, 60);
        var report = world.GetFactoryProductionReports(0).Single();

        Assert.That(report.IsWaitingForResources, Is.True, "the Commander's 25 energy per second cannot pay 900 energy in 18 seconds");
    }

    [Test]
    public void OnlyTheFactoriesOfTheAskedTeamAreReported()
    {
        var (world, factoryIndex) = WorldWithAPlant();
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 1);

        Assert.That(world.GetFactoryProductionReports(1), Is.Empty);
        Assert.That(world.GetFactoryProductionReports(0), Has.Count.EqualTo(1));
    }

    [Test]
    public void OnTheWire_TheReportIsCamelCaseJson()
    {
        var (world, factoryIndex) = WorldWithAPlant();
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 3);
        Advance(world, 30);

        var json = Newtonsoft.Json.Linq.JObject.Parse(Beyon2Reason.Helper.JsonHelper.Serialize(new { type = "production", factories = world.GetFactoryProductionReports(0) }));
        var factory = json["factories"]![0]!;

        Assert.That((int)factory["unitIndex"]!, Is.EqualTo(factoryIndex));
        Assert.That((string?)factory["currentUnitTypeIdentifier"], Is.EqualTo("raider"));
        Assert.That((bool)factory["isWaitingForResources"]!, Is.False);
        Assert.That((int)factory["queue"]![0]!["count"]!, Is.EqualTo(3));
        Assert.That((string?)factory["queue"]![0]!["unitTypeIdentifier"], Is.EqualTo("raider"));
    }
}
