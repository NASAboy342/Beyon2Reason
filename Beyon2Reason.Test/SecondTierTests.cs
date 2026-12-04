using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;
using static Beyon2Reason.Test.EconomyTestWorld;

namespace Beyon2Reason.Test;

/// <summary>The second tier (more unit types) and the nano turret that helps on its own.</summary>
public class SecondTierTests
{
    // ---- data ----

    [Test]
    public void TheNewTypes_ArePartOfTheCatalog_InTheOrderTheyWereAppended()
    {
        var identifiers = Catalog.UnitDefinitions.Skip(11).Select(unitDefinition => unitDefinition.Identifier).ToList();

        Assert.That(identifiers, Is.EqualTo(new[] { "radarTower", "fusionReactor", "advancedMetalExtractor", "advancedVehiclePlant", "advancedConstructionVehicle", "heavyTank" }));
        Assert.That(Catalog.UnitDefinitions.Count(unitDefinition => unitDefinition.TechLevel == 2), Is.EqualTo(5));
    }

    [Test]
    public void TheAdvancedExtractor_CostsAndYieldsWhatTheReferenceNumbersSay()
    {
        var advanced = Catalog.GetByIdentifier("advancedMetalExtractor");

        Assert.That((advanced.MetalCost, advanced.EnergyCost, advanced.BuildTime), Is.EqualTo((620f, 7700f, 14900f)));
        Assert.That(advanced.MetalSpotMultiplier, Is.EqualTo(4f), "four times the metal of the first tier");
        Assert.That(advanced.EnergyUpkeepPerSecond, Is.EqualTo(20f));
    }

    [Test]
    public void AnAdvancedExtractorOnASpot_MakesFourTimesTheMetal()
    {
        var world = Create();
        world.AddUnit(TypeIndex("advancedMetalExtractor"), 0, Rules.MetalSpots[0].PositionX, Rules.MetalSpots[0].PositionY);

        Assert.That(world.GetMetalIncomePerSecond(0), Is.EqualTo(4 * Rules.MetalSpots[0].MetalPerSecond));
        Assert.That(world.GetMetalSpotsHeld(0), Is.EqualTo(1));
    }

    [Test]
    public void ARadarTower_SeesLittleAndDetectsFar()
    {
        var radar = Catalog.GetByIdentifier("radarTower");

        Assert.That(radar.RadarRange, Is.EqualTo(1500f));
        Assert.That(radar.SightRange, Is.LessThan(radar.RadarRange / 5));
        Assert.That(radar.EnergyUpkeepPerSecond, Is.GreaterThan(0));
        Assert.That(Catalog.UnitDefinitions.Where(unitDefinition => unitDefinition.Identifier != "radarTower").All(unitDefinition => unitDefinition.RadarRange == 0), Is.True);
    }

    [Test]
    public void TheHeavyTank_IsTheStrongestFighter()
    {
        var heavy = Catalog.GetByIdentifier("heavyTank");

        foreach (var other in Catalog.UnitDefinitions.Where(unitDefinition => unitDefinition.Kind == UnitKind.CombatUnit && unitDefinition.Identifier != "heavyTank"))
        {
            Assert.That(heavy.Health, Is.GreaterThan(other.Health), other.Identifier);
            Assert.That(heavy.MetalCost, Is.GreaterThan(other.MetalCost), other.Identifier);
        }
    }

    [Test]
    public void TheFirstTierConstructor_BuildsTheSecondTierFactory_ButNotTheOtherWayRound()
    {
        Assert.That(Catalog.GetByIdentifier("constructionVehicle").BuildList, Does.Contain("advancedVehiclePlant"));
        Assert.That(Catalog.GetByIdentifier("commander").BuildList, Does.Not.Contain("advancedVehiclePlant"));
        Assert.That(Catalog.GetByIdentifier("advancedVehiclePlant").BuildList, Is.EquivalentTo(new[] { "advancedConstructionVehicle", "heavyTank" }));
        Assert.That(Catalog.GetByIdentifier("advancedConstructionVehicle").BuildList, Does.Contain("advancedMetalExtractor"));
    }

    [Test]
    public void ANegativeRadarRange_IsRefused()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with { RadarRange = -1 };

        var exception = Assert.Throws<InvalidOperationException>(() => new UnitDefinitionCatalog(unitDefinitions));

        Assert.That(exception!.Message, Does.Contain("radarRange cannot be negative"));
    }

    [Test]
    public void MoreThan256UnitTypes_AreRefused_TheTypeIndexHasEightBitsOnTheWire()
    {
        var unitDefinitions = new List<UnitDefinition> { ValidGameData.Commander(), ValidGameData.Raider() with { Identifier = "raider" } };
        for (int number = 0; number < 256; number++)
            unitDefinitions.Add(ValidGameData.SolarCollector() with { Identifier = $"solar{number}" });
        unitDefinitions[0] = ValidGameData.Commander() with { BuildList = new[] { "raider" } };

        var exception = Assert.Throws<InvalidOperationException>(() => new UnitDefinitionCatalog(unitDefinitions));

        Assert.That(exception!.Message, Does.Contain("at most 256 unit definitions"));
    }

    [Test]
    public void TheTypeIndexOnTheWire_HasEightBits_AndTheNewFlagsDoNotOverlapTheOldOnes()
    {
        uint meta = 7u | (255u << SnapshotLayout.UnitTypeShift) | SnapshotLayout.RadarDotFlag | (40u << SnapshotLayout.FractionShift);

        Assert.That(SnapshotLayout.UnitTypeOf(meta), Is.EqualTo(255u));
        Assert.That(SnapshotLayout.TeamOf(meta), Is.EqualTo(7u));
        Assert.That(SnapshotLayout.IsRadarDot(meta), Is.True);
        Assert.That(SnapshotLayout.IsHidden(meta), Is.False);
        Assert.That(SnapshotLayout.FractionOf(meta), Is.EqualTo(40u));
        Assert.That(new[] { SnapshotLayout.RadarDotFlag, SnapshotLayout.HiddenFlag, SnapshotLayout.UnderConstructionFlag, SnapshotLayout.DeadFlag, 0xFFu << 8, 0x3Fu << 24, 0xFFu }
            .Aggregate((combined: 0u, overlap: false), (state, bits) => (state.combined | bits, state.overlap || (state.combined & bits) != 0)).overlap, Is.False);
    }

    // ---- nano turret ----

    static int Solar => TypeIndex("solarCollector");

    static int FinishTick(SimulationWorld world, int siteIndex, int maximumTicks = 600)
    {
        for (int tick = 1; tick <= maximumTicks; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            if (world.GetBuildProgress(siteIndex) >= 1f)
                return tick;
        }
        return int.MaxValue;
    }

    static (SimulationWorld World, int CommanderIndex, int SiteIndex) CommanderBuildingASolarCollector(Action<SimulationWorld>? addOthers = null)
    {
        var world = Create();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        addOthers?.Invoke(world);
        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);
        return (world, commanderIndex, siteIndex);
    }

    [Test]
    public void ANanoTurretInRange_HelpsWithoutAnyOrder()
    {
        var (world, _, siteIndex) = CommanderBuildingASolarCollector(world => world.AddUnit(TypeIndex("nanoTurret"), 0, 560f, 500f));

        int finishTick = FinishTick(world, siteIndex);

        // 2600 / (300 + 200) = 5.2 s = 156 ticks, plus up to 10 ticks until the turret looks around
        Assert.That(finishTick, Is.InRange(156, 170));
    }

    [Test]
    public void WithoutANanoTurret_TheSameSiteTakesLonger()
    {
        var (world, _, siteIndex) = CommanderBuildingASolarCollector();

        Assert.That(FinishTick(world, siteIndex), Is.InRange(259, 262));
    }

    [Test]
    public void ANanoTurretOutOfRange_OrOfAnotherTeam_DoesNotHelp()
    {
        var (farWorld, _, farSite) = CommanderBuildingASolarCollector(world => world.AddUnit(TypeIndex("nanoTurret"), 0, 1500f, 500f));
        var (enemyWorld, _, enemySite) = CommanderBuildingASolarCollector(world => world.AddUnit(TypeIndex("nanoTurret"), 1, 560f, 500f));

        Assert.That(FinishTick(farWorld, farSite), Is.InRange(259, 262), "1000 away: the build range is 300");
        Assert.That(FinishTick(enemyWorld, enemySite), Is.InRange(259, 262), "it belongs to the other team");
    }

    [Test]
    public void ANanoTurret_GoesOnToTheNextSite_WhenTheFirstIsDone()
    {
        var (world, commanderIndex, firstSite) = CommanderBuildingASolarCollector(world => world.AddUnit(TypeIndex("nanoTurret"), 0, 560f, 500f));
        FinishTick(world, firstSite);

        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("windTurbine"), 520f, 540f, out int secondSite);
        int finishTick = FinishTick(world, secondSite);

        // wind turbine: 1600 / (300 + 200) = 3.2 s = 96 ticks, plus up to 10 ticks to be noticed
        Assert.That(finishTick, Is.InRange(96, 112));
    }

    [Test]
    public void SeveralNanoTurrets_AddUp()
    {
        var (world, _, siteIndex) = CommanderBuildingASolarCollector(world =>
        {
            world.AddUnit(TypeIndex("nanoTurret"), 0, 560f, 500f);
            world.AddUnit(TypeIndex("nanoTurret"), 0, 480f, 540f);
        });

        // 2600 / (300 + 200 + 200) = 3.7 s = 111 ticks
        Assert.That(FinishTick(world, siteIndex), Is.InRange(111, 125));
    }

    [Test]
    public void ANanoTurret_ThatIsStillASite_DoesNotHelpYet()
    {
        var world = Create();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        world.TryIssueBuildOrder(new[] { commanderIndex }, TypeIndex("nanoTurret"), 560f, 500f, out int nanoSite);

        for (int tick = 0; tick < 100; tick++)
        {
            world.AdvanceOneTick(SecondsPerTick);
            Assert.That(world.GetBuildTarget(nanoSite), Is.EqualTo(-1), "a nano turret under construction builds nothing");
        }
    }

    [Test]
    public void ADestroyedNanoTurret_IsForgotten_AndNothingBreaks()
    {
        var world = CreateWithCombat();
        world.SetResources(0, 500, 500);
        int commanderIndex = world.AddUnit(TypeIndex("commander"), 0, 500f, 500f);
        int nanoIndex = world.AddUnit(TypeIndex("nanoTurret"), 0, 560f, 500f);
        world.AddUnit(TypeIndex("raider"), 1, 660f, 500f);
        for (int tick = 0; tick < 3000 && world.IsAlive(nanoIndex); tick++)
            world.AdvanceOneTick(SecondsPerTick);

        world.TryIssueBuildOrder(new[] { commanderIndex }, Solar, 520f, 500f, out int siteIndex);

        Assert.DoesNotThrow(() => FinishTick(world, siteIndex, 400));
    }
}
