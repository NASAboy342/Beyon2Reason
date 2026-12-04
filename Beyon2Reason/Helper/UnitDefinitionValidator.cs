using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Helper;

/// <summary>Finds every problem in a list of unit definitions, so one error message can list them all.</summary>
public static class UnitDefinitionValidator
{
    public static IReadOnlyList<string> FindProblems(IReadOnlyList<UnitDefinition> unitDefinitions)
    {
        var problems = new List<string>();
        if (unitDefinitions.Count == 0)
        {
            problems.Add("The list of unit definitions is empty.");
            return problems;
        }

        var definitionByIdentifier = new Dictionary<string, UnitDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var unitDefinition in unitDefinitions)
        {
            if (string.IsNullOrWhiteSpace(unitDefinition.Identifier))
            {
                problems.Add("A unit definition has an empty identifier.");
            }
            else if (!definitionByIdentifier.TryAdd(unitDefinition.Identifier, unitDefinition))
            {
                problems.Add($"The identifier '{unitDefinition.Identifier}' is used by more than one unit definition.");
            }
        }

        if (unitDefinitions.Count > SnapshotLayout.MaximumUnitTypeCount)
            problems.Add($"There can be at most {SnapshotLayout.MaximumUnitTypeCount} unit definitions (the type index has 8 bits on the wire), found {unitDefinitions.Count}.");

        int commanderCount = unitDefinitions.Count(unitDefinition => unitDefinition.Kind == UnitKind.Commander);
        if (commanderCount != 1)
        {
            problems.Add($"There must be exactly one Commander unit definition, found {commanderCount}.");
        }

        foreach (var unitDefinition in unitDefinitions)
        {
            CheckOneDefinition(unitDefinition, definitionByIdentifier, problems);
        }
        return problems;
    }

    private static void CheckOneDefinition(
        UnitDefinition unitDefinition,
        Dictionary<string, UnitDefinition> definitionByIdentifier,
        List<string> problems)
    {
        string label = string.IsNullOrWhiteSpace(unitDefinition.Identifier) ? "(no identifier)" : unitDefinition.Identifier;

        if (string.IsNullOrWhiteSpace(unitDefinition.Name)) problems.Add($"{label}: the name is empty.");
        if (!Enum.IsDefined(unitDefinition.Kind)) problems.Add($"{label}: the kind is not a known unit kind.");
        if (unitDefinition.TechLevel < 1 || unitDefinition.TechLevel > 3) problems.Add($"{label}: the tech level must be 1, 2 or 3.");

        RequirePositive(problems, label, "health", unitDefinition.Health);
        RequirePositive(problems, label, "radius", unitDefinition.Radius);
        RequirePositive(problems, label, "metalCost", unitDefinition.MetalCost);
        RequirePositive(problems, label, "buildTime", unitDefinition.BuildTime);
        RequireNotNegative(problems, label, "energyCost", unitDefinition.EnergyCost);
        RequireNotNegative(problems, label, "speed", unitDefinition.Speed);
        RequireNotNegative(problems, label, "turnRate", unitDefinition.TurnRate);
        RequireNotNegative(problems, label, "buildPower", unitDefinition.BuildPower);
        RequireNotNegative(problems, label, "buildRange", unitDefinition.BuildRange);
        RequireNotNegative(problems, label, "sightRange", unitDefinition.SightRange);
        RequireNotNegative(problems, label, "radarRange", unitDefinition.RadarRange);
        RequireNotNegative(problems, label, "metalIncomePerSecond", unitDefinition.MetalIncomePerSecond);
        RequireNotNegative(problems, label, "energyIncomePerSecond", unitDefinition.EnergyIncomePerSecond);
        RequireNotNegative(problems, label, "energyUpkeepPerSecond", unitDefinition.EnergyUpkeepPerSecond);
        RequireNotNegative(problems, label, "metalStorage", unitDefinition.MetalStorage);
        RequireNotNegative(problems, label, "energyStorage", unitDefinition.EnergyStorage);
        RequireNotNegative(problems, label, "metalSpotMultiplier", unitDefinition.MetalSpotMultiplier);

        CheckMovement(unitDefinition, label, problems);
        CheckBuilding(unitDefinition, label, definitionByIdentifier, problems);
        CheckWeapons(unitDefinition, label, problems);

        if (unitDefinition.ConvertsEnergyToMetal is { } conversion)
        {
            RequirePositive(problems, label, "convertsEnergyToMetal.energyPerSecond", conversion.EnergyPerSecond);
            RequirePositive(problems, label, "convertsEnergyToMetal.metalPerSecond", conversion.MetalPerSecond);
        }
    }

    private static void CheckMovement(UnitDefinition unitDefinition, string label, List<string> problems)
    {
        bool isMobile = unitDefinition.Kind is UnitKind.Commander or UnitKind.Constructor or UnitKind.CombatUnit;
        if (isMobile)
        {
            RequirePositive(problems, label, "speed", unitDefinition.Speed);
            RequirePositive(problems, label, "turnRate", unitDefinition.TurnRate);
        }
        else if (unitDefinition.Speed != 0 || unitDefinition.TurnRate != 0)
        {
            problems.Add($"{label}: a {unitDefinition.Kind} cannot move, speed and turnRate must be 0.");
        }
    }

    private static void CheckBuilding(
        UnitDefinition unitDefinition,
        string label,
        Dictionary<string, UnitDefinition> definitionByIdentifier,
        List<string> problems)
    {
        bool mustBuild = unitDefinition.Kind is UnitKind.Commander or UnitKind.Constructor or UnitKind.Factory;
        if (mustBuild && unitDefinition.BuildList.Count == 0)
        {
            problems.Add($"{label}: a {unitDefinition.Kind} must have something in its buildList.");
        }
        if (unitDefinition.BuildList.Count > 0 && !(unitDefinition.BuildPower > 0))
        {
            problems.Add($"{label}: it has a buildList but its buildPower is not greater than 0.");
        }
        if (unitDefinition.Kind == UnitKind.CombatUnit && (unitDefinition.BuildList.Count > 0 || unitDefinition.BuildPower > 0))
        {
            problems.Add($"{label}: a combat unit cannot build.");
        }

        var seenInBuildList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string buildIdentifier in unitDefinition.BuildList)
        {
            if (!seenInBuildList.Add(buildIdentifier))
            {
                problems.Add($"{label}: '{buildIdentifier}' appears twice in the buildList.");
            }
            else if (!definitionByIdentifier.TryGetValue(buildIdentifier, out var buildTarget))
            {
                problems.Add($"{label}: the buildList names '{buildIdentifier}', which is not a unit definition.");
            }
            else if (buildTarget.Kind == UnitKind.Commander)
            {
                problems.Add($"{label}: the Commander cannot be built, remove '{buildIdentifier}' from the buildList.");
            }
        }
    }

    private static void CheckWeapons(UnitDefinition unitDefinition, string label, List<string> problems)
    {
        if (unitDefinition.Kind == UnitKind.CombatUnit && unitDefinition.Weapons.Count == 0)
        {
            problems.Add($"{label}: a combat unit needs at least one weapon.");
        }
        foreach (var weapon in unitDefinition.Weapons)
        {
            string weaponLabel = $"{label} weapon '{weapon.Name}'";
            RequirePositive(problems, weaponLabel, "damage", weapon.Damage);
            RequirePositive(problems, weaponLabel, "range", weapon.Range);
            RequirePositive(problems, weaponLabel, "reloadSeconds", weapon.ReloadSeconds);
            RequirePositive(problems, weaponLabel, "projectileSpeed", weapon.ProjectileSpeed);
            RequireNotNegative(problems, weaponLabel, "splashRadius", weapon.SplashRadius);
        }
    }

    private static void RequirePositive(List<string> problems, string label, string fieldName, float value)
    {
        if (!(float.IsFinite(value) && value > 0)) problems.Add($"{label}: {fieldName} must be greater than 0 (it is {value}).");
    }

    private static void RequireNotNegative(List<string> problems, string label, string fieldName, float value)
    {
        if (!(float.IsFinite(value) && value >= 0)) problems.Add($"{label}: {fieldName} cannot be negative (it is {value}).");
    }
}
