using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>
/// Default rules: Commander respawn after 20 s, bounty 0.5 of its 2500 metal (1250), stock penalty 0.25; Dominance +1 per held metal spot
/// per second, +500 per Commander kill, +0.1 per destroyed metal cost, decay 0.002 per second, 10% lost when the Commander dies.
/// </summary>
public class EndlessLoopTests
{
    static int Raider => TypeIndex("raider");
    static int Commander => TypeIndex("commander");

    /// <summary>A world with plenty of storage, so a bounty is not cut off by the storage and can be checked to the unit.</summary>
    static SimulationWorld WorldWithBigStorage()
    {
        var rules = Rules with { BaseStorage = new ResourceAmount { Metal = 100_000, Energy = 100_000 } };
        return new SimulationWorld(1, 0, rules.MapWidth, rules.MapHeight, -1, Catalog, IdleBehavior.Stand, rules, combatEnabled: true);
    }

    static void AddRaiders(SimulationWorld world, int count, int team, float centerX, float centerY)
    {
        for (int raiderNumber = 0; raiderNumber < count; raiderNumber++)
            world.AddUnit(Raider, team, centerX + raiderNumber % 10 * 6f, centerY + raiderNumber / 10 * 6f);
    }

    /// <summary>Advances tick by tick until the unit is dead; returns the Dominance of the victim's team just before that tick.</summary>
    static double AdvanceUntilDead(SimulationWorld world, int unitIndex, int victimTeam, int maximumTicks = 3000)
    {
        double dominanceBefore = world.GetDominance(victimTeam);
        for (int tick = 0; tick < maximumTicks && world.IsAlive(unitIndex); tick++)
        {
            dominanceBefore = world.GetDominance(victimTeam);
            world.AdvanceOneTick(SecondsPerTick);
        }
        Assert.That(world.IsAlive(unitIndex), Is.False, "the Commander should have died");
        return dominanceBefore;
    }

    // ---- a Commander dies ----

    [Test]
    public void ADeadCommander_PaysTheKiller_CostsTheVictim_AndComesBackAfterTwentySeconds()
    {
        var world = WorldWithBigStorage();
        int commanderIndex = world.AddUnit(Commander, 1, 2000f, 2000f);
        world.AddUnit(TypeIndex("solarCollector"), 1, 3900f, 3900f); // team 1 has something else, so it returns at its start, not at the fallback
        world.SetResources(1, 1000, 1000);
        world.SetResources(0, 0, 0);
        AddRaiders(world, 40, 0, 1850f, 1990f); // about 150 away: in range of the Commander's laser and theirs

        double victimDominanceBefore = AdvanceUntilDead(world, commanderIndex, 1);

        Assert.That(world.GetMetalStock(0), Is.EqualTo(1250).Within(0.5), "the bounty: half of the Commander's 2500 metal");
        Assert.That(world.GetDominance(0), Is.EqualTo(500 + 0.1 * 2500).Within(1), "a Commander kill plus the destroyed metal cost");
        Assert.That(world.GetKillCount(0), Is.EqualTo(1));
        Assert.That(world.GetMetalStock(1), Is.InRange(730, 790), "75% of what it had (about 1000 plus a few seconds of income)");
        Assert.That(world.GetEnergyStock(1), Is.InRange(800, 950));
        Assert.That(world.GetDominance(1) / Math.Max(victimDominanceBefore, 1e-9), Is.InRange(0.89, 0.91), "10% of the Dominance is lost");
        Assert.That(world.IsRespawnPending(1), Is.True);
        Assert.That(world.GetRespawnSecondsLeft(1), Is.InRange(19.9, 20.0));
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(0).Within(1e-9), "no Commander, no income");

        Advance(world, 590); // 19.7 s: still waiting
        Assert.That(world.IsRespawnPending(1), Is.True);
        Advance(world, 15); // past 20 s
        Assert.That(world.IsRespawnPending(1), Is.False);
        Assert.That(world.GetMetalIncomePerSecond(1), Is.EqualTo(2).Within(1e-9), "the new Commander makes its 2 metal per second again");
        int newCommander = Enumerable.Range(0, world.UnitCount).First(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == Commander);
        Assert.That((world.GetPositionX(newCommander), world.GetPositionY(newCommander)), Is.EqualTo((3584f, 2048f)), "at the start position of team 1");
        Assert.That(world.GetHealth(newCommander), Is.EqualTo(3700f));
    }

    [Test]
    public void ATeamThatHasNothingLeft_ComesBackAtTheFallbackPosition_WithTheKit()
    {
        var world = CreateWithCombat();
        world.StartGame(); // one Commander per team and nothing else
        AddRaiders(world, 40, 0, 3450f, 2040f);
        int victimCommander = 1;
        Assert.That(world.GetTeam(victimCommander), Is.EqualTo(1));

        AdvanceUntilDead(world, victimCommander, 1);
        Assert.That(world.GetUnitTypeIndex(victimCommander) == Commander || !world.IsAlive(victimCommander), Is.True);
        Advance(world, 610);

        var fallback = Rules.TeamStarts.Single(teamStart => teamStart.TeamIndex == 1);
        int newCommander = Enumerable.Range(0, world.UnitCount).First(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == Commander);
        Assert.That((world.GetPositionX(newCommander), world.GetPositionY(newCommander)), Is.EqualTo((fallback.FallbackPositionX, fallback.FallbackPositionY)));
        var kitTypes = Enumerable.Range(0, world.UnitCount).Where(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1).Select(world.GetUnitTypeIndex).ToList();
        Assert.That(kitTypes, Does.Contain(TypeIndex("constructionVehicle")), "the fallback kit");
        Assert.That(world.GetEnergyStock(1), Is.GreaterThanOrEqualTo(Rules.FallbackStartKit.Resources.Energy - 1), "resources are raised to at least the kit");
        Assert.That(world.GetMetalStock(1), Is.GreaterThanOrEqualTo(Rules.FallbackStartKit.Resources.Metal - 1));
    }

    [Test]
    public void ATeamThatStillHasUnits_ComesBackAtItsStartPosition_WithoutTheKit()
    {
        var world = CreateWithCombat();
        world.StartGame();
        world.AddUnit(TypeIndex("solarCollector"), 1, 3900f, 3900f); // something far away that survives
        AddRaiders(world, 40, 0, 3450f, 2040f);

        AdvanceUntilDead(world, 1, 1);
        Advance(world, 610);

        int newCommander = Enumerable.Range(0, world.UnitCount).First(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == Commander);
        Assert.That((world.GetPositionX(newCommander), world.GetPositionY(newCommander)), Is.EqualTo((3584f, 2048f)));
        Assert.That(Enumerable.Range(0, world.UnitCount).Any(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == TypeIndex("constructionVehicle")), Is.False);
    }

    [Test]
    public void ACommanderThatDiesTwice_ComesBackTwice_NobodyIsEverEliminated()
    {
        var world = CreateWithCombat();
        world.StartGame();
        AddRaiders(world, 40, 0, 3450f, 2040f);
        AdvanceUntilDead(world, 1, 1);
        Advance(world, 700);
        int firstReturn = Enumerable.Range(0, world.UnitCount).First(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == Commander);

        // the raiders move to where the Commander came back and kill it again
        world.IssueMoveOrder(Enumerable.Range(2, 40).ToArray(), world.GetPositionX(firstReturn) - 100f, world.GetPositionY(firstReturn));
        AdvanceUntilDead(world, firstReturn, 1, 6000);
        Advance(world, 700);

        Assert.That(world.GetKillCount(0), Is.GreaterThanOrEqualTo(2));
        Assert.That(Enumerable.Range(0, world.UnitCount).Any(unitIndex => world.IsAlive(unitIndex) && world.GetTeam(unitIndex) == 1 && world.GetUnitTypeIndex(unitIndex) == Commander), Is.True);
    }

    // ---- Dominance ----

    [Test]
    public void HeldMetalSpots_GiveDominance_AgainstTheDecay()
    {
        var world = CreateWithCombat();
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.AddUnit(TypeIndex("metalExtractor"), 0, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);
        world.AddUnit(TypeIndex("metalExtractor"), 0, Rules.MetalSpots[1].PositionX, Rules.MetalSpots[1].PositionY);
        Assert.That(world.GetMetalSpotsHeld(0), Is.EqualTo(2));

        Advance(world, 1800); // 60 seconds

        // d' = 2 - 0.002 d  =>  d(60) = 1000 * (1 - e^-0.12) = 113.1
        Assert.That(world.GetDominance(0), Is.EqualTo(113.1).Within(1.5));
        Assert.That(world.GetDominance(1), Is.EqualTo(0));
    }

    [Test]
    public void Dominance_DecaysByTwoTenthsOfAPercentPerSecond_WhenNothingIsHeld()
    {
        var world = CreateWithCombat();
        world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        int extractorIndex = world.AddUnit(TypeIndex("metalExtractor"), 0, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);
        Advance(world, 3000); // 100 s of holding one spot: about 90.6
        double heldDominance = world.GetDominance(0);

        // the enemy takes the extractor out, from then on nothing is held
        world.AddUnit(Raider, 1, Rules.MetalSpots[0].PositionX + 100f, Rules.MetalSpots[0].PositionY);
        for (int tick = 0; tick < 900 && world.IsAlive(extractorIndex); tick++)
            world.AdvanceOneTick(SecondsPerTick);
        Assert.That(world.GetMetalSpotsHeld(0), Is.EqualTo(0));
        double afterTheLoss = world.GetDominance(0);
        Advance(world, 900); // 30 more seconds: times e^-0.06

        Assert.That(heldDominance, Is.EqualTo(500 * (1 - Math.Exp(-0.2))).Within(2), "one spot: d' = 1 - 0.002 d, so 500 * (1 - e^-0.2)");
        Assert.That(world.GetDominance(0) / afterTheLoss, Is.EqualTo(Math.Exp(-0.06)).Within(0.003));
    }

    [Test]
    public void TheNumberOfHeldSpots_FollowsTheExtractors()
    {
        var world = CreateWithCombat();
        int extractorIndex = world.AddUnit(TypeIndex("metalExtractor"), 1, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);
        Assert.That(world.GetMetalSpotsHeld(1), Is.EqualTo(1));
        world.AddUnit(Raider, 0, Rules.MetalSpots[0].PositionX - 100f, Rules.MetalSpots[0].PositionY);

        for (int tick = 0; tick < 900 && world.IsAlive(extractorIndex); tick++)
            world.AdvanceOneTick(SecondsPerTick);

        Assert.That(world.IsAlive(extractorIndex), Is.False);
        Assert.That(world.GetMetalSpotsHeld(1), Is.EqualTo(0));
    }

    [Test]
    public void DestroyingAnEnemyUnit_EarnsDominanceInProportionToItsMetalCost()
    {
        var world = CreateWithCombat();
        world.AddUnit(Raider, 0, 500f, 500f);
        int solarIndex = world.AddUnit(TypeIndex("solarCollector"), 1, 600f, 500f);
        for (int tick = 0; tick < 800 && world.IsAlive(solarIndex); tick++)
            world.AdvanceOneTick(SecondsPerTick);

        Assert.That(world.GetDominance(0), Is.EqualTo(0.1 * 155).Within(0.2));
        Assert.That(world.GetDominance(1), Is.EqualTo(0));
    }

    [Test]
    public void WithCombatOff_ThereIsNoDominanceAndNoRespawn()
    {
        var world = Create(); // no combat
        world.AddUnit(TypeIndex("metalExtractor"), 0, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);

        Advance(world, 600);

        Assert.That(world.GetMetalSpotsHeld(0), Is.EqualTo(1), "the economy still counts the spot");
        Assert.That(world.GetDominance(0), Is.EqualTo(0));
    }

    [Test]
    public void TheEconomyReport_CarriesDominance_TheRespawnCountdown_AndTheHeldSpots()
    {
        var world = CreateWithCombat();
        world.AddUnit(TypeIndex("metalExtractor"), 0, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);
        Advance(world, 300);

        var reports = world.GetTeamEconomyReports(2);

        Assert.That(reports[0].MetalSpotsHeld, Is.EqualTo(1));
        Assert.That(reports[0].Dominance, Is.GreaterThan(5));
        Assert.That(reports[0].RespawnSecondsLeft, Is.EqualTo(0));
        Assert.That(reports[1].Dominance, Is.EqualTo(0));
    }
}
