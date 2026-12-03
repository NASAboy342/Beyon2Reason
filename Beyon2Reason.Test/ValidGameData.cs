using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>A tiny valid set of unit definitions and rules that the validation tests change one detail of.</summary>
public static class ValidGameData
{
    public static UnitDefinition Commander() => new()
    {
        Identifier = "commander", Name = "Commander", Kind = UnitKind.Commander,
        Health = 1000, Speed = 30, TurnRate = 2, Radius = 12, MetalCost = 2000, EnergyCost = 20000, BuildTime = 30000,
        BuildPower = 300, BuildRange = 160, SightRange = 400,
        BuildList = new[] { "solarCollector", "raider" },
    };

    public static UnitDefinition SolarCollector() => new()
    {
        Identifier = "solarCollector", Name = "Solar Collector", Kind = UnitKind.Building,
        Health = 300, Radius = 20, MetalCost = 150, EnergyCost = 0, BuildTime = 2600, EnergyIncomePerSecond = 20,
    };

    public static UnitDefinition Raider() => new()
    {
        Identifier = "raider", Name = "Raider", Kind = UnitKind.CombatUnit,
        Health = 300, Speed = 100, TurnRate = 4, Radius = 10, MetalCost = 70, EnergyCost = 900, BuildTime = 1800, SightRange = 400,
        Weapons = new[] { Weapon() },
    };

    public static WeaponDefinition Weapon() => new()
    {
        Name = "Light laser", Damage = 25, Range = 220, ReloadSeconds = 0.8f, SplashRadius = 0, ProjectileSpeed = 800,
    };

    public static List<UnitDefinition> UnitDefinitions() => new() { Commander(), SolarCollector(), Raider() };

    public static IUnitDefinitionCatalog Catalog() => new UnitDefinitionCatalog(UnitDefinitions());

    public static GameRules Rules() => new()
    {
        MapWidth = 1000, MapHeight = 1000,
        TeamStarts = new[]
        {
            new TeamStart { TeamIndex = 0, PositionX = 100, PositionY = 500, FallbackPositionX = 50, FallbackPositionY = 50 },
            new TeamStart { TeamIndex = 1, PositionX = 900, PositionY = 500, FallbackPositionX = 950, FallbackPositionY = 50 },
        },
        StartingResources = new ResourceAmount { Metal = 1000, Energy = 1000 },
        MetalSpots = new[]
        {
            new MetalSpot { PositionX = 200, PositionY = 500, MetalPerSecond = 2 },
            new MetalSpot { PositionX = 800, PositionY = 500, MetalPerSecond = 2 },
        },
        CommanderRespawn = new CommanderRespawnRules { DelaySeconds = 20, StockPenaltyFraction = 0.25f, BountyFraction = 0.5f },
        Dominance = new DominanceSettings
        {
            PointsPerMetalSpotPerSecond = 1, PointsPerCommanderKill = 500, PointsPerDestroyedMetalCost = 0.1f, DecayFractionPerSecond = 0.002f,
        },
        FallbackStartKit = new FallbackStartKit
        {
            Resources = new ResourceAmount { Metal = 300, Energy = 1000 },
            UnitIdentifiers = new[] { "raider" },
        },
    };
}
