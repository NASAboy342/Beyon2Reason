using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class GameRulesServiceTests
{
    private readonly IUnitDefinitionCatalog _unitDefinitionCatalog = ValidGameData.Catalog();

    private InvalidOperationException CreateServiceExpectingFailure(GameRules gameRules) =>
        Assert.Throws<InvalidOperationException>(() => new GameRulesService(gameRules, _unitDefinitionCatalog))!;

    [Test]
    public void Constructor_WithValidRules_KeepsThem()
    {
        var gameRules = ValidGameData.Rules();

        var service = new GameRulesService(gameRules, _unitDefinitionCatalog);

        Assert.That(service.Rules, Is.SameAs(gameRules));
    }

    [Test]
    public void Constructor_WithEmptyRules_ListsSeveralProblems()
    {
        var exception = CreateServiceExpectingFailure(new GameRules());

        Assert.That(exception.Message, Does.Contain("mapWidth"));
        Assert.That(exception.Message, Does.Contain("at least two team starts"));
        Assert.That(exception.Message, Does.Contain("at least one metal spot"));
    }

    [Test]
    public void Constructor_WithAGapInTheTeamIndexes_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            TeamStarts = new[]
            {
                ValidGameData.Rules().TeamStarts[0],
                ValidGameData.Rules().TeamStarts[1] with { TeamIndex = 2 },
            },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("team indexes must be 0, 1, 2"));
    }

    [Test]
    public void Constructor_WithADuplicateTeamIndex_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            TeamStarts = new[]
            {
                ValidGameData.Rules().TeamStarts[0],
                ValidGameData.Rules().TeamStarts[1] with { TeamIndex = 0 },
            },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("team indexes must be 0, 1, 2"));
    }

    [Test]
    public void Constructor_WithOnlyOneTeam_Throws()
    {
        var gameRules = ValidGameData.Rules() with { TeamStarts = new[] { ValidGameData.Rules().TeamStarts[0] } };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("at least two team starts"));
    }

    [Test]
    public void Constructor_WithAStartOutsideTheMap_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            TeamStarts = new[]
            {
                ValidGameData.Rules().TeamStarts[0] with { PositionX = -10 },
                ValidGameData.Rules().TeamStarts[1] with { FallbackPositionY = 5000 },
            },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("Team 0 start is outside the map"));
        Assert.That(exception.Message, Does.Contain("Team 1 fallback start is outside the map"));
    }

    [Test]
    public void Constructor_WithAMetalSpotOutsideTheMap_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            MetalSpots = new[] { new MetalSpot { PositionX = 2000, PositionY = 10, MetalPerSecond = 2 } },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("Metal spot 0 is outside the map"));
    }

    [Test]
    public void Constructor_WithAMetalSpotThatGivesNoMetal_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            MetalSpots = new[] { new MetalSpot { PositionX = 100, PositionY = 100, MetalPerSecond = 0 } },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("metalPerSecond must be greater than 0"));
    }

    [Test]
    public void Constructor_WithTwoMetalSpotsTooClose_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            MetalSpots = new[]
            {
                new MetalSpot { PositionX = 200, PositionY = 500, MetalPerSecond = 2 },
                new MetalSpot { PositionX = 230, PositionY = 500, MetalPerSecond = 2 },
            },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("Metal spots 0 and 1 are closer than"));
    }

    [TestCase(-0.1f)]
    [TestCase(1.5f)]
    public void Constructor_WithRespawnFractionsOutsideZeroToOne_Throws(float fraction)
    {
        var gameRules = ValidGameData.Rules() with
        {
            CommanderRespawn = new CommanderRespawnRules { DelaySeconds = 20, StockPenaltyFraction = fraction, BountyFraction = fraction },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("stockPenaltyFraction must be between 0 and 1"));
        Assert.That(exception.Message, Does.Contain("bountyFraction must be between 0 and 1"));
    }

    [Test]
    public void Constructor_WithANegativeRespawnDelay_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            CommanderRespawn = ValidGameData.Rules().CommanderRespawn with { DelaySeconds = -1 },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("delaySeconds cannot be negative"));
    }

    [Test]
    public void Constructor_WithADominanceDecayAboveOne_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            Dominance = ValidGameData.Rules().Dominance with { DecayFractionPerSecond = 2 },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("decayFractionPerSecond must be between 0 and 1"));
    }

    [Test]
    public void Constructor_WithAnUnknownUnitInTheFallbackKit_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            FallbackStartKit = ValidGameData.Rules().FallbackStartKit with { UnitIdentifiers = new[] { "ghost" } },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("names 'ghost'"));
    }

    [Test]
    public void Constructor_WithTheCommanderInTheFallbackKit_Throws()
    {
        var gameRules = ValidGameData.Rules() with
        {
            FallbackStartKit = ValidGameData.Rules().FallbackStartKit with { UnitIdentifiers = new[] { "commander" } },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("must not list the Commander"));
    }

    [Test]
    public void FromJson_RoundTripsTheRulesThroughJsonHelper_WithCamelCaseNames()
    {
        string json = JsonHelper.Serialize(ValidGameData.Rules());

        var service = GameRulesService.FromJson(json, _unitDefinitionCatalog);

        Assert.That(json, Does.Contain("\"mapWidth\":1000"));
        Assert.That(json, Does.Contain("\"commanderRespawn\""));
        Assert.That(service.Rules.MetalSpots, Has.Count.EqualTo(2));
        Assert.That(service.Rules.CommanderRespawn.BountyFraction, Is.EqualTo(0.5f));
    }

    [Test]
    public void FromJson_WithBrokenJson_ThrowsInvalidOperationException()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => GameRulesService.FromJson("{ broken", _unitDefinitionCatalog));

        Assert.That(exception!.Message, Does.Contain("could not be read"));
    }

    [Test]
    public void LoadFromFile_WithAMissingFile_ThrowsInvalidOperationException()
    {
        string missingFilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "gameRules.json");

        Assert.Throws<InvalidOperationException>(() => GameRulesService.LoadFromFile(missingFilePath, _unitDefinitionCatalog));
    }

    [Test]
    public void GameRules_HasNoWinOrLoseRule()
    {
        var propertyNames = typeof(GameRules).GetProperties().Select(property => property.Name).ToList();

        Assert.That(propertyNames, Has.None.Matches<string>(name =>
            name.Contains("Win", StringComparison.OrdinalIgnoreCase) || name.Contains("GameOver", StringComparison.OrdinalIgnoreCase)));
    }

    [Test]
    public void Constructor_WithANegativeBaseStorage_Throws()
    {
        var gameRules = ValidGameData.Rules() with { BaseStorage = new ResourceAmount { Metal = -1, Energy = 0 } };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("baseStorage.metal cannot be negative"));
    }

    [TestCase(-0.1f)]
    [TestCase(1.5f)]
    public void Constructor_WithAWreckFractionOutsideZeroToOne_Throws(float fraction)
    {
        var gameRules = ValidGameData.Rules() with { WreckMetalFraction = fraction };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("wreckMetalFraction must be between 0 and 1"));
    }

    [TestCase(-0.2f)]
    [TestCase(1.2f)]
    public void Constructor_WithACommanderDeathLossOutsideZeroToOne_Throws(float fraction)
    {
        var gameRules = ValidGameData.Rules() with
        {
            Dominance = ValidGameData.Rules().Dominance with { CommanderDeathLossFraction = fraction },
        };

        var exception = CreateServiceExpectingFailure(gameRules);

        Assert.That(exception.Message, Does.Contain("commanderDeathLossFraction must be between 0 and 1"));
    }
}
