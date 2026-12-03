using Beyon2Reason.Enums;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// Scripted numbers: a solar collector costs 155 metal and 0 energy with build time 2600; the commander has build power 300 and
/// build range 160, the construction vehicle 90 and 128, a nano turret 200 and 300, a vehicle plant 100.
/// A raider costs 70 metal and 900 energy with build time 1800. One second is 30 ticks.
/// </summary>
public class SimulationConstructionTests
{
    static int Solar => TypeIndex("solarCollector");

    static (SimulationWorld World, int CommanderIndex) WorldWithACommander(
        double metal = 500, double energy = 500, float commanderX = 500f, float commanderY = 500f)
    {
        var world = Create();
        world.SetResources(0, metal, energy);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, commanderX, commanderY);
        return (world, commanderIndex);
    }

    // ---- build time and cost ----

    [Test]
    public void ASolarCollector_IsBuiltInBuildTimeOverBuildPower_AndCostsExactlyItsPrice()
    {
        var (world, commanderIndex) = WorldWithACommander();

        var rejection = world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
        Advance(world, 255);
        float progressBefore = world.GetBuildProgress(siteIndex);
        Advance(world, 10);
        float progressAfter = world.GetBuildProgress(siteIndex);
        Advance(world, 35); // 300 ticks = ten seconds in all

        Assert.That(rejection, Is.EqualTo(OrderRejection.None));
        Assert.That(world.GetUnitTypeIndex(siteIndex), Is.EqualTo(Solar));
        Assert.That(progressBefore, Is.LessThan(1f), "2600 / 300 = 8.67 seconds = 260 ticks");
        Assert.That(progressAfter, Is.EqualTo(1f));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(500 + 20 - 155).Within(0.01), "income of ten seconds minus the price");
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(500 + 250 + 20 * (10 - 8.667)).Within(1.0), "the solar collector adds 20 per second once it is finished");
        Assert.That(world.GetEnergyIncomePerSecond(0), Is.EqualTo(45));
    }

    [Test]
    public void ASiteDoesNothing_UntilItIsCompleted()
    {
        var (world, commanderIndex) = WorldWithACommander();
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);

        Advance(world, 100);

        Assert.That(world.GetBuildProgress(siteIndex), Is.GreaterThan(0f).And.LessThan(1f));
        Assert.That(world.GetEnergyIncomePerSecond(0), Is.EqualTo(25), "only the commander so far");
    }

    [Test]
    public void AfterItIsDone_TheBuilderHasNoTargetAnyMore()
    {
        var (world, commanderIndex) = WorldWithACommander();
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out _);
        Assert.That(world.GetBuildTarget(commanderIndex), Is.GreaterThanOrEqualTo(0));

        Advance(world, 300);

        Assert.That(world.GetBuildTarget(commanderIndex), Is.EqualTo(-1));
    }

    // ---- stalls ----

    [Test]
    public void WithoutMetalInStock_TheProgressFollowsTheMetalIncome_AndTheStockNeverGoesNegative()
    {
        var (world, commanderIndex) = WorldWithACommander(metal: 0, energy: 500);
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);

        for (int second = 0; second < 30; second++)
        {
            Advance(world, 30);
            Assert.That(world.GetMetalStock(0), Is.GreaterThanOrEqualTo(0));
        }

        Assert.That(world.GetBuildProgress(siteIndex), Is.EqualTo(2.0 * 30 / 155).Within(0.01), "2 metal per second of 155 in all");
        Assert.That(world.GetMetalStock(0), Is.LessThan(0.1));
    }

    [Test]
    public void TheScarcerResourceSetsThePace()
    {
        // An extractor needs 50 metal and 500 energy. With plenty of metal, energy decides: 25 energy per second = 20 seconds.
        float spotX = Rules.MetalSpots[0].PositionX;
        float spotY = Rules.MetalSpots[0].PositionY;
        var (world, commanderIndex) = WorldWithACommander(metal: 500, energy: 0, commanderX: spotX + 20f, commanderY: spotY);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out int siteIndex);

        Advance(world, 300); // ten seconds
        float progressAtTenSeconds = world.GetBuildProgress(siteIndex);
        Advance(world, 330); // another eleven
        float progressAtTwentyOneSeconds = world.GetBuildProgress(siteIndex);

        Assert.That(progressAtTenSeconds, Is.EqualTo(0.5f).Within(0.01f));
        Assert.That(progressAtTwentyOneSeconds, Is.EqualTo(1f));
        Assert.That(world.GetEnergyStock(0), Is.GreaterThanOrEqualTo(0));
    }

    // ---- assisting ----

    [Test]
    public void AnAssistingBuilder_MakesItFaster()
    {
        int FinishTickWith(bool withAssistant)
        {
            var (world, commanderIndex) = WorldWithACommander();
            int vehicleIndex = world.AddUnit(TypeIndex("constructionVehicle"), 0, 520f, 540f);
            world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
            if (withAssistant)
                Assert.That(world.TryIssueAssistOrder(new[] { vehicleIndex }, siteIndex), Is.EqualTo(OrderRejection.None));

            for (int tick = 1; tick <= 400; tick++)
            {
                world.AdvanceOneTick(SecondsPerTick);
                if (world.GetBuildProgress(siteIndex) >= 1f)
                    return tick;
            }
            return int.MaxValue;
        }

        int tickWithoutHelp = FinishTickWith(false);
        int tickWithHelp = FinishTickWith(true);

        Assert.That(tickWithoutHelp, Is.InRange(259, 262), "2600 / 300 seconds");
        Assert.That(tickWithHelp, Is.InRange(199, 202), "2600 / 390 seconds");
    }

    [Test]
    public void ANanoTurretInRange_Helps_AndOneOutOfRangeDoesNot()
    {
        int FinishTickWith(float nanoTurretX)
        {
            var (world, commanderIndex) = WorldWithACommander();
            int nanoTurretIndex = world.AddUnit(TypeIndex("nanoTurret"), 0, nanoTurretX, 500f);
            world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
            Assert.That(world.TryIssueAssistOrder(new[] { nanoTurretIndex }, siteIndex), Is.EqualTo(OrderRejection.None));

            for (int tick = 1; tick <= 400; tick++)
            {
                world.AdvanceOneTick(SecondsPerTick);
                if (world.GetBuildProgress(siteIndex) >= 1f)
                    return tick;
            }
            return int.MaxValue;
        }

        Assert.That(FinishTickWith(540f), Is.InRange(155, 158), "2600 / 500 seconds");
        Assert.That(FinishTickWith(3000f), Is.InRange(259, 262), "a nano turret cannot walk, so it never gets in range");
    }

    // ---- walking to the site ----

    [Test]
    public void ABuilderThatIsFarAway_WalksToTheSite_AndThenBuilds()
    {
        var world = Create();
        world.SetResources(0, 500, 500);
        int vehicleIndex = world.AddUnit(TypeIndex("constructionVehicle"), 0, 100f, 100f);
        world.TryIssueBuildOrder(new[] { vehicleIndex }, Solar, 700f, 100f, out int siteIndex);

        Advance(world, 100);
        float progressWhileWalking = world.GetBuildProgress(siteIndex);
        Advance(world, 1400);

        Assert.That(progressWhileWalking, Is.EqualTo(0f), "3.3 seconds at 54 units per second is not far enough to be in range");
        Assert.That(world.GetBuildProgress(siteIndex), Is.EqualTo(1f));
        Assert.That(world.GetPositionX(vehicleIndex), Is.GreaterThan(400f));
    }

    [Test]
    public void ANewMoveOrder_StopsTheBuilding()
    {
        var (world, commanderIndex) = WorldWithACommander();
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
        Advance(world, 60);
        float progress = world.GetBuildProgress(siteIndex);

        world.IssueMoveOrder(new[] { commanderIndex }, 2000f, 2000f);
        Advance(world, 120);

        Assert.That(world.GetBuildTarget(commanderIndex), Is.EqualTo(-1));
        Assert.That(world.GetBuildProgress(siteIndex), Is.EqualTo(progress).Within(0.001f).And.LessThan(1f));
    }

    // ---- extractors and metal spots ----

    [Test]
    public void AnExtractor_SnapsToAFreeMetalSpot_AndTheSpotIsThenTaken()
    {
        float spotX = Rules.MetalSpots[0].PositionX;
        float spotY = Rules.MetalSpots[0].PositionY;
        var (world, commanderIndex) = WorldWithACommander(commanderX: spotX + 20f, commanderY: spotY);

        var first = world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX + 10f, spotY + 12f, out int siteIndex);
        var second = world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out _);

        Assert.That(first, Is.EqualTo(OrderRejection.None));
        Assert.That((world.GetPositionX(siteIndex), world.GetPositionY(siteIndex)), Is.EqualTo((spotX, spotY)));
        Assert.That(second, Is.EqualTo(OrderRejection.NotOnFreeMetalSpot));
    }

    [Test]
    public void ACompletedExtractor_AddsTheMetalOfItsSpot()
    {
        float spotX = Rules.MetalSpots[0].PositionX;
        float spotY = Rules.MetalSpots[0].PositionY;
        var (world, commanderIndex) = WorldWithACommander(metal: 500, energy: 1000, commanderX: spotX + 20f, commanderY: spotY);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("metalExtractor"), spotX, spotY, out _);

        Advance(world, 600);

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(2 + Rules.MetalSpots[0].MetalPerSecond));
        Assert.That(world.GetEnergyUpkeepPerSecond(0), Is.EqualTo(3));
    }

    // ---- rejections ----

    [Test]
    public void BuildOrders_AreRejected_WithAReason()
    {
        var (world, commanderIndex) = WorldWithACommander();
        var builders = new[] { commanderIndex };

        Assert.That(world.TryIssueBuildOrder(builders, 999, 520f, 500f, out _), Is.EqualTo(OrderRejection.UnknownUnitType));
        Assert.That(world.TryIssueBuildOrder(builders, Solar, -5f, 500f, out _), Is.EqualTo(OrderRejection.OutsideWorld));
        Assert.That(world.TryIssueBuildOrder(builders, TypeIndex("raider"), 520f, 500f, out _), Is.EqualTo(OrderRejection.NoBuilderCanDoIt), "a commander does not build units");
        Assert.That(world.TryIssueBuildOrder(new[] { 99 }, Solar, 520f, 500f, out _), Is.EqualTo(OrderRejection.NoBuilderCanDoIt));
        Assert.That(world.TryIssueBuildOrder(builders, TypeIndex("metalExtractor"), 2000f, 100f, out _), Is.EqualTo(OrderRejection.NotOnFreeMetalSpot));
        Assert.That(world.UnitCount, Is.EqualTo(1), "a rejected order creates no site");
    }

    [Test]
    public void OnlyBuildersOfTheSameTeam_TakePart()
    {
        var (world, commanderIndex) = WorldWithACommander();
        int enemyCommanderIndex = world.AddUnit(TypeIndex("commander"), 1, 600f, 500f);

        world.TryIssueBuildOrder(new[] { commanderIndex, enemyCommanderIndex }, Solar, 520f, 500f, out int siteIndex);

        Assert.That(world.GetBuildTarget(commanderIndex), Is.EqualTo(siteIndex));
        Assert.That(world.GetBuildTarget(enemyCommanderIndex), Is.EqualTo(-1));
        Assert.That(world.GetTeam(siteIndex), Is.EqualTo(0));
    }

    [Test]
    public void AssistOrders_AreRejected_WithAReason()
    {
        var (world, commanderIndex) = WorldWithACommander();
        int completedSolarIndex = world.AddUnit(Solar, 0, 600f, 500f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
        int enemyCommanderIndex = world.AddUnit(TypeIndex("commander"), 1, 700f, 500f);

        Assert.That(world.TryIssueAssistOrder(new[] { commanderIndex }, 99), Is.EqualTo(OrderRejection.UnitDoesNotExist));
        Assert.That(world.TryIssueAssistOrder(new[] { commanderIndex }, completedSolarIndex), Is.EqualTo(OrderRejection.TargetIsNotUnderConstruction));
        Assert.That(world.TryIssueAssistOrder(new[] { enemyCommanderIndex }, siteIndex), Is.EqualTo(OrderRejection.NoBuilderCanDoIt), "other team");
    }

    // ---- factories ----

    static (SimulationWorld World, int FactoryIndex) WorldWithAFactory(double metal = 500, double energy = 600)
    {
        var world = Create();
        world.SetResources(0, metal, energy);
        world.AddUnit(TypeIndex("commander"), 0, 3000f, 3000f); // for the income and the storage
        int factoryIndex = world.AddUnit(TypeIndex("vehiclePlant"), 0, 1000f, 1000f);
        return (world, factoryIndex);
    }

    [Test]
    public void AFactory_ProducesARaider_InBuildTimeOverBuildPower_AtTheExactCost()
    {
        var (world, factoryIndex) = WorldWithAFactory();
        var rejection = world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 1);

        Advance(world, 530);
        int unitCountBefore = world.UnitCount;
        Advance(world, 15); // 1800 / 100 = 18 seconds = 540 ticks

        Assert.That(rejection, Is.EqualTo(OrderRejection.None));
        Assert.That(unitCountBefore, Is.EqualTo(2));
        Assert.That(world.UnitCount, Is.EqualTo(3));

        int raiderIndex = 2;
        Assert.That(world.GetUnitTypeIndex(raiderIndex), Is.EqualTo(TypeIndex("raider")));
        Assert.That(world.GetTeam(raiderIndex), Is.EqualTo(0));
        Assert.That(world.GetBuildProgress(raiderIndex), Is.EqualTo(1f));
        Assert.That(world.GetPositionX(raiderIndex), Is.EqualTo(1000f));
        Assert.That(world.GetPositionY(raiderIndex), Is.EqualTo(1000f + 40f + 10f + 4f), "just below the factory");
        Assert.That(world.GetProductionQueueLength(factoryIndex), Is.EqualTo(0));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(500 + 2 * 18.17 - 70).Within(1.5));
        Assert.That(world.GetEnergyStock(0), Is.EqualTo(600 + 25 * 18.17 - 900).Within(2.0));
    }

    [Test]
    public void AFactory_WorksThroughItsQueue_OneAfterTheOther()
    {
        var (world, factoryIndex) = WorldWithAFactory(metal: 500, energy: 1000); // two raiders cost 1800 energy, the income adds 900
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 2);
        Assert.That(world.GetProductionQueueLength(factoryIndex), Is.EqualTo(2));

        Advance(world, 560);
        Assert.That(world.UnitCount, Is.EqualTo(3));
        Assert.That(world.GetProductionQueueLength(factoryIndex), Is.EqualTo(1));

        Advance(world, 540);
        Assert.That(world.UnitCount, Is.EqualTo(4));
        Assert.That(world.GetProductionQueueLength(factoryIndex), Is.EqualTo(0));
    }

    [Test]
    public void AFactoryWithoutEnergy_DoesNotProduce_AndNothingGoesNegative()
    {
        var world = Create();
        world.SetResources(0, 500, 0);
        int factoryIndex = world.AddUnit(TypeIndex("vehiclePlant"), 0, 1000f, 1000f); // no commander, so no income
        world.TryEnqueueProduction(factoryIndex, TypeIndex("raider"), 1);

        Advance(world, 600);

        Assert.That(world.UnitCount, Is.EqualTo(1));
        Assert.That(world.GetProductionProgress(factoryIndex), Is.EqualTo(0f));
        Assert.That(world.GetMetalStock(0), Is.EqualTo(500));
    }

    [Test]
    public void ProductionOrders_AreRejected_WithAReason()
    {
        var (world, factoryIndex) = WorldWithAFactory();
        int raiderTypeIndex = TypeIndex("raider");

        Assert.That(world.TryEnqueueProduction(99, raiderTypeIndex, 1), Is.EqualTo(OrderRejection.UnitDoesNotExist));
        Assert.That(world.TryEnqueueProduction(0, raiderTypeIndex, 1), Is.EqualTo(OrderRejection.NotAFactory), "the commander is not a factory");
        Assert.That(world.TryEnqueueProduction(factoryIndex, 999, 1), Is.EqualTo(OrderRejection.UnknownUnitType));
        Assert.That(world.TryEnqueueProduction(factoryIndex, Solar, 1), Is.EqualTo(OrderRejection.FactoryCannotBuildThat));
        Assert.That(world.TryEnqueueProduction(factoryIndex, raiderTypeIndex, 0), Is.EqualTo(OrderRejection.InvalidCount));
        Assert.That(world.TryEnqueueProduction(factoryIndex, raiderTypeIndex, 100), Is.EqualTo(OrderRejection.None));
        Assert.That(world.TryEnqueueProduction(factoryIndex, raiderTypeIndex, 1), Is.EqualTo(OrderRejection.QueueIsFull));
    }

    [Test]
    public void AFactoryUnderConstruction_CannotProduceYet()
    {
        var (world, commanderIndex) = WorldWithACommander();
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("vehiclePlant"), 560f, 500f, out int siteIndex);

        var rejection = world.TryEnqueueProduction(siteIndex, TypeIndex("raider"), 1);

        Assert.That(rejection, Is.EqualTo(OrderRejection.NotAFactory));
    }

    // ---- determinism ----

    static (ulong Hash, double Metal, double Energy, float Progress) RunScenario(int maximumDegreeOfParallelism)
    {
        var world = Create(maximumDegreeOfParallelism);
        world.StartGame();
        for (int vehicleNumber = 0; vehicleNumber < 20; vehicleNumber++)
            world.AddUnit(TypeIndex("constructionVehicle"), 0, 400f + vehicleNumber * 15f, 2000f);
        world.TryIssueBuildOrder(null, Solar, 800f, 2048f, out int siteIndex);
        world.TryIssueBuildOrder(new[] { 0 }, TypeIndex("vehiclePlant"), 700f, 2200f, out _);
        Advance(world, 600);
        return (world.ComputeStateHash(), world.GetMetalStock(0), world.GetEnergyStock(0), world.GetBuildProgress(siteIndex));
    }

    [Test]
    public void ConstructionAndEconomy_GiveTheSameResult_OnOneThreadAndOnEight_AndEveryTime()
    {
        var onOneThread = RunScenario(1);
        var onEightThreads = RunScenario(8);
        var again = RunScenario(1);

        Assert.That(onEightThreads, Is.EqualTo(onOneThread));
        Assert.That(again, Is.EqualTo(onOneThread));
        Assert.That(onOneThread.Progress, Is.EqualTo(1f), "the scenario really builds something");
    }
}
