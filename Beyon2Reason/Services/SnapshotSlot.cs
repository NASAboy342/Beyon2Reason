namespace Beyon2Reason.Services;

/// <summary>
/// One buffer of the snapshot ring. Only the simulation thread writes it, and only while nobody holds a lease on it
/// and it is not the latest snapshot.
/// </summary>
public sealed class SnapshotSlot
{
    public byte[] Buffer = Array.Empty<byte>();
    public int LengthInBytes;
    public long SequenceNumber;

    int _leaseCount;

    public int LeaseCount => Volatile.Read(ref _leaseCount);

    internal void AddLease() => Interlocked.Increment(ref _leaseCount);

    internal void ReleaseLease() => Interlocked.Decrement(ref _leaseCount);
}
