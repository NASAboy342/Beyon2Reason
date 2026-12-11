namespace Beyon2Reason.Helper;

/// <summary>Where the game data files are found. They are copied next to the program in Debug and Release alike.</summary>
public static class GameDataPaths
{
    public static string UnitDefinitionsFilePath() =>
        Path.Combine(AppContext.BaseDirectory, "GameData", "unitDefinitions.json");

    public static string GameRulesFilePath() =>
        Path.Combine(AppContext.BaseDirectory, "GameData", "gameRules.json");

    public static string EvolutionRulesFilePath() =>
        Path.Combine(AppContext.BaseDirectory, "GameData", "evolutionRules.json");
}
