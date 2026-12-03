using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// A snapshot borrowed from the ring. While a lease is held the simulation will not overwrite its buffer
/// (if every slot is leased, the simulation skips that tick's snapshot instead). Always dispose it.
/// </summary>
public readonly struct SnapshotLease : IDisposable
{
    readonly SnapshotSlot _slot;

    internal SnapshotLease(SnapshotSlot slot) => _slot = slot;

    public long SequenceNumber => _slot.SequenceNumber;

    public ReadOnlyMemory<byte> Data => _slot.Buffer.AsMemory(0, _slot.LengthInBytes);

    public void Dispose() => _slot.ReleaseLease();
}

public interface ISimulationService
{
    /// <summary>Facts about the world and the snapshot format.</summary>
    SimulationInformation GetInformation();

    /// <summary>
    /// A client is watching. The tick thread runs while at least one subscription is alive and sleeps otherwise.
    /// Dispose the result when the client leaves.
    /// </summary>
    IDisposable Subscribe();

    /// <summary>Completes as soon as a snapshot newer than <paramref name="afterSequenceNumber"/> exists.</summary>
    Task WaitForSnapshotAsync(long afterSequenceNumber, CancellationToken cancellationToken);

    /// <summary>Borrows the newest snapshot, if it is newer than <paramref name="afterSequenceNumber"/>.</summary>
    bool TryAcquireLatestSnapshot(long afterSequenceNumber, out SnapshotLease lease);

    /// <exception cref="ArgumentException">The count is negative or above the maximum unit count.</exception>
    void SetUnitCount(int unitCount);

    void Pause();

    void Resume();

    /// <summary>
    /// Orders units to walk to a point (queued, applied at the start of the next tick). A null list means every unit.
    /// Indices that do not exist when the order is applied are skipped.
    /// </summary>
    /// <exception cref="ArgumentException">The destination is outside the world or an index is negative.</exception>
    void MoveUnits(IReadOnlyList<int>? unitIndices, float destinationX, float destinationY);

    /// <summary>Spawns every unit again with a new seed.</summary>
    void Reset();
}
