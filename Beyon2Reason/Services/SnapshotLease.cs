namespace Beyon2Reason.Services;

/// <summary>
/// A frame borrowed from the ring. While a lease is held the evolution world will not overwrite its buffer
/// (if every slot is leased, it skips that tick's frame instead). Always dispose it.
/// </summary>
public readonly struct SnapshotLease : IDisposable
{
    readonly SnapshotSlot _slot;

    internal SnapshotLease(SnapshotSlot slot) => _slot = slot;

    public long SequenceNumber => _slot.SequenceNumber;

    public ReadOnlyMemory<byte> Data => _slot.Buffer.AsMemory(0, _slot.LengthInBytes);

    public void Dispose() => _slot.ReleaseLease();
}
