using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

public interface IEvolutionRuleSettingsService
{
    EvolutionRuleSettings Get();

    /// <summary>Sets the complete list of rules that differ from the shipped values; applied to the running world at once and kept for the next start.</summary>
    /// <exception cref="ArgumentException">An unknown rule, a number outside its range (or not a whole number for a whole-number rule), or a combination the rules checker refuses.</exception>
    EvolutionRuleSettings Update(IReadOnlyDictionary<string, double>? values);

    /// <summary>Back to the shipped values; the saved changes are removed.</summary>
    EvolutionRuleSettings Reset();
}
