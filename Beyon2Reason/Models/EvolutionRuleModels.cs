namespace Beyon2Reason.Models;

public class EvolutionRuleGroup
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
}

/// <summary>One rule the user may change while the world runs, with its range and how it stands now.</summary>
public class EvolutionRuleInfo
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string Group { get; set; } = "";
    public string Help { get; set; } = "";
    public string Unit { get; set; } = "";
    public double Minimum { get; set; }
    public double Maximum { get; set; }
    public double Step { get; set; }
    public bool IsInteger { get; set; }
    public double Value { get; set; }
    /// <summary>The number in GameData/evolutionRules.json (what "reset" goes back to).</summary>
    public double ShippedValue { get; set; }
    public bool IsChanged { get; set; }
}

/// <summary>A starting point to play from: complete values for the rules it changes (the shipped value times a factor, kept inside the range).</summary>
public class EvolutionRulePreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public Dictionary<string, double> Values { get; set; } = new();
}

public class EvolutionRuleSettings
{
    public List<EvolutionRuleInfo> Rules { get; set; } = new();
    public List<EvolutionRuleGroup> Groups { get; set; } = new();
    public List<EvolutionRulePreset> Presets { get; set; } = new();
    public bool HasOverrides { get; set; }
}

public class UpdateRulesRequest
{
    /// <summary>The complete set of rules that differ from the shipped values.</summary>
    public Dictionary<string, double>? Values { get; set; }
}
