using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// A way to put a huge war on the map at once, to see how the whole stack (simulation, stream, drawing) copes: every team gets an army,
/// a block of units on its own side, and the armies are sent at each other's start. It is a stress test and a spectacle, not a game rule.
/// </summary>
public sealed partial class SimulationWorld
{
    const float StressAreaPerUnit = 400f;
    const float StressMaximumBlockWidth = 1200f;
    const float StressMaximumBlockHeight = 3600f;

    /// <summary>
    /// Adds <paramref name="unitsPerTeam"/> units to every team of the game rules (60% raiders, 25% assault tanks, 15% artillery tanks),
    /// scattered over a block around the team's start, and orders each army to walk to the start of the next team. Deterministic for a seed.
    /// Returns how many units were added in all.
    /// </summary>
    /// <exception cref="InvalidOperationException">There are no game rules or unit definitions.</exception>
    public int SpawnArmies(int unitsPerTeam, uint seed)
    {
        if (_gameRules is null || _unitDefinitions.Length == 0)
            throw new InvalidOperationException("Spawning armies needs the unit definitions and the game rules.");
        if (unitsPerTeam < 1)
            throw new ArgumentException("There must be at least one unit per team.", nameof(unitsPerTeam));

        int raiderTypeIndex = FindUnitTypeIndex("raider");
        int assaultTypeIndex = FindUnitTypeIndex("assaultTank");
        int artilleryTypeIndex = FindUnitTypeIndex("artilleryTank");
        var teamStarts = _gameRules.TeamStarts;

        float blockWidth = Math.Min(StressMaximumBlockWidth, MathF.Sqrt(unitsPerTeam * StressAreaPerUnit));
        float blockHeight = Math.Min(StressMaximumBlockHeight, unitsPerTeam * StressAreaPerUnit / blockWidth);

        int added = 0;
        var armies = new List<int>[teamStarts.Count];
        for (int teamPosition = 0; teamPosition < teamStarts.Count; teamPosition++)
        {
            var teamStart = teamStarts[teamPosition];
            armies[teamPosition] = new List<int>(unitsPerTeam);
            for (int unitNumber = 0; unitNumber < unitsPerTeam; unitNumber++)
            {
                uint unitKey = (uint)(teamStart.TeamIndex * 1_000_003 + unitNumber);
                float roll = SimulationRandom.ToFraction(SimulationRandom.HashValues(seed, unitKey, 1));
                int typeIndex = roll < 0.60f ? raiderTypeIndex : roll < 0.85f ? assaultTypeIndex : artilleryTypeIndex;
                float positionX = teamStart.PositionX - blockWidth / 2 + SimulationRandom.ToFraction(SimulationRandom.HashValues(seed, unitKey, 2)) * blockWidth;
                float positionY = teamStart.PositionY - blockHeight / 2 + SimulationRandom.ToFraction(SimulationRandom.HashValues(seed, unitKey, 3)) * blockHeight;
                positionX = Math.Clamp(positionX, 1f, Width - 1f);
                positionY = Math.Clamp(positionY, 1f, Height - 1f);

                armies[teamPosition].Add(AddUnit(typeIndex, teamStart.TeamIndex, positionX, positionY));
                added++;
            }
        }

        for (int teamPosition = 0; teamPosition < teamStarts.Count; teamPosition++)
        {
            var enemyStart = teamStarts[(teamPosition + 1) % teamStarts.Count];
            IssueMoveOrder(armies[teamPosition], enemyStart.PositionX, enemyStart.PositionY);
        }
        return added;
    }

    int FindUnitTypeIndex(string identifier)
    {
        int typeIndex = Array.FindIndex(_unitDefinitions, unitDefinition => string.Equals(unitDefinition.Identifier, identifier, StringComparison.OrdinalIgnoreCase));
        if (typeIndex < 0)
            throw new InvalidOperationException($"The unit definitions have no '{identifier}'.");
        return typeIndex;
    }
}
