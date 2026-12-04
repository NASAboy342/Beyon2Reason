using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Fog of war and radar. Every team of the game rules has a <see cref="VisibilityMap"/>; one team is the "viewer": the snapshot is
/// written the way that team sees the world. Its own units are always shown. An enemy unit is shown in full when it stands on a
/// visible cell, as an anonymous dot (no type, no health) when only radar covers its cell, and is left out otherwise (hidden: its
/// position is not written at all). Without a viewer (the default) nothing is hidden. The AI asks the same map what it may see.
/// </summary>
public sealed partial class SimulationWorld
{
    /// <summary>Visibility is recomputed this often (in ticks): a unit that just moved shows up at most this late.</summary>
    const int TicksBetweenVisibilityUpdates = 5;

    VisibilityMap? _visibilityMap;
    int _fogViewerTeam = -1;

    /// <summary>The team whose view the snapshot shows, or null when there is no fog.</summary>
    public int? FogViewerTeam => _fogViewerTeam >= 0 ? _fogViewerTeam : null;

    public int FogColumnCount => _navigationGrid.ColumnCount;
    public int FogRowCount => _navigationGrid.RowCount;

    /// <summary>Turns fog on for the teams of the game rules; the snapshot then shows the world the way <paramref name="viewerTeam"/> sees it.</summary>
    /// <exception cref="InvalidOperationException">There are no game rules.</exception>
    public void EnableFogOfWar(int viewerTeam)
    {
        if (_gameRules is null)
            throw new InvalidOperationException("Fog of war needs the game rules (they name the teams).");
        if (!_gameRules.TeamStarts.Any(teamStart => teamStart.TeamIndex == viewerTeam))
            throw new ArgumentException($"Team {viewerTeam} is not one of the teams of the game.", nameof(viewerTeam));

        _visibilityMap = new VisibilityMap(_navigationGrid, _gameRules.TeamStarts.Select(teamStart => teamStart.TeamIndex));
        _fogViewerTeam = viewerTeam;
        UpdateFogOfWar();
    }

    public void DisableFogOfWar()
    {
        _visibilityMap = null;
        _fogViewerTeam = -1;
    }

    /// <summary>The state of the map under a point for a team: 0 unexplored, 1 explored, 2 radar, 3 visible. Everything is visible without fog.</summary>
    public byte GetFogState(int team, float positionX, float positionY) =>
        _visibilityMap is not null && _visibilityMap.Tracks(team) ? _visibilityMap.StateAt(team, positionX, positionY) : VisibilityMap.Visible;

    /// <summary>Whether a team can see a unit right now (its own units, and everything when there is no fog).</summary>
    public bool IsVisibleToTeam(int team, int unitIndex) =>
        _team[unitIndex] == team || GetFogState(team, _positionX[unitIndex], _positionY[unitIndex]) == VisibilityMap.Visible;

    /// <summary>The visibility of a team as text for the UI (2 bits per cell, see <see cref="VisibilityMap.EncodeBase64"/>).</summary>
    public string EncodeFogOfWar(int team) => _visibilityMap!.EncodeBase64(team);

    void UpdateFogOfWar()
    {
        var visibilityMap = _visibilityMap;
        if (visibilityMap is null)
            return;

        foreach (int team in visibilityMap.Teams)
            visibilityMap.BeginUpdate(team);

        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            int team = _team[unitIndex];
            if (_isAlive[unitIndex] == 0 || _buildProgress[unitIndex] < 1f || !visibilityMap.Tracks(team))
                continue;

            var unitDefinition = _unitDefinitions[_unitTypeIndex[unitIndex]];
            if (unitDefinition.SightRange > 0 || unitDefinition.RadarRange > 0)
                visibilityMap.AddSource(team, _positionX[unitIndex], _positionY[unitIndex], unitDefinition.SightRange, unitDefinition.RadarRange);
        }

        foreach (int team in visibilityMap.Teams)
            visibilityMap.EndUpdate(team);
    }

    /// <summary>Called every tick; recomputes the maps every few ticks.</summary>
    void AdvanceFogOfWar()
    {
        if (_visibilityMap is not null && TickNumber % TicksBetweenVisibilityUpdates == 0)
            UpdateFogOfWar();
    }
}
