namespace Beyon2Reason.Enums;

/// <summary>The kinds of dot an organism is made of. The numbers go on the wire (meta bits 0-4), so new types are only appended.</summary>
public enum EvolutionDotType
{
    Core = 0,
    Mouth = 1,
    EnergyStorage = 2,
    Brain = 3,
    Motor = 4,
    Radar = 5,
    TouchSensor = 6,
    Armor = 7,
    Motion = 8,
    Leaf = 9,
    Wood = 10,
    Fat = 11,
}
