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

/// <summary>
/// One connected client. Besides the snapshots (which come from the service) it receives text notifications: the latest economy
/// report and the rejections of its orders. Dispose it when the client leaves.
/// </summary>
public interface ISimulationSubscription : IDisposable
{
    /// <summary>
    /// The next notification as JSON text: a queued "orderRejected" first, then the latest "economy" report if there is a newer one
    /// than the one already handed out. Returns false when there is nothing to send.
    /// </summary>
    bool TryDequeueNotification(out string notificationJson);

    /// <summary>
    /// The newest effects frame (see EffectsLayout) if there is one that was not handed out yet. Only the newest is kept: a slow client
    /// misses some, which only costs a few sparks.
    /// </summary>
    bool TryDequeueEffectsFrame(out byte[] effectsFrame);
}

public interface ISimulationService
{
    /// <summary>Facts about the world and the snapshot format.</summary>
    SimulationInformation GetInformation();

    /// <summary>
    /// A client is watching. The tick thread runs while at least one subscription is alive and sleeps otherwise.
    /// Dispose the result when the client leaves.
    /// </summary>
    ISimulationSubscription Subscribe();

    /// <summary>Completes as soon as a snapshot newer than <paramref name="afterSequenceNumber"/> exists.</summary>
    Task WaitForSnapshotAsync(long afterSequenceNumber, CancellationToken cancellationToken);

    /// <summary>Borrows the newest snapshot, if it is newer than <paramref name="afterSequenceNumber"/>.</summary>
    bool TryAcquireLatestSnapshot(long afterSequenceNumber, out SnapshotLease lease);

    /// <exception cref="ArgumentException">The count is negative or above the maximum unit count.</exception>
    /// <exception cref="InvalidOperationException">A game is running (stop it first).</exception>
    void SetUnitCount(int unitCount);

    void Pause();

    void Resume();

    /// <summary>
    /// Orders units to walk to a point (queued, applied at the start of the next tick). A null list means every unit.
    /// Indices that do not exist when the order is applied are skipped.
    /// </summary>
    /// <exception cref="ArgumentException">The destination is outside the world or an index is negative.</exception>
    void MoveUnits(IReadOnlyList<int>? unitIndices, float destinationX, float destinationY);

    /// <summary>
    /// Replaces the world by a game world (units stand still, combat is on) with every team's Commander at its start position and the
    /// starting resources. The same call restarts a running game.
    /// </summary>
    /// <exception cref="InvalidOperationException">The unit definitions or the game rules are not available.</exception>
    /// <param name="opponentAi">An AI plays every team except team 0 (only team 1 today). False leaves it idle.</param>
    /// <param name="fogOfWar">The snapshot shows the world the way team 0 sees it (enemies out of sight and radar are left out). False shows everything.</param>
    void StartGame(bool opponentAi = true, bool fogOfWar = true);

    /// <summary>
    /// Stress test: gives every team <paramref name="unitsPerTeam"/> units (a block on its own side) and sends the armies at each other.
    /// Only while a game runs.
    /// </summary>
    /// <exception cref="ArgumentException">The count is below 1 or would take the world above the maximum unit count.</exception>
    /// <exception cref="InvalidOperationException">No game is running.</exception>
    void SpawnArmies(int unitsPerTeam);

    /// <summary>Goes back to the wandering demo world. Does nothing when no game is running.</summary>
    void StopGame();

    /// <summary>
    /// Places a structure and sends the builders to it (a null list means every unit that can build it). Applied at the start of the next
    /// tick; if the world cannot accept the order (no builder can build it, an extractor is not on a free metal spot) it is dropped.
    /// </summary>
    /// <exception cref="ArgumentException">The identifier is unknown, the position is outside the world or an index is negative.</exception>
    /// <exception cref="InvalidOperationException">The unit definitions are not available.</exception>
    /// <summary>
    /// Orders units to walk into a drawn formation (queued). <paramref name="slotPositions"/> is a flat list x0, y0, x1, y1, ...: the places of
    /// the formation; the world pairs units and places so that they do not cross, and each unit stops at its own place.
    /// </summary>
    /// <exception cref="ArgumentException">No places, an odd number of values, a place outside the world, or a negative index.</exception>
    void MoveUnitsInFormation(IReadOnlyList<int> unitIndices, IReadOnlyList<float> slotPositions);

    void BuildStructure(IReadOnlyList<int>? builderIndices, string unitTypeIdentifier, float positionX, float positionY);

    /// <summary>Sends builders to help with a structure under construction.</summary>
    /// <exception cref="ArgumentException">An index is negative.</exception>
    void AssistConstruction(IReadOnlyList<int>? builderIndices, int targetUnitIndex);

    /// <summary>Adds <paramref name="count"/> units to the end of a factory's production queue.</summary>
    /// <exception cref="ArgumentException">The identifier is unknown, the factory index is negative or the count is below 1.</exception>
    /// <exception cref="InvalidOperationException">The unit definitions are not available.</exception>
    void QueueProduction(int factoryIndex, string unitTypeIdentifier, int count);

    /// <summary>Spawns every unit again with a new seed.</summary>
    void Reset();
}
