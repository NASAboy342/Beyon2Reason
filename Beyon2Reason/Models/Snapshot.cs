using System.Runtime.InteropServices;

namespace Beyon2Reason.Models;

/// <summary>Header of a binary snapshot on the wire: 32 bytes, little-endian. See Helper/SnapshotLayout.cs.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SnapshotHeader
{
    public uint Magic;
    public uint TickNumber;
    public uint UnitCount;
    public uint LastTickDurationMicroseconds;
    public float WorldWidth;
    public float WorldHeight;
    public uint TicksPerSecond;
    public uint Flags;
}

/// <summary>One unit on the wire: 12 bytes. The team is stored in the lowest 8 bits of <see cref="TeamAndSpareBits"/> and the unit type index in bits 8 to 23.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct UnitRecord
{
    public float PositionX;
    public float PositionY;
    public uint TeamAndSpareBits;
}
