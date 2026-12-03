using Beyon2Reason.Helper;
using Beyon2Reason.Services;

namespace Beyon2Reason.Api;

public static class GameEndpoints
{
    public static void MapGameEndpoints(
        this WebApplication webApplication,
        IUnitDefinitionCatalog unitDefinitionCatalog,
        IGameRulesService gameRulesService)
    {
        // The data the UI needs to draw build menus and the map: every unit type (in index order) and the rules.
        webApplication.MapGet("/api/game/definitions", () =>
            EndpointHelpers.Try(() => Task.FromResult(JsonHelper.Ok(new
            {
                unitDefinitions = unitDefinitionCatalog.UnitDefinitions,
                gameRules = gameRulesService.Rules,
            }))));
    }
}
