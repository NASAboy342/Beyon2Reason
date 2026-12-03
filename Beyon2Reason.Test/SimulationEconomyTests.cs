using Beyon2Reason.Enums;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// Scripted numbers: the commander makes +2 metal and +25 energy per second and stores 500 of each, the base storage is 500 of each,
/// a solar collector makes +20 energy, a metal extractor on a 2.0 metal spot makes +2 metal and costs 3 energy per second,
/// an energy converter turns 70 energy per second into 1 metal per second. One second is 30 ticks.
/// </summary>
public class SimulationEconomyTests
{
    const float LeftSpotX = 400f; // the first metal spot of team 0, worth 2.0 metal per second
    const float LeftSpotY = 1800f;

    [Test]
    public void WithoutAnyUnit_TheStockDoesNotChange()
    {
        var world = Create();
        world.SetResources(0, 100, 100);

        Advance(world, 300);

        Assert.That(world.GetMetalStock(0), Is.EqualTo(100));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(100));
    }

    [Test]
    public void ACommander_Makes2MetalAnd25EnergyPerSecond()
    {
        var world = Create();
        world.SetResources(0, 100, 100);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);

        Advance(world, 300); // ten seconds

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(2));
        Assert.That(world.GetEnergyIncomePerSecond(0), Is.EqualTo(25));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(120).Within(0.001));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(350).Within(0.001));
    }

    [Test]
    public void ACompletedSolarCollector_AddsItsEnergyIncome()
    {
        var world = Create();
        world.SetResources(0, 0, 0);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.AddUnit(TypeIndex("solarCollector"), 0, 600f, 500f);

        Advance(world, 300);

        Assert.That(world.GetEnergyIncomePerSecond(0), Is.EqualTo(45));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(450).Within(0.001));
    }

    [Test]
    public void AnExtractorOnAMetalSpot_MakesTheMetalOfTheSpot_AndCostsEnergyUpkeep()
    {
        var world = Create();
        world.SetResources(0, 0, 100);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.AddUnit(TypeIndex("metalExtractor"), 0, LeftSpotX, LeftSpotY);

        Advance(world, 300);

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(4), "2 from the commander and 2 from the spot");
        Assert.That(world.GetEnergyUpkeepPerSecond(0), Is.EqualTo(3));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(40).Within(0.001));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(100 + 22 * 10).Within(0.001), "25 income minus 3 upkeep for 10 seconds");
    }

    [Test]
    public void AnExtractorThatIsNotOnAMetalSpot_MakesNothing()
    {
        var world = Create();
        world.AddUnit(TypeIndex("metalExtractor"), 0, 2000f, 100f);

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(0));
    }

    [Test]
    public void ASecondExtractorOnTheSameSpot_MakesNothing()
    {
        var world = Create();
        world.AddUnit(TypeIndex("metalExtractor"), 0, LeftSpotX, LeftSpotY);
        world.AddUnit(TypeIndex("metalExtractor"), 0, LeftSpotX + 5f, LeftSpotY);

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(2));
    }

    [Test]
    public void TheStock_IsCutToTheStorage_AndTheOverflowIsLost()
    {
        var world = Create();
        world.SetResources(0, 900, 900);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);

        Advance(world, 300);

        Assert.That(world.GetMetalStorage(0), Is.EqualTo(1000), "500 base + 500 from the commander");
        Assert.That(world.GetMetalStock(0), Is.EqualTo(920).Within(0.001));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(1000), "900 + 250 would be 1150");
    }

    [Test]
    public void UpkeepThatTheIncomeCannotPay_DrainsTheStockToZero_NeverBelow()
    {
        var world = Create();
        world.SetResources(1, 0, 5);
        world.AddUnit(TypeIndex("metalExtractor"), 1, 4096f - LeftSpotX, LeftSpotY); // the mirrored spot of team 1

        Advance(world, 300);

        Assert.That(world.GetEnergyStock(1), Is.EqualTo(0));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(2), "extractors do not shut down without energy yet (a stub)");
    }

    [Test]
    public void AnEnergyConverter_TurnsEnergyIntoMetal_WhileItHasEnergy()
    {
        var world = Create();
        world.SetResources(0, 100, 1000);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.AddUnit(TypeIndex("energyConverter"), 0, 700f, 500f);

        Advance(world, 300);

        Assert.That(world.GetMetalStock(0), Is.EqualTo(100 + 20 + 10).Within(0.001), "commander income plus 1 per second from the converter");
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(1000 + 250 - 700).Within(0.001));
    }

    [Test]
    public void AnEnergyConverter_WithoutEnergy_DoesNothing()
    {
        var world = Create();
        world.SetResources(1, 0, 0);
        world.AddUnit(TypeIndex("energyConverter"), 1, 3000f, 500f);

        Advance(world, 300);

        Assert.That(world.GetMetalStock(1), Is.EqualTo(0));
    }

    [Test]
    public void TheTeams_HaveSeparateEconomies()
    {
        var world = Create();
        world.SetResources(0, 0, 0);
        world.SetResources(1, 0, 0);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);

        Advance(world, 300);

        Assert.That(world.GetMetalStock(0), Is.EqualTo(20).Within(0.001));
        Assert.That(world.GetMetalStock(1), Is.EqualTo(0));
    }

    [Test]
    public void WithoutGameRules_TheStorageIsUnlimited_AndThereAreNoMetalSpots()
    {
        var world = Create(withRules: false);
        world.SetResources(0, 5000, 5000);
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.AddUnit(TypeIndex("metalExtractor"), 0, LeftSpotX, LeftSpotY);

        Advance(world, 30);

        Assert.That(world.GetMetalStock(0), Is.GreaterThan(5000));
        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(2));
    }

    [Test]
    public void StartGame_PutsACommanderAtEachStart_WithTheStartingResources()
    {
        var world = Create();

        world.StartGame();

        Assert.That(world.UnitCount, Is.EqualTo(2));
        Assert.That(world.GetUnitTypeIndex(0), Is.EqualTo(TypeIndex("commander")));
        Assert.That((world.GetPositionX(0), world.GetPositionY(0)), Is.EqualTo((512f, 2048f)));
        Assert.That((world.GetPositionX(1), world.GetPositionY(1)), Is.EqualTo((4096f - 512f, 2048f)));
        Assert.That(world.GetTeam(1), Is.EqualTo(1));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(Rules.StartingResources.Metal));
        Assert.That(world.GetEnergyStock(1), Is.EqualTo(Rules.StartingResources.Energy));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(2));
    }

    [Test]
    public void StartGame_WithoutRulesOrDefinitions_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => Create(withRules: false).StartGame());
        Assert.Throws<InvalidOperationException>(() => new SimulationWorld(1, 10, 512f, 512f).StartGame());
    }

    [Test]
    public void SetResources_WithABadTeamOrNegativeAmounts_ThrowsArgumentException()
    {
        var world = Create();

        Assert.Throws<ArgumentException>(() => world.SetResources(-1, 0, 0));
        Assert.Throws<ArgumentException>(() => world.SetResources(256, 0, 0));
        Assert.Throws<ArgumentException>(() => world.SetResources(0, -1, 0));
        Assert.Throws<ArgumentException>(() => world.SetResources(0, 0, double.NaN));
    }

    [Test]
    public void AWorldWithoutADefinitionCatalog_HasNoEconomy_AndTheWanderingStillWorks()
    {
        var world = new SimulationWorld(1, 500, 512f, 512f);

        Advance(world, 30);

        Assert.That(world.GetMetalStock(0), Is.EqualTo(0));
        Assert.That(world.UnitCount, Is.EqualTo(500));
    }
}
