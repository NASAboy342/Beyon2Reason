using Beyon2Reason.Enums;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// The endless loop of the game ("war without reason"): nobody wins and nobody is eliminated.
///   - Dominance is the only score. A team earns it from the metal spots it holds (per second) and from what it destroys, and it
///     decays, so nobody can rest.
///   - A dead Commander is a humiliation, not an ending: the killer is paid a bounty and earns Dominance, the victim loses part of its
///     stock and of its Dominance, and its Commander comes back after a delay. A team that has nothing left comes back at its
///     fallback position with a small kit.
/// Active only when combat is on and the game rules are known. All of it runs serially on the tick thread.
/// </summary>
public sealed partial class SimulationWorld
{
    const float FallbackKitRingRadius = 40f;

    bool _endlessEnabled;
    int _commanderTypeIndex = -1;
    readonly double[] _dominanceOfTeam = new double[TeamSlotCount];
    readonly double[] _respawnSecondsLeftOfTeam = new double[TeamSlotCount];
    readonly bool[] _respawnIsPendingOfTeam = new bool[TeamSlotCount];
    readonly int[] _metalSpotsHeldOfTeam = new int[TeamSlotCount];

    void InitializeEndlessLoop()
    {
        _commanderTypeIndex = Array.FindIndex(_unitDefinitions, unitDefinition => unitDefinition.Kind == UnitKind.Commander);
        _endlessEnabled = _combatEnabled && _gameRules is not null && _commanderTypeIndex >= 0;
    }

    public double GetDominance(int team) => _dominanceOfTeam[team];
    public int GetMetalSpotsHeld(int team) => _metalSpotsHeldOfTeam[team];
    public bool IsRespawnPending(int team) => _respawnIsPendingOfTeam[team];
    public double GetRespawnSecondsLeft(int team) => _respawnIsPendingOfTeam[team] ? Math.Max(0, _respawnSecondsLeftOfTeam[team]) : 0;

    void AdvanceEndlessLoop(float secondsPerTick)
    {
        if (!_endlessEnabled)
            return;

        double secondsInThisTick = secondsPerTick;
        var dominanceRules = _gameRules!.Dominance;
        for (int team = 0; team < TeamSlotCount; team++)
        {
            double dominance = _dominanceOfTeam[team];
            dominance += _metalSpotsHeldOfTeam[team] * dominanceRules.PointsPerMetalSpotPerSecond * secondsInThisTick;
            dominance -= dominance * dominanceRules.DecayFractionPerSecond * secondsInThisTick;
            _dominanceOfTeam[team] = dominance;

            if (_respawnIsPendingOfTeam[team])
            {
                _respawnSecondsLeftOfTeam[team] -= secondsInThisTick;
                if (_respawnSecondsLeftOfTeam[team] <= 0)
                    RespawnCommander(team);
            }
        }
    }

    /// <summary>Called for every unit that dies, before its slot is reset. Pays the killer and, for a Commander, starts the respawn.</summary>
    void OnUnitKilled(int unitIndex, int killerTeam, UnitDefinition unitDefinition, bool wasCompleted)
    {
        int victimTeam = _team[unitIndex];
        if (!_endlessEnabled || !wasCompleted || killerTeam == victimTeam)
            return;

        var dominanceRules = _gameRules!.Dominance;
        _dominanceOfTeam[killerTeam] += dominanceRules.PointsPerDestroyedMetalCost * unitDefinition.MetalCost;

        if (unitDefinition.Kind != UnitKind.Commander)
            return;

        var respawnRules = _gameRules.CommanderRespawn;
        _metalStock[killerTeam] += respawnRules.BountyFraction * unitDefinition.MetalCost;
        _dominanceOfTeam[killerTeam] += dominanceRules.PointsPerCommanderKill;

        _metalStock[victimTeam] *= 1 - respawnRules.StockPenaltyFraction;
        _energyStock[victimTeam] *= 1 - respawnRules.StockPenaltyFraction;
        _dominanceOfTeam[victimTeam] *= 1 - dominanceRules.CommanderDeathLossFraction;

        bool teamHasAStart = _gameRules.TeamStarts.Any(teamStart => teamStart.TeamIndex == victimTeam);
        if (teamHasAStart && !_respawnIsPendingOfTeam[victimTeam])
        {
            _respawnIsPendingOfTeam[victimTeam] = true;
            _respawnSecondsLeftOfTeam[victimTeam] = respawnRules.DelaySeconds;
        }
    }

    /// <summary>The Commander is back: at the start position, or, when the team has no living unit at all, at the fallback position with the kit.</summary>
    void RespawnCommander(int team)
    {
        _respawnIsPendingOfTeam[team] = false;
        _respawnSecondsLeftOfTeam[team] = 0;

        var teamStart = _gameRules!.TeamStarts.First(start => start.TeamIndex == team);
        bool hasNothingLeft = !HasAnyLivingUnit(team);
        if (!hasNothingLeft)
        {
            AddUnit(_commanderTypeIndex, team, teamStart.PositionX, teamStart.PositionY);
            return;
        }

        var kit = _gameRules.FallbackStartKit;
        _metalStock[team] = Math.Max(_metalStock[team], kit.Resources.Metal);
        _energyStock[team] = Math.Max(_energyStock[team], kit.Resources.Energy);
        AddUnit(_commanderTypeIndex, team, teamStart.FallbackPositionX, teamStart.FallbackPositionY);
        SpawnFallbackKit(team, kit, teamStart.FallbackPositionX, teamStart.FallbackPositionY);
    }

    bool HasAnyLivingUnit(int team)
    {
        for (int unitIndex = 0; unitIndex < UnitCount; unitIndex++)
        {
            if (_isAlive[unitIndex] != 0 && _team[unitIndex] == team)
                return true;
        }
        return false;
    }

    /// <summary>The kit units appear on a small ring around the returning Commander.</summary>
    void SpawnFallbackKit(int team, FallbackStartKit kit, float centerX, float centerY)
    {
        for (int kitIndex = 0; kitIndex < kit.UnitIdentifiers.Count; kitIndex++)
        {
            int unitTypeIndex = Array.FindIndex(_unitDefinitions,
                unitDefinition => string.Equals(unitDefinition.Identifier, kit.UnitIdentifiers[kitIndex], StringComparison.OrdinalIgnoreCase));
            if (unitTypeIndex < 0)
                continue;

            double angle = kitIndex * 2.0 * Math.PI / Math.Max(1, kit.UnitIdentifiers.Count);
            float positionX = Math.Clamp(centerX + FallbackKitRingRadius * (float)Math.Cos(angle), 0f, Width - 0.01f);
            float positionY = Math.Clamp(centerY + FallbackKitRingRadius * (float)Math.Sin(angle), 0f, Height - 0.01f);
            AddUnit(unitTypeIndex, team, positionX, positionY);
        }
    }
}
