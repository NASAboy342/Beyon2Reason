using Beyon2Reason.Helper;
using Beyon2Reason.Models;
using Newtonsoft.Json;

namespace Beyon2Reason.Services;

public sealed class GameRulesService : IGameRulesService
{
    /// <exception cref="InvalidOperationException">The rules are invalid; the message lists every problem.</exception>
    public GameRulesService(GameRules gameRules, IUnitDefinitionCatalog unitDefinitionCatalog)
    {
        var problems = GameRulesValidator.FindProblems(gameRules, unitDefinitionCatalog);
        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The game rules are invalid:" + Environment.NewLine + "- " + string.Join(Environment.NewLine + "- ", problems));
        }
        Rules = gameRules;
    }

    public GameRules Rules { get; }

    public static GameRulesService LoadFromFile(string filePath, IUnitDefinitionCatalog unitDefinitionCatalog)
    {
        if (!File.Exists(filePath))
        {
            throw new InvalidOperationException($"The game rules file was not found: {filePath}");
        }
        return FromJson(File.ReadAllText(filePath), unitDefinitionCatalog);
    }

    public static GameRulesService FromJson(string json, IUnitDefinitionCatalog unitDefinitionCatalog)
    {
        GameRules? gameRules;
        try
        {
            gameRules = JsonHelper.Deserialize<GameRules>(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The game rules could not be read: {exception.Message}");
        }
        return new GameRulesService(gameRules ?? new GameRules(), unitDefinitionCatalog);
    }
}
