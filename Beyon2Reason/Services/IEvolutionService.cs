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

    /// <exception cref="ArgumentException">The radius is not between 1 and 150, or the point is outside the world.</exception>
    void Smite(float positionX, float positionY, float radius);

    /// <exception cref="ArgumentException">The count is not between 1 and 50, or the point is outside the world.</exception>
    void DropFood(float positionX, float positionY, int count);
}
