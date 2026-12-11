namespace Beyon2Reason.Helper;

/// <summary>
/// The binary frame of the evolution world (little-endian, version 1). Header, then dots, bonds, photons, entropy sources:
/// header 48 bytes (u32 magic "EVOL", u32 tick, u32 dotCount, u32 bondCount, u32 photonCount, u32 sourceCount, u32 lastTickMicros,
/// f32 worldWidth, f32 worldHeight, u32 tickRateHertz, u32 flags (bit 0 paused), u32 speed);
/// a dot is 20 bytes (f32 x, f32 y, f32 angle, u32 meta, u32 organismId or 0xFFFFFFFF for loose food);
/// a bond is 8 bytes (u32 dot index of the child, u32 dot index of the parent); a photon and an entropy source are 8 bytes (f32 x, f32 y).
/// Dot meta: bits 0-4 dot type, bits 5-7 health in 7 steps (rounded up), bit 8 loose food, bits 16-31 kind (species id, low 16 bits).
/// </summary>
public static class EvolutionSnapshotLayout
{
    public const uint Magic = 0x4C4F5645; // "EVOL" read as little-endian bytes
    public const int HeaderSizeInBytes = 48;
    public const int DotSizeInBytes = 20;
    public const int BondSizeInBytes = 8;
    public const int PointSizeInBytes = 8;
    public const uint NoOrganism = 0xFFFFFFFF;
    public const uint PausedFlag = 1;

    public static int TotalSizeInBytes(int dotCount, int bondCount, int photonCount, int sourceCount) =>
        HeaderSizeInBytes + dotCount * DotSizeInBytes + bondCount * BondSizeInBytes + (photonCount + sourceCount) * PointSizeInBytes;

    public static uint BuildMeta(int dotType, int healthSteps, bool isLooseFood, int speciesId) =>
        (uint)(dotType & 31) | (uint)((healthSteps & 7) << 5) | (isLooseFood ? 1u << 8 : 0) | (uint)((speciesId & 0xFFFF) << 16);

    public static int DotTypeOf(uint meta) => (int)(meta & 31);

    public static int HealthStepsOf(uint meta) => (int)((meta >> 5) & 7);

    public static bool IsLooseFood(uint meta) => (meta & (1u << 8)) != 0;

    public static int SpeciesOf(uint meta) => (int)(meta >> 16);
}
