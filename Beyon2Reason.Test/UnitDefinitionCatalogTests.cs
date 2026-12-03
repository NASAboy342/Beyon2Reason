using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

public class UnitDefinitionCatalogTests
{
    private static InvalidOperationException CreateCatalogExpectingFailure(List<UnitDefinition> unitDefinitions) =>
        Assert.Throws<InvalidOperationException>(() => new UnitDefinitionCatalog(unitDefinitions))!;

    // ---- lookups ----

    [Test]
    public void Lookup_ByIndexAndByIdentifier_ReturnTheSameDefinitionInFileOrder()
    {
        var catalog = ValidGameData.Catalog();

        Assert.That(catalog.Count, Is.EqualTo(3));
        Assert.That(catalog.GetByIndex(0).Identifier, Is.EqualTo("commander"));
        Assert.That(catalog.GetByIndex(2).Identifier, Is.EqualTo("raider"));
        Assert.That(catalog.GetIndexOfIdentifier("solarCollector"), Is.EqualTo(1));
        Assert.That(catalog.GetByIdentifier("raider"), Is.SameAs(catalog.GetByIndex(2)));
    }

    [Test]
    public void Lookup_ByIdentifier_IgnoresLetterCase()
    {
        var catalog = ValidGameData.Catalog();

        Assert.That(catalog.GetByIdentifier("RAIDER").Identifier, Is.EqualTo("raider"));
        Assert.That(catalog.TryGetByIdentifier("SolarCollector", out var unitDefinition), Is.True);
        Assert.That(unitDefinition!.Identifier, Is.EqualTo("solarCollector"));
    }

    [Test]
    public void Lookup_WithAnUnknownIdentifier_ThrowsArgumentException()
    {
        var catalog = ValidGameData.Catalog();

        Assert.Throws<ArgumentException>(() => catalog.GetByIdentifier("doesNotExist"));
        Assert.Throws<ArgumentException>(() => catalog.GetIndexOfIdentifier("doesNotExist"));
        Assert.That(catalog.TryGetByIdentifier("doesNotExist", out _), Is.False);
    }

    [TestCase(-1)]
    [TestCase(3)]
    public void GetByIndex_OutsideTheRange_ThrowsArgumentException(int unitTypeIndex)
    {
        var catalog = ValidGameData.Catalog();

        var exception = Assert.Throws<ArgumentException>(() => catalog.GetByIndex(unitTypeIndex));

        Assert.That(exception!.Message, Does.Contain("0 to 2"));
    }

    // ---- validation failures ----

    [Test]
    public void Constructor_WithAnEmptyList_Throws()
    {
        var exception = CreateCatalogExpectingFailure(new List<UnitDefinition>());

        Assert.That(exception.Message, Does.Contain("empty"));
    }

    [Test]
    public void Constructor_WithADuplicateIdentifier_NamesIt()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions.Add(ValidGameData.Raider() with { Identifier = "RAIDER" });

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("'RAIDER' is used by more than one"));
    }

    [Test]
    public void Constructor_WithNoCommander_Throws()
    {
        var unitDefinitions = new List<UnitDefinition> { ValidGameData.SolarCollector(), ValidGameData.Raider() };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("exactly one Commander").And.Contain("found 0"));
    }

    [Test]
    public void Constructor_WithTwoCommanders_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions.Add(ValidGameData.Commander() with { Identifier = "secondCommander" });

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("found 2"));
    }

    [Test]
    public void Constructor_WithAnUnknownBuildListEntry_NamesTheUnitAndTheEntry()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[0] = ValidGameData.Commander() with { BuildList = new[] { "solarCollector", "ghost" } };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("commander: the buildList names 'ghost'"));
    }

    [Test]
    public void Constructor_WithADuplicateBuildListEntry_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[0] = ValidGameData.Commander() with { BuildList = new[] { "raider", "raider" } };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("'raider' appears twice"));
    }

    [Test]
    public void Constructor_WithTheCommanderInABuildList_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[0] = ValidGameData.Commander() with { BuildList = new[] { "commander" } };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("Commander cannot be built"));
    }

    [TestCase("health")]
    [TestCase("metalCost")]
    [TestCase("buildTime")]
    [TestCase("radius")]
    public void Constructor_WithAFieldThatMustBePositiveSetToZero_NamesTheField(string fieldName)
    {
        var solarCollector = fieldName switch
        {
            "health" => ValidGameData.SolarCollector() with { Health = 0 },
            "metalCost" => ValidGameData.SolarCollector() with { MetalCost = 0 },
            "buildTime" => ValidGameData.SolarCollector() with { BuildTime = 0 },
            _ => ValidGameData.SolarCollector() with { Radius = 0 },
        };
        var unitDefinitions = new List<UnitDefinition> { ValidGameData.Commander(), solarCollector, ValidGameData.Raider() };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain($"solarCollector: {fieldName} must be greater than 0"));
    }

    [Test]
    public void Constructor_WithANegativeEnergyCost_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with { EnergyCost = -1 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("energyCost cannot be negative"));
    }

    [Test]
    public void Constructor_WithAZeroEnergyCost_IsAllowed()
    {
        Assert.DoesNotThrow(() => new UnitDefinitionCatalog(ValidGameData.UnitDefinitions())); // the solar collector costs no energy
    }

    [Test]
    public void Constructor_WithABuildingThatMoves_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with { Speed = 5 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("cannot move"));
    }

    [Test]
    public void Constructor_WithAMobileUnitThatHasNoSpeed_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[2] = ValidGameData.Raider() with { Speed = 0 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("raider: speed must be greater than 0"));
    }

    [Test]
    public void Constructor_WithABuilderThatHasNoBuildPower_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[0] = ValidGameData.Commander() with { BuildPower = 0 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("buildPower is not greater than 0"));
    }

    [Test]
    public void Constructor_WithAConstructorThatBuildsNothing_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[0] = ValidGameData.Commander() with { BuildList = Array.Empty<string>() };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("must have something in its buildList"));
    }

    [Test]
    public void Constructor_WithACombatUnitThatBuilds_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[2] = ValidGameData.Raider() with { BuildPower = 10 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("a combat unit cannot build"));
    }

    [Test]
    public void Constructor_WithACombatUnitWithoutAWeapon_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[2] = ValidGameData.Raider() with { Weapons = Array.Empty<WeaponDefinition>() };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("needs at least one weapon"));
    }

    [Test]
    public void Constructor_WithBadWeaponValues_NamesTheWeaponAndTheFields()
    {
        var badWeapon = ValidGameData.Weapon() with { Damage = 0, Range = -5, ReloadSeconds = 0, ProjectileSpeed = 0, SplashRadius = -1 };
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[2] = ValidGameData.Raider() with { Weapons = new[] { badWeapon } };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("weapon 'Light laser': damage must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("range must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("reloadSeconds must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("projectileSpeed must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("splashRadius cannot be negative"));
    }

    [Test]
    public void Constructor_WithABadEnergyConverter_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with
        {
            ConvertsEnergyToMetal = new EnergyConversion { EnergyPerSecond = 0, MetalPerSecond = -1 },
        };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("convertsEnergyToMetal.energyPerSecond must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("convertsEnergyToMetal.metalPerSecond must be greater than 0"));
    }

    [Test]
    public void Constructor_WithAnUndefinedKindNumber_Throws()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with { Kind = (UnitKind)99 };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("not a known unit kind"));
    }

    [Test]
    public void Constructor_WithSeveralProblems_ListsAllOfThemInOneMessage()
    {
        var unitDefinitions = ValidGameData.UnitDefinitions();
        unitDefinitions[1] = ValidGameData.SolarCollector() with { Health = 0, MetalCost = 0 };
        unitDefinitions[2] = ValidGameData.Raider() with { Weapons = Array.Empty<WeaponDefinition>() };

        var exception = CreateCatalogExpectingFailure(unitDefinitions);

        Assert.That(exception.Message, Does.Contain("health must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("metalCost must be greater than 0"));
        Assert.That(exception.Message, Does.Contain("needs at least one weapon"));
    }

    // ---- loading ----

    [Test]
    public void FromJson_WithTheKindWrittenAsText_ReadsIt()
    {
        string json = JsonHelper.Serialize(ValidGameData.UnitDefinitions());

        var catalog = UnitDefinitionCatalog.FromJson(json);

        Assert.That(json, Does.Contain("\"kind\":\"combatUnit\""));
        Assert.That(catalog.GetByIdentifier("raider").Kind, Is.EqualTo(UnitKind.CombatUnit));
        Assert.That(catalog.GetByIdentifier("raider").Weapons[0].Damage, Is.EqualTo(25f));
    }

    [Test]
    public void FromJson_WithBrokenJson_ThrowsInvalidOperationException()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => UnitDefinitionCatalog.FromJson("[ { not json"));

        Assert.That(exception!.Message, Does.Contain("could not be read"));
    }

    [Test]
    public void FromJson_WithAnUnknownKindText_ThrowsInvalidOperationException()
    {
        string json = JsonHelper.Serialize(ValidGameData.UnitDefinitions()).Replace("\"combatUnit\"", "\"spaceship\"");

        Assert.Throws<InvalidOperationException>(() => UnitDefinitionCatalog.FromJson(json));
    }

    [Test]
    public void FromJson_WithJsonNull_ThrowsBecauseTheListIsEmpty()
    {
        Assert.Throws<InvalidOperationException>(() => UnitDefinitionCatalog.FromJson("null"));
    }

    [Test]
    public void LoadFromFile_WithAMissingFile_ThrowsInvalidOperationException()
    {
        string missingFilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "unitDefinitions.json");

        var exception = Assert.Throws<InvalidOperationException>(() => UnitDefinitionCatalog.LoadFromFile(missingFilePath));

        Assert.That(exception!.Message, Does.Contain("not found"));
    }

    [Test]
    public void LoadFromFile_WithAValidFileInATemporaryFolder_LoadsIt()
    {
        string temporaryFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryFolder);
        try
        {
            string filePath = Path.Combine(temporaryFolder, "unitDefinitions.json");
            File.WriteAllText(filePath, JsonHelper.Serialize(ValidGameData.UnitDefinitions()));

            var catalog = UnitDefinitionCatalog.LoadFromFile(filePath);

            Assert.That(catalog.Count, Is.EqualTo(3));
        }
        finally
        {
            Directory.Delete(temporaryFolder, recursive: true);
        }
    }
}
