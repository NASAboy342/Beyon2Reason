using System.Runtime.InteropServices;
using Beyon2Reason.Models;

namespace Beyon2Reason.Helper;

/// <summary>
/// Binary snapshot layout shared with the UI (version 1), little-endian. The unit block starts at offset 32,
/// so a browser can view it as Float32Array and Uint32Array without copying.
/// </summary>
public static class SnapshotLayout
{
    public const uint Magic = 0x50414E53; // the bytes S, N, A, P
    public const int Version = 1;
    public const int HeaderBytes = 32;
    public const int UnitBytes = 12;

    /// <summary>
    /// In a unit's third word the team is in bits 0 to 7 and the unit type index (its position in unitDefinitions.json, at most 255) in bits 8 to 15.
    /// </summary>
    public const int UnitTypeShift = 8;

    /// <summary>The unit types are numbered 0 to 255 (bits 8 to 15).</summary>
    public const int MaximumUnitTypeCount = 256;

    /// <summary>Bit 16: an enemy that only radar detects: an anonymous dot (type 0, no health information). Draw a small dot of its team.</summary>
    public const uint RadarDotFlag = 1u << 16;

    /// <summary>Bit 17: an enemy the viewer cannot see at all. Its position is not written. Do not draw it.</summary>
    public const uint HiddenFlag = 1u << 17;

    public static bool IsRadarDot(uint meta) => (meta & RadarDotFlag) != 0;
    public static bool IsHidden(uint meta) => (meta & HiddenFlag) != 0;

    /// <summary>Bits 24 to 29 of a unit's third word: health (finished unit) or build progress (site, bit 30 set) in 63 steps; 0 for a dead slot.</summary>
    public const int FractionShift = 24;

    public const uint FractionSteps = 63;

    /// <summary>0 to 1 becomes 0 to 63, rounded up, so a living unit with a sliver of health still shows at least 1.</summary>
    public static uint EncodeFraction(float fraction) => (uint)MathF.Ceiling(Math.Clamp(fraction, 0f, 1f) * FractionSteps);

    public static uint TeamOf(uint meta) => meta & 0xFF;
    public static uint UnitTypeOf(uint meta) => (meta >> UnitTypeShift) & 0xFF;
    public static uint FractionOf(uint meta) => (meta >> FractionShift) & FractionSteps;

    /// <summary>Bit 31 of a unit's third word: the slot is a dead unit (it will be reused by a later unit). The UI must not draw it.</summary>
    public const uint DeadFlag = 1u << 31;

    /// <summary>Bit 30 of a unit's third word: the unit is a building site that is not finished yet.</summary>
    public const uint UnderConstructionFlag = 1u << 30;

    static SnapshotLayout()
    {
        if (!BitConverter.IsLittleEndian)
            throw new PlatformNotSupportedException("Snapshots are written as raw little-endian structs.");
        if (Marshal.SizeOf<SnapshotHeader>() != HeaderBytes)
            throw new InvalidOperationException("SnapshotHeader must be 32 bytes.");
        if (Marshal.SizeOf<UnitRecord>() != UnitBytes)
            throw new InvalidOperationException("UnitRecord must be 12 bytes.");
    }

    public static int TotalSizeInBytes(int unitCount) => HeaderBytes + unitCount * UnitBytes;
}
