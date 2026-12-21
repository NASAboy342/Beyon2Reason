using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;

namespace Beyon2Reason.Services;

public class EvolutionCreatureService : IEvolutionCreatureService
{
    public const int MaximumNameLength = 60;
    public const int MaximumDescriptionLength = 300;

    readonly IEvolutionService evolutionService;
    readonly IEvolutionCreatureRepository repository;
    readonly EvolutionRules rules;
    readonly EvolutionGenomeValidator validator;

    public EvolutionCreatureService(IEvolutionService evolutionService, IEvolutionCreatureRepository repository, IEvolutionRulesService rulesService)
    {
        this.evolutionService = evolutionService;
        this.repository = repository;
        rules = rulesService.Rules;
        validator = new EvolutionGenomeValidator(rules);
    }

    public EvolutionDesignCatalog GetCatalog()
    {
        var catalog = new EvolutionDesignCatalog
        {
            BondDistanceFactor = EvolutionWorld.BondDistanceFactor,
            BondLength = 2 * EvolutionWorld.BondDistanceFactor * rules.For(EvolutionDotType.Core).Radius,
            RadarSectorCount = rules.RadarSectorCount,
            ClassNames = Enum.GetNames<EvolutionSenseClass>().Select(ToCamelCase).ToList(),
            HiddenNeuronsPerBrainDot = rules.HiddenNeuronsPerBrainDot,
            ChannelsPerNode = EvolutionGenome.ChannelsPerNode,
            CoreEnergyCapacity = rules.CoreEnergyCapacity,
            EnergyStorageCapacity = rules.EnergyStorageCapacity,
            Limits = new EvolutionDesignLimits
            {
                MaximumBodyDots = rules.MaximumDotsPerGenome,
                MaximumHiddenNeurons = EvolutionGenomeLimits.MaximumHiddenNeuronCount,
                MaximumConnections = EvolutionGenomeLimits.MaximumConnectionCount,
                MaximumConnectionWeight = EvolutionGenomeLimits.MaximumConnectionWeight,
                MaximumNameLength = MaximumNameLength,
                MaximumDescriptionLength = MaximumDescriptionLength,
            },
            LifeLimits = new EvolutionLifeLimits
            {
                ReproductionFraction = new EvolutionRange { Minimum = EvolutionGenomeLimits.MinimumReproductionFraction, Maximum = EvolutionGenomeLimits.MaximumReproductionFraction },
                ReproductionCooldownSeconds = new EvolutionRange { Minimum = rules.MinimumReproductionCooldownSeconds, Maximum = rules.MaximumReproductionCooldownSeconds },
                OffspringEnergy = new EvolutionRange { Minimum = EvolutionGenomeLimits.MinimumOffspringEnergy, Maximum = EvolutionGenomeLimits.MaximumOffspringEnergy },
                DispersalDistance = new EvolutionRange { Minimum = EvolutionGenomeLimits.MinimumDispersalDistance, Maximum = EvolutionGenomeLimits.MaximumDispersalDistance },
                MutationChance = new EvolutionRange { Minimum = EvolutionGenomeLimits.MinimumMutationChance, Maximum = EvolutionGenomeLimits.MaximumMutationChance },
            },
        };
        foreach (EvolutionDotType dotType in Enum.GetValues<EvolutionDotType>())
            catalog.DotTypes.Add(DescribeDotType(dotType));
        return catalog;
    }

    public List<EvolutionCreatureTemplate> GetTemplates() =>
        EvolutionSeedGenomes.Names.Select(name => new EvolutionCreatureTemplate { Name = name, Genome = EvolutionSeedGenomes.Create(name, rules) }).ToList();

    public List<EvolutionCreatureInfo> List() => repository.List().Select(Summarise).ToList();

    public EvolutionCreatureDesign Get(string id)
    {
        RequireValidId(id);
        return repository.Read(id) ?? throw new ArgumentException($"There is no readable creature '{id}'.");
    }

    public EvolutionCreatureDesign Save(EvolutionCreatureRequest? request)
    {
        string name = (request?.Name ?? "").Trim();
        if (name.Length == 0 || name.Length > MaximumNameLength)
            throw new ArgumentException($"The name must be 1 to {MaximumNameLength} characters.");
        string id = CreatureNameHelper.IdFromName(name);
        if (id.Length == 0)
            throw new ArgumentException("The name needs at least one letter or digit.");
        string description = (request!.Description ?? "").Trim();
        if (description.Length > MaximumDescriptionLength)
            throw new ArgumentException($"The note must be at most {MaximumDescriptionLength} characters.");
        validator.Validate(request.Genome);

        DateTime now = DateTime.UtcNow;
        EvolutionCreatureDesign? existing = repository.Read(id);
        var design = new EvolutionCreatureDesign
        {
            Id = id,
            Name = name,
            Description = description,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            Genome = request.Genome!,
        };
        repository.Write(design);
        return design;
    }

    public void Delete(string id)
    {
        RequireValidId(id);
        if (!repository.Delete(id))
            throw new ArgumentException($"There is no creature '{id}'.");
    }

    public void Spawn(string id, float? positionX, float? positionY)
    {
        if (positionX is null || positionY is null)
            throw new ArgumentException("spawn needs positionX and positionY.");
        EvolutionCreatureDesign design = Get(id);
        evolutionService.SpawnGenome(design.Genome, positionX.Value, positionY.Value);
    }

    static EvolutionCreatureInfo Summarise(EvolutionCreatureDesign design) => new()
    {
        Id = design.Id,
        Name = design.Name,
        Description = design.Description,
        DotCount = design.Genome.Body.Count,
        HiddenNeuronCount = design.Genome.HiddenNeuronCount,
        ConnectionCount = design.Genome.Connections.Count,
        UpdatedAtUtc = design.UpdatedAtUtc,
    };

    EvolutionDesignDotType DescribeDotType(EvolutionDotType dotType)
    {
        EvolutionDotTypeRules dotRules = rules.For(dotType);
        return new EvolutionDesignDotType
        {
            Name = ToCamelCase(dotType.ToString()),
            Id = (int)dotType,
            Placeable = dotType != EvolutionDotType.Core && dotType != EvolutionDotType.Fat,
            BuildCost = dotRules.BuildCost,
            UpkeepPerSecond = rules.BasalEnergyPerDotPerSecond + ExtraUpkeepPerSecond(dotType),
            Health = dotRules.Health,
            Weight = dotRules.Weight,
            Radius = dotRules.Radius,
            Nutrition = dotRules.Nutrition,
            IsRigid = dotRules.IsRigid,
            InputChannels = EvolutionChannels.InputChannelCount(dotType, rules),
            OutputChannels = EvolutionChannels.OutputChannelCount(dotType),
            Description = DescriptionOf(dotType),
        };
    }

    float ExtraUpkeepPerSecond(EvolutionDotType dotType) => dotType switch
    {
        EvolutionDotType.Brain => rules.BrainEnergyPerDotPerSecond,
        EvolutionDotType.Radar => rules.RadarEnergyPerSecond,
        EvolutionDotType.TouchSensor => rules.TouchEnergyPerSecond,
        _ => 0,
    };

    static string DescriptionOf(EvolutionDotType dotType) => dotType switch
    {
        EvolutionDotType.Core => "The genome and the energy pool. Every creature has exactly one; it grows and copies the rest.",
        EvolutionDotType.Mouth => "Bites what it touches (never its own body or own kind) and turns it into energy.",
        EvolutionDotType.EnergyStorage => "Adds to the energy the creature can hold.",
        EvolutionDotType.Brain => "Lets the creature think: every brain dot allows hidden neurons. Without a working brain, motion and motor dots act at random.",
        EvolutionDotType.Motor => "A twister: one output turns whatever hangs on it.",
        EvolutionDotType.Radar => "Sees what is near, in sectors around it, told apart by class (own body, kin, other kind, food).",
        EvolutionDotType.TouchSensor => "Feels what touches it, by class.",
        EvolutionDotType.Armor => "Tough and heavy: more health, slow to heal.",
        EvolutionDotType.Motion => "A thruster: two outputs push the creature along the dot's own facing.",
        EvolutionDotType.Leaf => "Catches light for energy. Turns to wood when left in the dark.",
        EvolutionDotType.Wood => "Light and rigid: a stiff frame.",
        EvolutionDotType.Fat => "Spare energy made by the world beside a storage dot. Not designable.",
        _ => "",
    };

    static string ToCamelCase(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    static void RequireValidId(string id)
    {
        if (!CreatureNameHelper.IsValidId(id))
            throw new ArgumentException("That is not a creature id.");
    }
}
