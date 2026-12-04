using Beyon2Reason.Enums;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Helper;

/// <summary>Finds every problem in the game rules and the map, so one error message can list them all.</summary>
public static class GameRulesValidator
{
    /// <summary>Two metal spots closer than this would let their extractors overlap.</summary>
    public const float MinimumMetalSpotDistance = 64f;

    public static IReadOnlyList<string> FindProblems(GameRules gameRules, IUnitDefinitionCatalog unitDefinitionCatalog)
    {
        var problems = new List<string>();
        CheckMapSize(gameRules, problems);
        CheckTeamStarts(gameRules, problems);
        CheckResources("startingResources", gameRules.StartingResources, problems);
        CheckResources("baseStorage", gameRules.BaseStorage, problems);
        RequireFraction("wreckMetalFraction", gameRules.WreckMetalFraction, problems);
        CheckMetalSpots(gameRules, problems);
        CheckCommanderRespawn(gameRules.CommanderRespawn, problems);
        CheckDominance(gameRules.Dominance, problems);
        CheckFallbackStartKit(gameRules.FallbackStartKit, unitDefinitionCatalog, problems);
        return problems;
    }

    private static void CheckMapSize(GameRules gameRules, List<string> problems)
    {
        if (!(float.IsFinite(gameRules.MapWidth) && gameRules.MapWidth > 0)) problems.Add("mapWidth must be greater than 0.");
        if (!(float.IsFinite(gameRules.MapHeight) && gameRules.MapHeight > 0)) problems.Add("mapHeight must be greater than 0.");
    }

    private static void CheckTeamStarts(GameRules gameRules, List<string> problems)
    {
        if (gameRules.TeamStarts.Count < 2) problems.Add("There must be at least two team starts.");
        if (gameRules.TeamStarts.Count > 255) problems.Add("There can be at most 255 team starts (the team index is one byte on the wire).");

        var teamIndexes = gameRules.TeamStarts.Select(teamStart => teamStart.TeamIndex).OrderBy(teamIndex => teamIndex).ToList();
        if (!teamIndexes.SequenceEqual(Enumerable.Range(0, teamIndexes.Count)))
        {
            problems.Add("The team indexes must be 0, 1, 2 ... without gaps or duplicates.");
        }

        foreach (var teamStart in gameRules.TeamStarts)
        {
            string label = $"Team {teamStart.TeamIndex}";
            CheckInsideMap(gameRules, $"{label} start", teamStart.PositionX, teamStart.PositionY, problems);
            CheckInsideMap(gameRules, $"{label} fallback start", teamStart.FallbackPositionX, teamStart.FallbackPositionY, problems);
        }
    }

    private static void CheckMetalSpots(GameRules gameRules, List<string> problems)
    {
        if (gameRules.MetalSpots.Count == 0) problems.Add("There must be at least one metal spot.");

        for (int spotIndex = 0; spotIndex < gameRules.MetalSpots.Count; spotIndex++)
        {
            var metalSpot = gameRules.MetalSpots[spotIndex];
            string label = $"Metal spot {spotIndex}";
            CheckInsideMap(gameRules, label, metalSpot.PositionX, metalSpot.PositionY, problems);
            if (!(float.IsFinite(metalSpot.MetalPerSecond) && metalSpot.MetalPerSecond > 0))
            {
                problems.Add($"{label}: metalPerSecond must be greater than 0.");
            }

            for (int otherSpotIndex = spotIndex + 1; otherSpotIndex < gameRules.MetalSpots.Count; otherSpotIndex++)
            {
                var otherSpot = gameRules.MetalSpots[otherSpotIndex];
                float distance = MathF.Sqrt(
                    MathF.Pow(metalSpot.PositionX - otherSpot.PositionX, 2) + MathF.Pow(metalSpot.PositionY - otherSpot.PositionY, 2));
                if (distance < MinimumMetalSpotDistance)
                {
                    problems.Add($"Metal spots {spotIndex} and {otherSpotIndex} are closer than {MinimumMetalSpotDistance} units.");
                }
            }
        }
    }

    private static void CheckCommanderRespawn(CommanderRespawnRules commanderRespawn, List<string> problems)
    {
        RequireNotNegative("commanderRespawn.delaySeconds", commanderRespawn.DelaySeconds, problems);
        RequireFraction("commanderRespawn.stockPenaltyFraction", commanderRespawn.StockPenaltyFraction, problems);
        RequireFraction("commanderRespawn.bountyFraction", commanderRespawn.BountyFraction, problems);
    }

    private static void CheckDominance(DominanceSettings dominance, List<string> problems)
    {
        RequireNotNegative("dominance.pointsPerMetalSpotPerSecond", dominance.PointsPerMetalSpotPerSecond, problems);
        RequireNotNegative("dominance.pointsPerCommanderKill", dominance.PointsPerCommanderKill, problems);
        RequireNotNegative("dominance.pointsPerDestroyedMetalCost", dominance.PointsPerDestroyedMetalCost, problems);
        RequireFraction("dominance.decayFractionPerSecond", dominance.DecayFractionPerSecond, problems);
        RequireFraction("dominance.commanderDeathLossFraction", dominance.CommanderDeathLossFraction, problems);
    }

    private static void CheckFallbackStartKit(FallbackStartKit kit, IUnitDefinitionCatalog unitDefinitionCatalog, List<string> problems)
    {
        CheckResources("fallbackStartKit.resources", kit.Resources, problems);
        foreach (string unitIdentifier in kit.UnitIdentifiers)
        {
            if (!unitDefinitionCatalog.TryGetByIdentifier(unitIdentifier, out var unitDefinition))
            {
                problems.Add($"fallbackStartKit names '{unitIdentifier}', which is not a unit definition.");
            }
            else if (unitDefinition.Kind == UnitKind.Commander)
            {
                problems.Add("fallbackStartKit must not list the Commander, it always comes with the kit.");
            }
        }
    }

    private static void CheckResources(string label, ResourceAmount resources, List<string> problems)
    {
        RequireNotNegative($"{label}.metal", resources.Metal, problems);
        RequireNotNegative($"{label}.energy", resources.Energy, problems);
    }

    private static void CheckInsideMap(GameRules gameRules, string label, float positionX, float positionY, List<string> problems)
    {
        bool insideMap = positionX >= 0 && positionX <= gameRules.MapWidth && positionY >= 0 && positionY <= gameRules.MapHeight;
        if (!insideMap) problems.Add($"{label} is outside the map ({positionX}, {positionY}).");
    }

    private static void RequireNotNegative(string label, float value, List<string> problems)
    {
        if (!(float.IsFinite(value) && value >= 0)) problems.Add($"{label} cannot be negative (it is {value}).");
    }

    private static void RequireFraction(string label, float value, List<string> problems)
    {
        if (!(float.IsFinite(value) && value >= 0 && value <= 1)) problems.Add($"{label} must be between 0 and 1 (it is {value}).");
    }
}
