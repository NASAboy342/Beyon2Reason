namespace Beyon2Reason.Helper;

/// <summary>Where the app keeps what the player makes: the per-user application data folder, or BEYON2REASON_DATA_DIR (used by tests and dev runs).</summary>
public static class DataDirectory
{
    public static string Path()
    {
        string? overridePath = Environment.GetEnvironmentVariable("BEYON2REASON_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overridePath))
            return overridePath;
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Beyon2Reason");
    }

    public static string EvolutionSavesPath() => System.IO.Path.Combine(Path(), "evolution-saves");

    public static string EvolutionCreaturesPath() => System.IO.Path.Combine(Path(), "evolution-creatures");

    public static string EvolutionRuleOverridesPath() => System.IO.Path.Combine(Path(), "evolution-rule-overrides.json");
}
