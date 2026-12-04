using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// A scripted opponent. It plays one team through exactly the calls and read accessors a human player's orders end up in
/// (build, assist, produce, move): no free resources, no teleporting, and it only knows what its team can see (the fog of war,
/// when it is on). Once per second of game time it (1) lets the Commander place the next structure of a fixed build script,
/// (2) lets an idle constructor place the next second-tier structure, (3) sends the remaining idle constructors to help,
/// (4) keeps every factory producing, and (5) sends the whole army at the enemy Commander once there are enough units.
/// It is deterministic: the same world gives the same orders. Skill levels, and "attention to the leader" or catch-up help
/// (see GamePlan.md), are not built.
/// </summary>
public sealed class AiPlayer
{
    const int ArmySizeForAWave = 10;
    const float SecondsBetweenWaves = 20f;
    const float AffordableFractionOfTheCost = 0.5f;
    const int ConstructorsToProduce = 2;
    const int AdvancedConstructorsToProduce = 1;

    /// <summary>The Commander's build script: "have at least this many of this structure" in this order; the first one that is missing is built next.</summary>
    static readonly (string Identifier, int Target)[] CommanderScript =
    {
        ("metalExtractor", 2), ("solarCollector", 2), ("metalExtractor", 4), ("vehiclePlant", 1), ("windTurbine", 2), ("metalExtractor", 6),
        ("solarCollector", 4), ("energyConverter", 1), ("radarTower", 1), ("windTurbine", 4), ("metalExtractor", 8), ("vehiclePlant", 2),
    };

    /// <summary>What the constructors build (whichever idle one can build it): the second tier.</summary>
    static readonly (string Identifier, int Target)[] ConstructorScript =
    {
        ("advancedVehiclePlant", 1), ("fusionReactor", 1), ("advancedMetalExtractor", 2),
    };

    static readonly string[] ArmyCycle = { "raider", "assaultTank", "raider", "artilleryTank" };

    readonly int _team;
    readonly GameRules _rules;
    readonly IUnitDefinitionCatalog _catalog;
    readonly int _ticksPerSecond;
    readonly (int TypeIndex, int Target)[] _commanderScript;
    readonly (int TypeIndex, int Target)[] _constructorScript;
    readonly int[] _armyCycleTypeIndexes;
    readonly int _constructorTypeIndex;
    readonly int _advancedConstructorTypeIndex;
    readonly int _heavyTankTypeIndex;
    readonly int _advancedPlantTypeIndex;

    long _lastWaveTick = long.MinValue / 2;
    int _armyCycleStep;
    int _constructorsQueued;
    int _advancedConstructorsQueued;

    /// <summary>How many orders the AI gave and how many of them the world rejected (it should be few).</summary>
    public int OrdersIssued { get; private set; }
    public int OrdersRejected { get; private set; }

    public AiPlayer(int team, GameRules rules, IUnitDefinitionCatalog catalog, int ticksPerSecond)
    {
        _team = team;
        _rules = rules;
        _catalog = catalog;
        _ticksPerSecond = ticksPerSecond;
        _commanderScript = CommanderScript.Select(entry => (catalog.GetIndexOfIdentifier(entry.Identifier), entry.Target)).ToArray();
        _constructorScript = ConstructorScript.Select(entry => (catalog.GetIndexOfIdentifier(entry.Identifier), entry.Target)).ToArray();
        _armyCycleTypeIndexes = ArmyCycle.Select(catalog.GetIndexOfIdentifier).ToArray();
        _constructorTypeIndex = catalog.GetIndexOfIdentifier("constructionVehicle");
        _advancedConstructorTypeIndex = catalog.GetIndexOfIdentifier("advancedConstructionVehicle");
        _heavyTankTypeIndex = catalog.GetIndexOfIdentifier("heavyTank");
        _advancedPlantTypeIndex = catalog.GetIndexOfIdentifier("advancedVehiclePlant");
    }

    /// <summary>Call it after every tick. It only acts once per second of game time.</summary>
    public void Think(SimulationWorld world)
    {
        if (world.TickNumber % _ticksPerSecond != 0)
            return;

        var view = LookAround(world);
        BuildNextStructureWithTheCommander(world, view);
        BuildNextAdvancedStructureWithAConstructor(world, view);
        SendConstructorsToHelp(world, view);
        KeepTheFactoriesProducing(world, view);
        SendTheArmy(world, view);
    }

    sealed class View
    {
        public int CommanderIndex = -1;
        public readonly List<int> Factories = new();
        public readonly int[] CountOfType = new int[256];
        public int StructureCount;
        public readonly List<int> IdleConstructors = new();
        public readonly List<int> Army = new();
        public int EnemyCommanderIndex = -1;
    }

    /// <summary>One pass over the units: what the AI owns, and the enemy Commander if its team can see it.</summary>
    View LookAround(SimulationWorld world)
    {
        var view = new View();
        for (int unitIndex = 0; unitIndex < world.UnitCount; unitIndex++)
        {
            if (!world.IsAlive(unitIndex))
                continue;

            int typeIndex = world.GetUnitTypeIndex(unitIndex);
            var definition = _catalog.GetByIndex(typeIndex);
            if (world.GetTeam(unitIndex) != _team)
            {
                if (definition.Kind == UnitKind.Commander && view.EnemyCommanderIndex < 0 && world.IsVisibleToTeam(_team, unitIndex))
                    view.EnemyCommanderIndex = unitIndex;
                continue;
            }

            view.CountOfType[typeIndex]++;
            bool isFinished = world.GetBuildProgress(unitIndex) >= 1f;

            switch (definition.Kind)
            {
                case UnitKind.Commander when isFinished && view.CommanderIndex < 0:
                    view.CommanderIndex = unitIndex;
                    break;
                case UnitKind.Constructor when isFinished && world.GetBuildTarget(unitIndex) < 0:
                    view.IdleConstructors.Add(unitIndex);
                    break;
                case UnitKind.Factory:
                    view.StructureCount++;
                    if (isFinished)
                        view.Factories.Add(unitIndex);
                    break;
                case UnitKind.Building:
                    view.StructureCount++;
                    break;
                case UnitKind.CombatUnit when isFinished:
                    view.Army.Add(unitIndex);
                    break;
            }
        }
        return view;
    }

    void BuildNextStructureWithTheCommander(SimulationWorld world, View view)
    {
        int commanderIndex = view.CommanderIndex;
        if (commanderIndex < 0 || world.GetBuildTarget(commanderIndex) >= 0)
            return; // no Commander, or it is busy with a site

        foreach (var (typeIndex, target) in _commanderScript)
        {
            if (view.CountOfType[typeIndex] >= target)
                continue;

            var definition = _catalog.GetByIndex(typeIndex);
            if (world.GetMetalStock(_team) < definition.MetalCost * AffordableFractionOfTheCost)
                return; // wait until the economy can pay for the next step: the script never skips ahead

            PlaceStructure(world, view, commanderIndex, typeIndex, definition);
            return; // one new site per think
        }
    }

    /// <summary>The next structure of the second tier goes to an idle constructor that can build it.</summary>
    void BuildNextAdvancedStructureWithAConstructor(SimulationWorld world, View view)
    {
        foreach (var (typeIndex, target) in _constructorScript)
        {
            if (view.CountOfType[typeIndex] >= target)
                continue;

            var definition = _catalog.GetByIndex(typeIndex);
            int builderIndex = view.IdleConstructors.FirstOrDefault(
                constructorIndex => _catalog.GetByIndex(world.GetUnitTypeIndex(constructorIndex)).BuildList.Contains(definition.Identifier, StringComparer.OrdinalIgnoreCase), -1);
            if (builderIndex < 0 || world.GetMetalStock(_team) < definition.MetalCost * AffordableFractionOfTheCost)
                continue; // nobody can build it right now: look at the next entry

            PlaceStructure(world, view, builderIndex, typeIndex, definition);
            view.IdleConstructors.Remove(builderIndex);
            return;
        }
    }

    void PlaceStructure(SimulationWorld world, View view, int builderIndex, int typeIndex, UnitDefinition definition)
    {
        float builderX = world.GetPositionX(builderIndex);
        float builderY = world.GetPositionY(builderIndex);
        if (!TryChoosePosition(world, definition, view.StructureCount, builderX, builderY, out float positionX, out float positionY))
            return;

        Record(world.TryIssueBuildOrder(new[] { builderIndex }, typeIndex, positionX, positionY, out _));
    }

    /// <summary>Extractors go on the free metal spot nearest to the builder; everything else on a ring around the builder.</summary>
    bool TryChoosePosition(SimulationWorld world, UnitDefinition definition, int structureCount, float builderX, float builderY, out float positionX, out float positionY)
    {
        if (definition.MetalSpotMultiplier > 0)
            return world.TryFindNearestFreeMetalSpot(builderX, builderY, out positionX, out positionY);

        double angle = structureCount * 0.9;
        double radius = 70 + 25 * (structureCount % 3);
        positionX = Math.Clamp(builderX + (float)(radius * Math.Cos(angle)), 50f, world.Width - 50f);
        positionY = Math.Clamp(builderY + (float)(radius * Math.Sin(angle)), 50f, world.Height - 50f);
        return true;
    }

    void SendConstructorsToHelp(SimulationWorld world, View view)
    {
        if (view.CommanderIndex < 0 || view.IdleConstructors.Count == 0)
            return;
        int siteIndex = world.GetBuildTarget(view.CommanderIndex);
        if (siteIndex < 0)
            return;

        Record(world.TryIssueAssistOrder(view.IdleConstructors, siteIndex));
    }

    void KeepTheFactoriesProducing(SimulationWorld world, View view)
    {
        foreach (int factoryIndex in view.Factories)
        {
            if (world.GetProductionQueueLength(factoryIndex) >= 2)
                continue;

            if (world.GetUnitTypeIndex(factoryIndex) == _advancedPlantTypeIndex)
                ProduceAtTheAdvancedPlant(world, factoryIndex);
            else
                ProduceAtAFirstTierPlant(world, factoryIndex);
        }
    }

    /// <summary>The first tier: two constructors, then a mix of raiders, assault tanks and artillery.</summary>
    void ProduceAtAFirstTierPlant(SimulationWorld world, int factoryIndex)
    {
        bool isConstructor = _constructorsQueued < ConstructorsToProduce;
        int typeIndex = isConstructor ? _constructorTypeIndex : _armyCycleTypeIndexes[_armyCycleStep % _armyCycleTypeIndexes.Length];

        var rejection = world.TryEnqueueProduction(factoryIndex, typeIndex, 1);
        Record(rejection);
        if (rejection != OrderRejection.None)
            return;
        if (isConstructor)
            _constructorsQueued++;
        else
            _armyCycleStep++;
    }

    /// <summary>The second tier: one advanced constructor, then heavy tanks.</summary>
    void ProduceAtTheAdvancedPlant(SimulationWorld world, int factoryIndex)
    {
        bool isAdvancedConstructor = _advancedConstructorsQueued < AdvancedConstructorsToProduce;
        var rejection = world.TryEnqueueProduction(factoryIndex, isAdvancedConstructor ? _advancedConstructorTypeIndex : _heavyTankTypeIndex, 1);
        Record(rejection);
        if (rejection == OrderRejection.None && isAdvancedConstructor)
            _advancedConstructorsQueued++;
    }

    void SendTheArmy(SimulationWorld world, View view)
    {
        bool waveIsDue = world.TickNumber - _lastWaveTick >= SecondsBetweenWaves * _ticksPerSecond;
        if (view.Army.Count < ArmySizeForAWave || !waveIsDue)
            return;

        float targetX;
        float targetY;
        if (view.EnemyCommanderIndex >= 0)
        {
            targetX = world.GetPositionX(view.EnemyCommanderIndex);
            targetY = world.GetPositionY(view.EnemyCommanderIndex);
        }
        else
        {
            // The enemy Commander is not in sight: the army goes to where the enemy started (which the AI knows from the map).
            var enemyStart = _rules.TeamStarts.FirstOrDefault(teamStart => teamStart.TeamIndex != _team);
            if (enemyStart is null)
                return;
            targetX = enemyStart.PositionX;
            targetY = enemyStart.PositionY;
        }

        _lastWaveTick = world.TickNumber;
        OrdersIssued++;
        if (world.IssueMoveOrder(view.Army, Math.Clamp(targetX, 0f, world.Width - 0.01f), Math.Clamp(targetY, 0f, world.Height - 0.01f)) == 0)
            OrdersRejected++;
    }

    void Record(OrderRejection rejection)
    {
        OrdersIssued++;
        if (rejection != OrderRejection.None)
            OrdersRejected++;
    }
}
