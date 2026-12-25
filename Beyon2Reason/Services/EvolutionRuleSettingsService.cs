using System.Reflection;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Beyon2Reason.Repositories;
using Newtonsoft.Json;

namespace Beyon2Reason.Services;

/// <summary>
/// Changes the rules of the running world. The world reads the shared <see cref="EvolutionRules"/> object every tick, so setting a property takes effect
/// at once; the user's changes are saved as a small overrides file and applied again at the next start. The shipped GameData file is never written.
/// </summary>
public class EvolutionRuleSettingsService : IEvolutionRuleSettingsService
{
    const double SameValueTolerance = 1e-9;

    readonly EvolutionRules liveRules;
    readonly IEvolutionRuleOverridesRepository repository;
    readonly Dictionary<string, double> shippedValues = new();
    readonly object changeLock = new();
    Dictionary<string, double> overrides = new();

    /// <summary>Remembers the shipped numbers (what the rules are right now), then applies the saved changes, if any and valid.</summary>
    public EvolutionRuleSettingsService(EvolutionRules liveRules, IEvolutionRuleOverridesRepository repository)
    {
        this.liveRules = liveRules;
        this.repository = repository;
        foreach (EvolutionRuleDefinition definition in EvolutionRuleCatalog.Definitions)
            shippedValues[definition.Key] = ReadFrom(liveRules, definition);

        Dictionary<string, double>? saved = repository.Load();
        if (saved is null)
            return;
        var usable = saved.Where(entry => EvolutionRuleCatalog.Find(entry.Key) is { } definition && IsAllowed(definition, entry.Value)).ToDictionary(entry => entry.Key, entry => entry.Value);
        if (TryApply(usable, out _))
            overrides = DropShippedValues(usable);
    }

    public EvolutionRuleSettings Get()
    {
        lock (changeLock)
            return Describe();
    }

    public EvolutionRuleSettings Update(IReadOnlyDictionary<string, double>? values)
    {
        lock (changeLock)
        {
            var requested = new Dictionary<string, double>();
            foreach (var (key, value) in values ?? new Dictionary<string, double>())
            {
                EvolutionRuleDefinition definition = EvolutionRuleCatalog.Find(key) ?? throw new ArgumentException($"'{key}' is not a rule that can be changed.");
                RequireAllowed(definition, value);
                requested[key] = value;
            }

            Dictionary<string, double> changes = DropShippedValues(requested);
            if (!TryApply(changes, out string problem))
                throw new ArgumentException(problem);
            overrides = changes;
            if (overrides.Count == 0)
                repository.Delete();
            else
                repository.Save(overrides);
            return Describe();
        }
    }

    public EvolutionRuleSettings Reset()
    {
        lock (changeLock)
        {
            TryApply(new Dictionary<string, double>(), out _);
            overrides = new Dictionary<string, double>();
            repository.Delete();
            return Describe();
        }
    }

    // ------------------------------------------------------------------ the work

    /// <summary>Checks the result on a copy first, so a refused combination never touches the running world; then sets the live rules (the shipped value for every rule without a change).</summary>
    bool TryApply(Dictionary<string, double> changes, out string problem)
    {
        EvolutionRules trial = CopyOf(liveRules);
        WriteAll(trial, changes);
        List<string> problems = EvolutionRulesService.FindProblems(trial);
        problem = string.Join(" ", problems);
        if (problems.Count > 0)
            return false;
        WriteAll(liveRules, changes);
        return true;
    }

    void WriteAll(EvolutionRules rules, Dictionary<string, double> changes)
    {
        foreach (EvolutionRuleDefinition definition in EvolutionRuleCatalog.Definitions)
            WriteTo(rules, definition, changes.TryGetValue(definition.Key, out double changed) ? changed : shippedValues[definition.Key]);
    }

    Dictionary<string, double> DropShippedValues(Dictionary<string, double> values) =>
        values.Where(entry => Math.Abs(entry.Value - shippedValues[entry.Key]) > SameValueTolerance).ToDictionary(entry => entry.Key, entry => entry.Value);

    EvolutionRuleSettings Describe()
    {
        var settings = new EvolutionRuleSettings { HasOverrides = overrides.Count > 0 };
        settings.Groups.AddRange(EvolutionRuleCatalog.Groups);
        foreach (EvolutionRuleDefinition definition in EvolutionRuleCatalog.Definitions)
        {
            double shipped = shippedValues[definition.Key];
            double value = ReadFrom(liveRules, definition);
            settings.Rules.Add(new EvolutionRuleInfo
            {
                Key = definition.Key,
                Label = definition.Label,
                Group = definition.GroupId,
                Help = definition.Help,
                Unit = definition.Unit,
                Minimum = definition.Minimum,
                Maximum = definition.Maximum,
                Step = definition.Step,
                IsInteger = definition.IsInteger,
                Value = value,
                ShippedValue = shipped,
                IsChanged = Math.Abs(value - shipped) > SameValueTolerance,
            });
        }
        foreach (var (id, name, description, factors) in EvolutionRuleCatalog.Presets)
        {
            var preset = new EvolutionRulePreset { Id = id, Name = name, Description = description };
            foreach (var (key, factor) in factors)
                preset.Values[key] = ScaledAndKeptInRange(EvolutionRuleCatalog.Find(key)!, shippedValues[key] * factor);
            settings.Presets.Add(preset);
        }
        return settings;
    }

    static double ScaledAndKeptInRange(EvolutionRuleDefinition definition, double value)
    {
        double onStep = Math.Round(value / definition.Step) * definition.Step;
        double inRange = Math.Min(definition.Maximum, Math.Max(definition.Minimum, onStep));
        return Math.Round(inRange, 6);
    }

    static bool IsAllowed(EvolutionRuleDefinition definition, double value) =>
        double.IsFinite(value) && value >= definition.Minimum && value <= definition.Maximum && (!definition.IsInteger || value == Math.Floor(value));

    static void RequireAllowed(EvolutionRuleDefinition definition, double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentException($"{definition.Label}: the value must be a number.");
        if (value < definition.Minimum || value > definition.Maximum)
            throw new ArgumentException($"{definition.Label}: the value must be between {definition.Minimum} and {definition.Maximum}.");
        if (definition.IsInteger && value != Math.Floor(value))
            throw new ArgumentException($"{definition.Label}: the value must be a whole number.");
    }

    static PropertyInfo PropertyOf(EvolutionRuleDefinition definition) =>
        typeof(EvolutionRules).GetProperty(definition.PropertyName) ?? throw new InvalidOperationException($"EvolutionRules has no property {definition.PropertyName}.");

    static double ReadFrom(EvolutionRules rules, EvolutionRuleDefinition definition) => Convert.ToDouble(PropertyOf(definition).GetValue(rules));

    static void WriteTo(EvolutionRules rules, EvolutionRuleDefinition definition, double value)
    {
        PropertyInfo property = PropertyOf(definition);
        property.SetValue(rules, Convert.ChangeType(value, property.PropertyType));
    }

    static EvolutionRules CopyOf(EvolutionRules rules) =>
        JsonConvert.DeserializeObject<EvolutionRules>(JsonHelper.Serialize(rules), new JsonSerializerSettings { ContractResolver = JsonHelper.Settings.ContractResolver, ObjectCreationHandling = ObjectCreationHandling.Replace })!;
}
