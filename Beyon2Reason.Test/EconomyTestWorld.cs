using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Services;

namespace Beyon2Reason.Test;

/// <summary>The shipped unit definitions and rules, and a world built from them, for the economy and construction tests.</summary>
public static class EconomyTestWorld
{
    public const float SecondsPerTick = 1f / 30f;

    public static readonly IUnitDefinitionCatalog Catalog = UnitDefinitionCatalog.LoadFromFile(GameDataPaths.UnitDefinitionsFilePath());
    public static readonly GameRules Rules = GameRulesService.LoadFromFile(GameDataPaths.GameRulesFilePath(), Catalog).Rules;

    public static int TypeIndex(string identifier) => Catalog.GetIndexOfIdentifier(identifier);

    public static SimulationWorld Create(int maximumDegreeOfParallelism = -1, bool withRules = true) =>
        new(1, 0, Rules.MapWidth, Rules.MapHeight, maximumDegreeOfParallelism, Catalog, IdleBehavior.Stand, withRules ? Rules : null);

    /// <summary>A game world in which armed units shoot units of other teams.</summary>
    public static SimulationWorld CreateWithCombat(int maximumDegreeOfParallelism = -1) =>
        new(1, 0, Rules.MapWidth, Rules.MapHeight, maximumDegreeOfParallelism, Catalog, IdleBehavior.Stand, Rules, combatEnabled: true);

    public static void Advance(SimulationWorld world, int tickCount)
    {
        for (int tickIndex = 0; tickIndex < tickCount; tickIndex++)
            world.AdvanceOneTick(SecondsPerTick);
    }
}
