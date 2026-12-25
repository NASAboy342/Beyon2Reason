using System.Collections.Concurrent;
using System.Diagnostics;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Owns the evolution world and its tick thread (30 Hz, drift-free, sleeping while nobody watches). Commands are queued and applied at the
/// start of a tick; every tick is encoded into a ring of frame buffers that senders borrow.
/// </summary>
public sealed class EvolutionService : IEvolutionService, IDisposable
{
    public const int TicksPerSecond = 30;
    const int RingSize = 4;
    const int TicksBetweenStatistics = 8;
    static readonly int[] AllowedSpeeds = { 1, 2, 4, 8 };

    readonly EvolutionRules rules;
    readonly object frameRingLock = new();
    readonly SnapshotSlot[] frameRing = new SnapshotSlot[RingSize];
    readonly ConcurrentQueue<Action> pendingCommands = new();
    readonly ManualResetEventSlim wakeSignal = new(false);
    readonly CancellationTokenSource stopSource = new();
    readonly Thread tickThread;
    readonly List<Subscription> subscriptions = new();
    readonly object subscriptionsLock = new();
    readonly ConcurrentQueue<string> errorQueue = new();

    EvolutionWorld world;
    SnapshotSlot? latestSlot;
    long latestSequenceNumber;
    TaskCompletionSource frameSignal = CreateSignal();
    int subscriberCount;
    int currentSeed = 1;
    volatile bool isPaused;
    int ticksPerFrame = 1;
    bool hasUnpublishedChange = true;
    uint lastTickDurationMicroseconds;

    public EvolutionService(IEvolutionRulesService rulesService, int maximumThreads = 0)
    {
        rules = rulesService.Rules;
        world = new EvolutionWorld(rules, currentSeed) { MaximumThreads = maximumThreads };
        for (int slotIndex = 0; slotIndex < RingSize; slotIndex++)
            frameRing[slotIndex] = new SnapshotSlot();

        tickThread = new Thread(RunTickLoop) { IsBackground = true, Name = "beyon2reason-evolution" };
        tickThread.Start();
    }

    public EvolutionInformation GetInformation() => new()
    {
        SnapshotVersion = 1,
        WorldWidth = rules.WorldWidth,
        WorldHeight = rules.WorldHeight,
        TicksPerSecond = TicksPerSecond,
        GridCellSize = EvolutionWorld.GridCellSizeFor(rules),
        HeaderBytes = EvolutionSnapshotLayout.HeaderSizeInBytes,
        DotBytes = EvolutionSnapshotLayout.DotSizeInBytes,
        MaximumEntropySources = rules.MaximumEntropySourceCount,
        MaximumPhotons = rules.MaximumPhotonCount,
        SeedNames = EvolutionSeedGenomes.Names.ToList(),
        DotTypes = Enum.GetValues<EvolutionDotType>().Select(EvolutionWorld.CamelCaseName).ToList(),
        DotRadii = Enum.GetValues<EvolutionDotType>().ToDictionary(EvolutionWorld.CamelCaseName, dotType => rules.For(dotType).Radius),
        AllowedSpeeds = AllowedSpeeds.ToList(),
    };

    // ---------------------------------------------------------------- commands

    public void Pause() => Enqueue(() => isPaused = true);

    public void Resume() => Enqueue(() => isPaused = false);

    public void Reset() => Enqueue(() =>
    {
        currentSeed++;
        world.Reset(currentSeed);
    });

    public void SetSpeed(int requestedTicksPerFrame)
    {
        if (!AllowedSpeeds.Contains(requestedTicksPerFrame))
            throw new ArgumentException($"The speed must be one of: {string.Join(", ", AllowedSpeeds)}.");
        Enqueue(() => ticksPerFrame = requestedTicksPerFrame);
    }

    public void PlaceEntropySource(float positionX, float positionY)
    {
        RequireInsideWorld(positionX, positionY);
        Enqueue(() => world.AddEntropySource(positionX, positionY));
    }

    public void RemoveEntropySource(float positionX, float positionY)
    {
        RequireInsideWorld(positionX, positionY);
        Enqueue(() => world.RemoveEntropySourceNear(positionX, positionY, 25));
    }

    public void SpawnOrganism(string seedName, float positionX, float positionY)
    {
        if (!EvolutionSeedGenomes.Names.Contains(seedName))
            throw new ArgumentException($"Unknown organism '{seedName}'. Choose one of: {string.Join(", ", EvolutionSeedGenomes.Names)}.");
        RequireInsideWorld(positionX, positionY);
        Enqueue(() =>
        {
            if (world.OrganismCount < rules.MaximumOrganismCount && world.DotCount < rules.MaximumDotCount - 20)
                world.SpawnSeedOrganism(seedName, positionX, positionY);
        });
    }

    public void SpawnGenome(EvolutionGenome genome, float positionX, float positionY)
    {
        RequireInsideWorld(positionX, positionY);
        EvolutionGenome copy = genome.Clone();
        Enqueue(() =>
        {
            if (world.OrganismCount < rules.MaximumOrganismCount && world.DotCount < rules.MaximumDotCount - copy.Body.Count)
                world.SpawnOrganism(copy, positionX, positionY, fullyGrown: true, generation: 0, parentId: 0, parentSpeciesId: 0);
        });
    }

    public void Smite(float positionX, float positionY, float radius)
    {
        if (radius < 1 || radius > 150)
            throw new ArgumentException("The radius must be between 1 and 150.");
        RequireInsideWorld(positionX, positionY);
        Enqueue(() => world.Smite(positionX, positionY, radius));
    }

    public void DropFood(float positionX, float positionY, int count)
    {
        if (count < 1 || count > 50)
            throw new ArgumentException("The count must be between 1 and 50.");
        RequireInsideWorld(positionX, positionY);
        Enqueue(() => world.DropFood(positionX, positionY, count));
    }

    public Task<EvolutionOrganismGenome> GetOrganismGenomeAsync(int organismId) => RunOnTickThread(() =>
        world.CopyGenomeOf(organismId) ?? throw new ArgumentException($"There is no living organism #{organismId}."));

    public Task<EvolutionWorldState> CaptureStateAsync() => RunOnTickThread(() => world.ExportState());

    public Task RestoreStateAsync(EvolutionWorldState state) => RunOnTickThread(() =>
    {
        world.RestoreState(state);
        return true;
    });

    /// <summary>Runs something on the tick thread, between two ticks, and hands its result (or its failure) back to the caller.</summary>
    Task<T> RunOnTickThread<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    void RequireInsideWorld(float positionX, float positionY)
    {
        if (!(positionX >= 0 && positionX <= rules.WorldWidth && positionY >= 0 && positionY <= rules.WorldHeight))
            throw new ArgumentException($"The point must be inside the world (0 to {rules.WorldWidth} by 0 to {rules.WorldHeight}).");
    }

    void Enqueue(Action command)
    {
        pendingCommands.Enqueue(command);
        wakeSignal.Set();
    }

    // ---------------------------------------------------------------- frames

    public Task WaitForFrameAsync(long afterSequenceNumber, CancellationToken cancellationToken)
    {
        // Read the signal first and the sequence number second: if a frame is published in between, the signal we hold is completed.
        TaskCompletionSource signal = Volatile.Read(ref frameSignal);
        if (Volatile.Read(ref latestSequenceNumber) > afterSequenceNumber)
            return Task.CompletedTask;
        return signal.Task.WaitAsync(cancellationToken);
    }

    public bool TryAcquireLatestFrame(long afterSequenceNumber, out SnapshotLease lease)
    {
        lock (frameRingLock)
        {
            if (latestSlot is { } slot && slot.SequenceNumber > afterSequenceNumber)
            {
                slot.AddLease();
                lease = new SnapshotLease(slot);
                return true;
            }
        }
        lease = default;
        return false;
    }

    void PublishFrame()
    {
        SnapshotSlot? slotToWrite = null;
        lock (frameRingLock)
        {
            foreach (SnapshotSlot slot in frameRing)
            {
                if (slot != latestSlot && slot.LeaseCount == 0)
                {
                    slotToWrite = slot;
                    break;
                }
            }
        }
        if (slotToWrite is null)
            return; // every buffer is being sent: skip, the next tick publishes a newer frame

        int neededSize = world.FrameSizeInBytes();
        if (slotToWrite.Buffer.Length < neededSize)
            slotToWrite.Buffer = new byte[neededSize + neededSize / 4];
        slotToWrite.LengthInBytes = world.WriteFrame(slotToWrite.Buffer, lastTickDurationMicroseconds, isPaused, (uint)ticksPerFrame, TicksPerSecond);

        TaskCompletionSource completedSignal;
        lock (frameRingLock)
        {
            slotToWrite.SequenceNumber = ++latestSequenceNumber;
            latestSlot = slotToWrite;
            completedSignal = Interlocked.Exchange(ref frameSignal, CreateSignal());
        }
        completedSignal.TrySetResult();
    }

    /// <summary>Tick thread: the statistics for every subscription, and the details of the organism each one inspects.</summary>
    void PublishNotifications()
    {
        string statisticsJson = JsonHelper.Serialize(world.GetStatistics());
        foreach (Subscription subscription in CopyOfSubscriptions())
        {
            subscription.SetStatistics(statisticsJson);
            if (subscription.InspectedOrganismId is int organismId)
                subscription.SetOrganism(JsonHelper.Serialize(world.DescribeOrganism(organismId)));
        }
    }

    Subscription[] CopyOfSubscriptions()
    {
        lock (subscriptionsLock)
            return subscriptions.ToArray();
    }

    // ---------------------------------------------------------------- the tick loop

    void RunTickLoop()
    {
        long tickInterval = Stopwatch.Frequency / TicksPerSecond;
        float secondsPerTick = 1f / TicksPerSecond;
        long nextTickDeadline = Stopwatch.GetTimestamp();

        while (!stopSource.IsCancellationRequested)
        {
            if (Volatile.Read(ref subscriberCount) == 0)
            {
                try
                {
                    wakeSignal.Wait(stopSource.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                wakeSignal.Reset();
                // Commands that arrived while nobody watched still run, then the loop sleeps again.
                RunPendingCommands();
                nextTickDeadline = Stopwatch.GetTimestamp();
                continue;
            }

            long tickStart = Stopwatch.GetTimestamp();
            RunPendingCommands();

            bool worldAdvanced = false;
            if (!isPaused)
            {
                for (int stepIndex = 0; stepIndex < ticksPerFrame; stepIndex++)
                    world.AdvanceOneTick(secondsPerTick);
                worldAdvanced = true;
            }

            // Notifications first: a sender wakes when the frame is published and sends whatever notifications are waiting then.
            // Published the other way round, a paused world's report would sit unsent until the next frame, which never comes.
            if (hasUnpublishedChange || (worldAdvanced && world.TickNumber % TicksBetweenStatistics < ticksPerFrame))
                PublishNotifications();
            if (worldAdvanced || hasUnpublishedChange)
                PublishFrame();
            hasUnpublishedChange = false;

            lastTickDurationMicroseconds = (uint)((Stopwatch.GetTimestamp() - tickStart) * 1_000_000 / Stopwatch.Frequency);

            nextTickDeadline += tickInterval;
            long now = Stopwatch.GetTimestamp();
            if (now > nextTickDeadline + tickInterval)
                nextTickDeadline = now; // more than a tick behind: never try to catch up
            else
                WaitUntilTimestamp(nextTickDeadline);
        }
    }

    void RunPendingCommands()
    {
        while (pendingCommands.TryDequeue(out Action? command))
        {
            try
            {
                command();
            }
            catch (InvalidOperationException exception)
            {
                BroadcastError(exception.Message); // for example: too many entropy sources
            }
            hasUnpublishedChange = true;
        }
    }

    void BroadcastError(string message)
    {
        string errorJson = JsonHelper.Serialize(new { type = "error", message });
        foreach (Subscription subscription in CopyOfSubscriptions())
            subscription.EnqueueError(errorJson);
    }

    static void WaitUntilTimestamp(long deadline)
    {
        long remainingMilliseconds = (deadline - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
        if (remainingMilliseconds > 2)
            Thread.Sleep((int)(remainingMilliseconds - 1));
        var spinWaiter = new SpinWait();
        while (Stopwatch.GetTimestamp() < deadline)
            spinWaiter.SpinOnce(-1);
    }

    static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // ---------------------------------------------------------------- subscriptions

    public IEvolutionSubscription Subscribe()
    {
        var subscription = new Subscription(this);
        lock (subscriptionsLock)
            subscriptions.Add(subscription);
        Interlocked.Increment(ref subscriberCount);
        hasUnpublishedChange = true; // a new viewer gets a frame and statistics at once, even when paused
        wakeSignal.Set();
        return subscription;
    }

    void Unsubscribe(Subscription subscription)
    {
        lock (subscriptionsLock)
            subscriptions.Remove(subscription);
        Interlocked.Decrement(ref subscriberCount);
    }

    public void Dispose()
    {
        stopSource.Cancel();
        wakeSignal.Set();
        tickThread.Join(TimeSpan.FromSeconds(2));
        stopSource.Dispose();
        wakeSignal.Dispose();
    }

    sealed class Subscription : IEvolutionSubscription
    {
        EvolutionService? owner;
        readonly ConcurrentQueue<string> errors = new();
        string? latestStatisticsJson;
        long latestStatisticsNumber;
        long handedOutStatisticsNumber;
        string? latestOrganismJson;
        long latestOrganismNumber;
        long handedOutOrganismNumber;
        int inspectedOrganismId = -1;

        public Subscription(EvolutionService owner) => this.owner = owner;

        public int? InspectedOrganismId => Volatile.Read(ref inspectedOrganismId) is var id and >= 0 ? id : null;

        public void Inspect(int? organismId)
        {
            Volatile.Write(ref inspectedOrganismId, organismId ?? -1);
            if (organismId is not null)
            {
                owner!.hasUnpublishedChange = true; // answer now, not at the next statistics tick
                owner.wakeSignal.Set();
            }
        }

        public void SetStatistics(string json)
        {
            Volatile.Write(ref latestStatisticsJson, json);
            Interlocked.Increment(ref latestStatisticsNumber);
        }

        public void SetOrganism(string json)
        {
            Volatile.Write(ref latestOrganismJson, json);
            Interlocked.Increment(ref latestOrganismNumber);
        }

        public void EnqueueError(string json)
        {
            if (errors.Count < 8)
                errors.Enqueue(json);
        }

        public bool TryDequeueNotification(out string notificationJson)
        {
            if (errors.TryDequeue(out string? errorJson))
            {
                notificationJson = errorJson;
                return true;
            }
            long statisticsNumber = Volatile.Read(ref latestStatisticsNumber);
            if (statisticsNumber != handedOutStatisticsNumber)
            {
                handedOutStatisticsNumber = statisticsNumber;
                notificationJson = Volatile.Read(ref latestStatisticsJson) ?? "";
                return true;
            }
            long organismNumber = Volatile.Read(ref latestOrganismNumber);
            if (organismNumber != handedOutOrganismNumber)
            {
                handedOutOrganismNumber = organismNumber;
                notificationJson = Volatile.Read(ref latestOrganismJson) ?? "";
                return true;
            }
            notificationJson = "";
            return false;
        }

        public void Dispose() => Interlocked.Exchange(ref owner, null)?.Unsubscribe(this);
    }
}
