using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>The validated rules and map of the game (loaded once).</summary>
public interface IGameRulesService
{
    GameRules Rules { get; }
}
