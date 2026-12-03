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

    /// <summary>In a unit's third word the team is in bits 0 to 7 and the unit type index (its position in unitDefinitions.json) in bits 8 to 23.</summary>
    public const int UnitTypeShift = 8;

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
