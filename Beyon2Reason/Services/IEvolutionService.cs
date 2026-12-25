using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>One client of the evolution stream. It receives text notifications (statistics, the inspected organism) next to the binary frames.</summary>
public interface IEvolutionSubscription : IDisposable
{
    /// <summary>The next notification as JSON text, or false when there is nothing new. Only the newest of each kind is kept.</summary>
    bool TryDequeueNotification(out string notificationJson);

    /// <summary>Which organism this client wants details of (null to stop). The detail frame follows within a quarter of a second.</summary>
    void Inspect(int? organismId);
}

public interface IEvolutionService
{
    EvolutionInformation GetInformation();

    /// <summary>A client is watching. The tick thread runs while at least one subscription is alive and sleeps otherwise.</summary>
    IEvolutionSubscription Subscribe();

    Task WaitForFrameAsync(long afterSequenceNumber, CancellationToken cancellationToken);

    bool TryAcquireLatestFrame(long afterSequenceNumber, out SnapshotLease lease);

    void Pause();

    void Resume();

    /// <summary>A new world with new random organisms.</summary>
    void Reset();

    /// <exception cref="ArgumentException">The speed is not one of the allowed speeds.</exception>
    void SetSpeed(int ticksPerFrame);

    /// <exception cref="ArgumentException">The point is outside the world.</exception>
    /// <exception cref="InvalidOperationException">There are already as many sources as allowed (checked when the command runs, reported as an error frame).</exception>
    void PlaceEntropySource(float positionX, float positionY);

    void RemoveEntropySource(float positionX, float positionY);

    /// <exception cref="ArgumentException">The kind is not one of the seed organisms, or the point is outside the world.</exception>
    void SpawnOrganism(string seedName, float positionX, float positionY);

    /// <summary>Drops a fully grown organism built from the given genome (copied; the caller's genome is never shared with the world).</summary>
    /// <exception cref="ArgumentException">The point is outside the world.</exception>
    void SpawnGenome(EvolutionGenome genome, float positionX, float positionY);

    /// <exception cref="ArgumentException">The radius is not between 1 and 150, or the point is outside the world.</exception>
    void Smite(float positionX, float positionY, float radius);

    /// <exception cref="ArgumentException">The count is not between 1 and 50, or the point is outside the world.</exception>
    void DropFood(float positionX, float positionY, int count);

    /// <summary>A copy of a living organism's genome (taken on the tick thread).</summary>
    /// <exception cref="ArgumentException">There is no living organism with that id.</exception>
    Task<EvolutionOrganismGenome> GetOrganismGenomeAsync(int organismId);

    /// <summary>Copies the whole world (taken on the tick thread, between two ticks) so it can be saved.</summary>
    Task<EvolutionWorldState> CaptureStateAsync();

    /// <summary>
    /// Replaces the running world by a saved one (applied between two ticks). Completes with <see cref="InvalidOperationException"/>
    /// when the state does not fit; the running world is then untouched.
    /// </summary>
    Task RestoreStateAsync(EvolutionWorldState state);
}
