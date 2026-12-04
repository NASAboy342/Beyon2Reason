using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>Checks the real data files that ship with the game (read-only, nothing is written).</summary>
public class ShippedGameDataTests
{
    private IUnitDefinitionCatalog _unitDefinitionCatalog = null!;
    private IGameRulesService _gameRulesService = null!;

    [OneTimeSetUp]
    public void LoadShippedFiles()
    {
        var catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
        _unitDefinitionCatalog = catalog;
        _gameRulesService = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), catalog);
    }

    [Test]
    public void UnitDefinitions_HaveTheSeventeenTypes_ElevenStarterOnesAndSixOfTheSecondTier()
    {
        Assert.That(_unitDefinitionCatalog.Count, Is.EqualTo(17));
        Assert.That(_unitDefinitionCatalog.GetByIndex(0).Kind, Is.EqualTo(UnitKind.Commander));
    }

    [Test]
    public void UnitDefinitions_EveryBuildListTargetExists()
    {
        foreach (var unitDefinition in _unitDefinitionCatalog.UnitDefinitions)
        {
            foreach (string buildIdentifier in unitDefinition.BuildList)
            {
                Assert.That(_unitDefinitionCatalog.TryGetByIdentifier(buildIdentifier, out _), Is.True,
                    $"{unitDefinition.Identifier} builds '{buildIdentifier}', which does not exist");
            }
        }
    }

    [Test]
    public void UnitDefinitions_AllCostsAndBuildTimesArePositive()
    {
        foreach (var unitDefinition in _unitDefinitionCatalog.UnitDefinitions)
        {
            Assert.That(unitDefinition.MetalCost, Is.GreaterThan(0), unitDefinition.Identifier);
            Assert.That(unitDefinition.BuildTime, Is.GreaterThan(0), unitDefinition.Identifier);
            Assert.That(unitDefinition.EnergyCost, Is.GreaterThanOrEqualTo(0), unitDefinition.Identifier);
        }
    }

    [Test]
    public void UnitDefinitions_HaveExactlyOneCommander()
    {
        Assert.That(_unitDefinitionCatalog.UnitDefinitions.Count(unitDefinition => unitDefinition.Kind == UnitKind.Commander), Is.EqualTo(1));
    }

    [Test]
    public void UnitDefinitions_EveryTypeExceptTheCommanderCanBeBuiltBySomeone()
    {
        var buildableIdentifiers = _unitDefinitionCatalog.UnitDefinitions
            .SelectMany(unitDefinition => unitDefinition.BuildList)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var unitDefinition in _unitDefinitionCatalog.UnitDefinitions.Where(unitDefinition => unitDefinition.Kind != UnitKind.Commander))
        {
            Assert.That(buildableIdentifiers, Does.Contain(unitDefinition.Identifier), $"nobody can build {unitDefinition.Identifier}");
        }
    }

    [Test]
    public void UnitDefinitions_FollowTheBeyondAllReasonReferenceNumbers()
    {
        var constructionVehicle = _unitDefinitionCatalog.GetByIdentifier("constructionVehicle");
        Assert.That((constructionVehicle.MetalCost, constructionVehicle.EnergyCost, constructionVehicle.BuildTime), Is.EqualTo((135f, 1950f, 4050f)));
        Assert.That(constructionVehicle.Health, Is.EqualTo(1380f));
        Assert.That(constructionVehicle.BuildPower, Is.EqualTo(90f));

        var metalExtractor = _unitDefinitionCatalog.GetByIdentifier("metalExtractor");
        Assert.That((metalExtractor.MetalCost, metalExtractor.EnergyCost, metalExtractor.BuildTime), Is.EqualTo((50f, 500f, 1800f)));
        Assert.That(_unitDefinitionCatalog.GetByIdentifier("energyConverter").ConvertsEnergyToMetal!.EnergyPerSecond, Is.EqualTo(70f));
    }

    [Test]
    public void Map_IsFourThousandNinetySixSquare_AndStartsAreInside()
    {
        var gameRules = _gameRulesService.Rules;

        Assert.That((gameRules.MapWidth, gameRules.MapHeight), Is.EqualTo((4096f, 4096f)));
        foreach (var teamStart in gameRules.TeamStarts)
        {
            Assert.That(teamStart.PositionX, Is.InRange(0f, gameRules.MapWidth));
            Assert.That(teamStart.PositionY, Is.InRange(0f, gameRules.MapHeight));
        }
    }

    [Test]
    public void Map_EachSideHasBetweenEightAndTwelveMetalSpots()
    {
        var gameRules = _gameRulesService.Rules;
        float centerX = gameRules.MapWidth / 2;

        Assert.That(gameRules.MetalSpots.Count(metalSpot => metalSpot.PositionX < centerX), Is.InRange(8, 12));
        Assert.That(gameRules.MetalSpots.Count(metalSpot => metalSpot.PositionX > centerX), Is.InRange(8, 12));
    }

    [Test]
    public void Map_IsMirrorSymmetricAroundTheVerticalCenterLine()
    {
        var gameRules = _gameRulesService.Rules;

        foreach (var metalSpot in gameRules.MetalSpots)
        {
            float mirroredPositionX = gameRules.MapWidth - metalSpot.PositionX;
            Assert.That(gameRules.MetalSpots.Any(otherSpot =>
                    otherSpot.PositionX == mirroredPositionX && otherSpot.PositionY == metalSpot.PositionY && otherSpot.MetalPerSecond == metalSpot.MetalPerSecond),
                Is.True, $"the metal spot at ({metalSpot.PositionX}, {metalSpot.PositionY}) has no mirrored partner");
        }

        var firstStart = gameRules.TeamStarts[0];
        var secondStart = gameRules.TeamStarts[1];
        Assert.That(secondStart.PositionX, Is.EqualTo(gameRules.MapWidth - firstStart.PositionX));
        Assert.That(secondStart.PositionY, Is.EqualTo(firstStart.PositionY));
        Assert.That(secondStart.FallbackPositionX, Is.EqualTo(gameRules.MapWidth - firstStart.FallbackPositionX));
        Assert.That(secondStart.FallbackPositionY, Is.EqualTo(firstStart.FallbackPositionY));
    }

    [Test]
    public void Rules_HaveCommanderRespawnAndDominanceSettings()
    {
        var gameRules = _gameRulesService.Rules;

        Assert.That(gameRules.CommanderRespawn.DelaySeconds, Is.GreaterThan(0));
        Assert.That(gameRules.CommanderRespawn.BountyFraction, Is.InRange(0f, 1f));
        Assert.That(gameRules.Dominance.PointsPerCommanderKill, Is.GreaterThan(0));
        Assert.That(gameRules.FallbackStartKit.UnitIdentifiers, Is.Not.Empty);
    }

    [Test]
    public void Rules_TheStartingResourcesFitInTheStorageOfBaseAndCommander()
    {
        var gameRules = _gameRulesService.Rules;
        var commander = _unitDefinitionCatalog.UnitDefinitions.Single(unitDefinition => unitDefinition.Kind == UnitKind.Commander);

        Assert.That(gameRules.StartingResources.Metal, Is.LessThanOrEqualTo(gameRules.BaseStorage.Metal + commander.MetalStorage));
        Assert.That(gameRules.StartingResources.Energy, Is.LessThanOrEqualTo(gameRules.BaseStorage.Energy + commander.EnergyStorage));
    }

    [Test]
    public void Map_EveryMetalSpotIsFarEnoughFromTheTeamStarts()
    {
        var gameRules = _gameRulesService.Rules;

        foreach (var teamStart in gameRules.TeamStarts)
        {
            foreach (var metalSpot in gameRules.MetalSpots)
            {
                float distance = MathF.Sqrt(MathF.Pow(metalSpot.PositionX - teamStart.PositionX, 2) + MathF.Pow(metalSpot.PositionY - teamStart.PositionY, 2));
                Assert.That(distance, Is.GreaterThan(30f));
            }
        }
    }

    [Test]
    public void Rules_AWreckHoldsAFractionOfTheMetalCost()
    {
        Assert.That(_gameRulesService.Rules.WreckMetalFraction, Is.InRange(0.01f, 1f));
    }

    [Test]
    public void UnitDefinitions_EveryCombatUnitHasAWeaponThatCanReachSomething()
    {
        foreach (var unitDefinition in _unitDefinitions().Where(unitDefinition => unitDefinition.Kind == UnitKind.CombatUnit))
        {
            Assert.That(unitDefinition.Weapons, Is.Not.Empty, unitDefinition.Identifier);
            Assert.That(unitDefinition.Weapons[0].Range, Is.GreaterThan(unitDefinition.Radius), unitDefinition.Identifier);
        }
    }

    private IEnumerable<Beyon2Reason.Models.UnitDefinition> _unitDefinitions() => _unitDefinitionCatalog.UnitDefinitions;

    [Test]
    public void Rules_ACommanderDeathCostsSomeDominance_ButNotAll()
    {
        Assert.That(_gameRulesService.Rules.Dominance.CommanderDeathLossFraction, Is.InRange(0.01f, 0.9f));
    }

    [Test]
    public void Rules_TheFallbackKitHasUnitsAndEveryTeamStartHasAFallbackPosition()
    {
        var gameRules = _gameRulesService.Rules;

        Assert.That(gameRules.FallbackStartKit.UnitIdentifiers, Is.Not.Empty);
        foreach (var teamStart in gameRules.TeamStarts)
        {
            Assert.That(teamStart.FallbackPositionX, Is.InRange(0f, gameRules.MapWidth));
            Assert.That(teamStart.FallbackPositionY, Is.InRange(0f, gameRules.MapHeight));
        }
    }
}
