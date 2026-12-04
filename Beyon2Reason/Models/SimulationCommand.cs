namespace Beyon2Reason.Models;

/// <summary>A JSON text frame sent by the client over /sim: setCount, pause, resume, reset, move, moveFormation, startGame, build, assist or produce.</summary>
public class SimulationCommand
{
    public string? Type { get; set; }
    public int? Count { get; set; }

    /// <summary>For "move": the units to order, by index. Left out means every unit.</summary>
    public int[]? UnitIndices { get; set; }

    /// <summary>For "move" and "build": where the units walk to, or where the structure is placed.</summary>
    public float? DestinationX { get; set; }
    public float? DestinationY { get; set; }

    /// <summary>For "build" and "produce": the identifier of the unit type in unitDefinitions.json, for example "solarCollector".</summary>
    public string? UnitTypeIdentifier { get; set; }

    /// <summary>For "assist": the structure under construction to help with.</summary>
    public int? TargetUnitIndex { get; set; }

    /// <summary>For "startGame": whether an AI plays the other team. Left out means yes.</summary>
    public bool? OpponentAi { get; set; }

    /// <summary>For "startGame": whether the fog of war hides what team 0 cannot see. Left out means yes.</summary>
    public bool? FogOfWar { get; set; }

    /// <summary>For "moveFormation": the places of the drawn formation as a flat list x0, y0, x1, y1, ... (the units are <see cref="UnitIndices"/>).</summary>
    public float[]? FormationPoints { get; set; }

    /// <summary>For "produce": the factory whose queue gets the units (the number of units is <see cref="Count"/>, 1 when left out).</summary>
    public int? FactoryIndex { get; set; }
}
