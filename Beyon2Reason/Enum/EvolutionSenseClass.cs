namespace Beyon2Reason.Enums;

/// <summary>What a sensing dot says about a dot it perceives. Own body and kin are told apart from other kinds; food has no owner.</summary>
public enum EvolutionSenseClass
{
    OwnBody = 0,
    Kin = 1,
    OtherKind = 2,
    Food = 3,
}
