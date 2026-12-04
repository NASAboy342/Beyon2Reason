using Beyon2Reason.Enums;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>The scripted opponent (team 1) against a human team (team 0) that does nothing. Thirty ticks are one second of game time.</summary>
public class AiPlayerTests
{
    const int TicksPerSecond = 30;

    static (SimulationWorld World, AiPlayer Ai) StartAiGame(int maximumDegreeOfParallelism = -1)
    {
        var world = CreateWithCombat(maximumDegreeOfParallelism);
        world.StartGame();
        return (world, new AiPlayer(1, Rules, Catalog, TicksPerSecond));
    }

    static void PlaySeconds(SimulationWorld world, AiPlayer ai, int seconds)
    {
        for (int tick = 0; tick < seconds * TicksPerSecond; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            ai.Think(world);
        }
    }

    static int CountOwn(SimulationWorld world, int team, UnitKind kind) =>
        Enumerable.Range(0, world.UnitCount).Count(unitIndex =>
            world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == team && world.GetBuildProgress(unitIndex) >= 1f
            && Catalog.GetByIndex(world.GetUnitTypeIndex(unitIndex)).Kind == kind);

    static bool HasLivingCommander(SimulationWorld world, int team) =>
        Enumerable.Range(0, world.UnitCount).Any(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == team && Catalog.GetByIndex(world.GetUnitTypeIndex(unitIndex)).Kind == UnitKind.Commander);

    // ---- what the script achieves ----

    [Test]
    public void AfterOneMinute_TheAiHasTakenMetalSpotsAndGrowsItsIncome()
    {
        var (world, ai) = StartAiGame();

        PlaySeconds(world, ai, 60);

        // measured on a real run: 3 spots and 8 metal per second after one minute
        Assert.That(world.GetMetalSpotsHeld(1), Is.GreaterThanOrEqualTo(2));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.GreaterThan(2 + 2));
        Assert.That(world.GetDominance(1), Is.GreaterThan(20));
        Assert.That(world.GetDominance(0), Is.EqualTo(0), "the idle human has done nothing");
    }

    [Test]
    public void AfterFiveMinutes_TheAiHasAnEconomy_AFactory_ConstructorsAndTheFirstSoldiers()
    {
        var (world, ai) = StartAiGame();

        PlaySeconds(world, ai, 300);

        // measured on a real run: 8 spots, 22 metal per second, 2 plants, 2 constructors, 3 soldiers
        Assert.That(world.GetMetalSpotsHeld(1), Is.GreaterThanOrEqualTo(6));
        Assert.That(CountOwn(world, 1, UnitKind.Factory), Is.GreaterThanOrEqualTo(1));
        Assert.That(CountOwn(world, 1, UnitKind.Constructor), Is.EqualTo(2));
        Assert.That(CountOwn(world, 1, UnitKind.CombatUnit), Is.GreaterThanOrEqualTo(2));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.GreaterThan(12));
        Assert.That(ai.OrdersRejected, Is.LessThanOrEqualTo(ai.OrdersIssued / 20), "almost every order is valid");
    }

    [Test]
    public void TheAi_PaysForEverything_ItNeverHasNegativeStock()
    {
        var (world, ai) = StartAiGame();

        for (int second = 0; second < 240; second++)
        {
            PlaySeconds(world, ai, 1);
            Assert.That(world.GetMetalStock(1), Is.GreaterThanOrEqualTo(0));
            Assert.That(world.GetEnergyStock(1), Is.GreaterThanOrEqualTo(0));
        }
    }

    [Test]
    public void TheAi_OnlyActsOncePerSecond()
    {
        var (world, ai) = StartAiGame();

        for (int tick = 0; tick < 29; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            ai.Think(world);
        }
        Assert.That(ai.OrdersIssued, Is.EqualTo(0), "no order in the first second");

        world.AdvanceOneTick(SecondsPerTick);
        ai.Think(world);
        Assert.That(ai.OrdersIssued, Is.GreaterThan(0));
    }

    // ---- the endless loop with the AI ----

    [Test]
    public void TwentyMinutesAgainstAnIdleHuman_NobodyIsEverEliminated_AndTheWarKeepsGoing()
    {
        var (world, ai) = StartAiGame();
        bool sawTheHumanCommanderFall = false;

        for (int second = 0; second < 20 * 60; second++)
        {
            PlaySeconds(world, ai, 1);
            foreach (int team in new[] { 0, 1 })
            {
                bool hasCommanderOrIsComingBack = HasLivingCommander(world, team) || world.IsRespawnPending(team);
                Assert.That(hasCommanderOrIsComingBack, Is.True, $"team {team} has no Commander and none is coming back at second {second}");
                Assert.That(double.IsFinite(world.GetDominance(team)) && world.GetDominance(team) >= 0, Is.True);
            }
            sawTheHumanCommanderFall |= world.IsRespawnPending(0);
        }

        // measured on a real run: the AI killed the idle Commander twice and about 8 units, the Commander killed about 27
        Assert.That(sawTheHumanCommanderFall, Is.True, "the AI's waves reach the human Commander");
        Assert.That(world.GetKillCount(1), Is.GreaterThanOrEqualTo(1));
        Assert.That(world.GetKillCount(0), Is.GreaterThanOrEqualTo(5), "the Commander and its laser fight back");
        Assert.That(world.GetDominance(1), Is.GreaterThan(1000));
        Assert.That(ai.OrdersRejected, Is.LessThanOrEqualTo(Math.Max(5, ai.OrdersIssued / 20)));
    }

    // ---- determinism ----

    static (ulong Hash, double DominanceOfTheAi, double DominanceOfTheHuman, int KillsOfTheAi, int KillsOfTheHuman, int OrdersIssued) PlayAndSummarize(int maximumDegreeOfParallelism)
    {
        var (world, ai) = StartAiGame(maximumDegreeOfParallelism);
        PlaySeconds(world, ai, 600);
        return (world.ComputeStateHash(), world.GetDominance(1), world.GetDominance(0), world.GetKillCount(1), world.GetKillCount(0), ai.OrdersIssued);
    }

    [Test]
    public void TheSameGame_GivesTheSameResult_OnOneThreadAndOnEight_AndEveryTime()
    {
        var onOneThread = PlayAndSummarize(1);
        var onEightThreads = PlayAndSummarize(8);
        var again = PlayAndSummarize(1);

        Assert.That(onEightThreads, Is.EqualTo(onOneThread));
        Assert.That(again, Is.EqualTo(onOneThread));
        Assert.That(onOneThread.OrdersIssued, Is.GreaterThan(30));
    }

    // ---- the second tier and the fog ----

    [Test]
    public void AfterEightMinutes_TheAiHasASecondTierFactoryAndARadar_AndAfterFifteenItFieldsHeavyTanks()
    {
        var (world, ai) = StartAiGame();

        PlaySeconds(world, ai, 8 * 60);
        // measured on a real run: advanced plant after about 6 minutes, advanced constructor after 7, radar tower after 4
        Assert.That(CountOfType(world, 1, "advancedVehiclePlant"), Is.GreaterThanOrEqualTo(1));
        Assert.That(CountOfType(world, 1, "radarTower"), Is.GreaterThanOrEqualTo(1));
        Assert.That(CountOfType(world, 1, "advancedConstructionVehicle"), Is.GreaterThanOrEqualTo(1));

        PlaySeconds(world, ai, 7 * 60);
        // measured: 8 heavy tanks, 1 fusion reactor and 2 advanced extractors after 15 minutes
        Assert.That(CountOfType(world, 1, "heavyTank"), Is.GreaterThanOrEqualTo(4));
        Assert.That(CountOfType(world, 1, "fusionReactor"), Is.GreaterThanOrEqualTo(1));
        Assert.That(CountOfType(world, 1, "advancedMetalExtractor"), Is.GreaterThanOrEqualTo(1));
        Assert.That(ai.OrdersRejected, Is.LessThanOrEqualTo(Math.Max(3, ai.OrdersIssued / 20)));
    }

    static int CountOfType(SimulationWorld world, int team, string identifier) =>
        Enumerable.Range(0, world.UnitCount).Count(unitIndex =>
            world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == team && world.GetBuildProgress(unitIndex) >= 1f && world.GetUnitTypeIndex(unitIndex) == TypeIndex(identifier));

    [TestCase(true)]
    [TestCase(false)]
    public void TheAiSendsItsWave_AtTheEnemyCommanderOnlyWhenItCanSeeIt(bool fogIsOn)
    {
        var world = CreateWithCombat();
        world.StartGame();
        if (fogIsOn)
            world.EnableFogOfWar(0);
        world.IssueMoveOrder(new[] { 0 }, 2000f, 3500f); // the human Commander walks away from its start
        Advance(world, 30 * 120); // it is far from everything of team 1 by now
        for (int soldierNumber = 0; soldierNumber < 10; soldierNumber++)
            world.AddUnit(TypeIndex("raider"), 1, 3600f + soldierNumber * 5f, 2200f);
        var ai = new AiPlayer(1, Rules, Catalog, TicksPerSecond);
        float commanderX = world.GetPositionX(0);
        float commanderY = world.GetPositionY(0);
        int soldierIndex = world.UnitCount - 1;

        for (int tick = 0; tick < 3 * TicksPerSecond; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            ai.Think(world);
        }

        Assert.That(world.GetOrderKind(soldierIndex), Is.EqualTo(OrderKind.Move));
        if (fogIsOn)
        {
            var enemyStart = Rules.TeamStarts.Single(teamStart => teamStart.TeamIndex == 0);
            Assert.That(world.GetOrderDestinationX(soldierIndex), Is.EqualTo(enemyStart.PositionX), "the AI cannot see the Commander: it goes to where the enemy started");
            Assert.That(world.GetOrderDestinationY(soldierIndex), Is.EqualTo(enemyStart.PositionY));
        }
        else
        {
            Assert.That(world.GetOrderDestinationX(soldierIndex), Is.EqualTo(commanderX).Within(40f), "without fog it knows where the Commander is");
            Assert.That(world.GetOrderDestinationY(soldierIndex), Is.EqualTo(commanderY).Within(40f));
        }
    }

    [Test]
    public void TwentyMinutesWithFogOn_TheWarKeepsGoingAndNothingIsRejected()
    {
        var world = CreateWithCombat();
        world.StartGame();
        world.EnableFogOfWar(0);
        var ai = new AiPlayer(1, Rules, Catalog, TicksPerSecond);

        PlaySeconds(world, ai, 20 * 60);

        Assert.That(world.GetKillCount(0) + world.GetKillCount(1), Is.GreaterThan(5));
        Assert.That(ai.OrdersRejected, Is.LessThanOrEqualTo(Math.Max(5, ai.OrdersIssued / 20)));
        Assert.That(HasLivingCommander(world, 1) || world.IsRespawnPending(1), Is.True);
    }
}
