namespace Beyon2Reason.Repositories;

/// <summary>Where the user's changes to the rules are kept (one small file). Persistence only.</summary>
public interface IEvolutionRuleOverridesRepository
{
    /// <summary>The saved changes (rule key → number), or null when there is none or the file is damaged.</summary>
    Dictionary<string, double>? Load();

    /// <summary>Atomic: a crash never leaves half a file.</summary>
    void Save(Dictionary<string, double> overrides);

    void Delete();
}
