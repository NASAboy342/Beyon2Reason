namespace Beyon2Reason.Helper;

/// <summary>
/// The effects frame (version 1), a binary WebSocket message sent after the snapshot of the same tick, little-endian:
/// a header of 20 bytes (u32 magic "EFFX", u32 tick, u32 projectile count, u32 event count, u32 beam count) and then
/// projectileCount + eventCount + beamCount records of 20 bytes each (five 32-bit words), in that order.
/// Projectile: f32 x, f32 y, f32 velocityX, f32 velocityY, meta. Event: f32 x, f32 y, f32 a, f32 b, meta.
/// Beam (a builder working on a site): f32 fromX, f32 fromY, f32 toX, f32 toY, meta (of the builder).
/// Meta: bits 0-7 team, bits 8-11 event kind, bit 12 splash (projectile), bits 16-23 unit type index (shooter / victim / builder).
/// Event kinds: 1 muzzle flash (a, b = direction), 2 impact (a = splash radius, b = damage), 3 death (a = radius, b = 1 for a structure).
/// </summary>
public static class EffectsLayout
{
    public const uint Magic = 0x58465845; // the bytes E, X, F, X
    public const int HeaderBytes = 20;
    public const int RecordBytes = 20;

    public const int KindShift = 8;
    public const int UnitTypeShift = 16;
    public const uint SplashFlag = 1u << 12;

    public const uint MuzzleFlash = 1;
    public const uint Impact = 2;
    public const uint Death = 3;

    public const int MaximumProjectilesPerFrame = 4096;
    public const int MaximumEventsPerFrame = 2048;
    public const int MaximumBeamsPerFrame = 1024;
}
