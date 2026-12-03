using System.Collections.Concurrent;
using System.Diagnostics;
using Beyon2Reason.Enums;
using Beyon2Reason.Helper;
using Beyon2Reason.Models;

namespace Beyon2Reason.Services;

/// <summary>
/// Owns the tick thread. It runs at a fixed rate without drifting (every deadline is "start + k × interval", never "now + interval")
/// and sleeps when nobody watches. Commands from client threads are queued and applied at the start of a tick,
/// so the world is only ever touched by the tick thread. After each tick the world is written into a ring of snapshot buffers;
/// senders borrow the newest one (see <see cref="SnapshotLease"/>), so a slow client costs the simulation nothing.
/// </summary>
public sealed class SimulationService : ISimulationService, IDisposable
{
    const int SnapshotRingSize = 4;

    readonly SimulationOptions _options;
    readonly IUnitDefinitionCatalog? _unitDefinitionCatalog;
    readonly bool _hasGameRules;
    readonly SimulationWorld _world;
    readonly Thread _tickThread;
    readonly ConcurrentQueue<Action> _pendingCommands = new();
    readonly ManualResetEventSlim _wakeSignal = new(false);
    readonly SnapshotSlot[] _snapshotRing = new SnapshotSlot[SnapshotRingSize];
    readonly object _snapshotRingLock = new();
    readonly CancellationTokenSource _stopSource = new();

    SnapshotSlot? _latestSlot;
    long _latestSequenceNumber;
    TaskCompletionSource _snapshotPublishedSignal = CreateSignal();
    int _subscriberCount;
    bool _isPaused;
    bool _hasUnpublishedChange = true;
    uint _lastTickDurationMicroseconds;
    uint _currentSeed;

    public SimulationService(
        SimulationOptions options,
        IUnitDefinitionCatalog? unitDefinitionCatalog = null,
        IGameRulesService? gameRulesService = null)
    {
        _options = options;
        _unitDefinitionCatalog = unitDefinitionCatalog;
        _hasGameRules = gameRulesService is not null;
        _currentSeed = options.Seed;
        _world = new SimulationWorld(
            _currentSeed,
            Math.Clamp(options.InitialUnitCount, 0, options.MaximumUnitCount),
            options.WorldSize,
            options.WorldSize,
            options.MaximumDegreeOfParallelism,
            unitDefinitionCatalog,
            options.IdleBehavior,
            gameRulesService?.Rules,
            options.CombatEnabled);

        for (int slotIndex = 0; slotIndex < SnapshotRingSize; slotIndex++)
            _snapshotRing[slotIndex] = new SnapshotSlot();

        _tickThread = new Thread(RunTickLoop) { IsBackground = true, Name = "beyon2reason-simulation" };
        _tickThread.Start();
    }

    public SimulationInformation GetInformation() => new(
        _options.WorldSize,
        _options.WorldSize,
        _options.TicksPerSecond,
        _options.MaximumUnitCount,
        SnapshotLayout.Version,
        SnapshotLayout.HeaderBytes,
        SnapshotLayout.UnitBytes);

    public IDisposable Subscribe()
    {
        bool isFirstSubscriber = Interlocked.Increment(ref _subscriberCount) == 1;
        if (isFirstSubscriber)
            _wakeSignal.Set();
        return new Subscription(this);
    }

    void Unsubscribe()
    {
        bool wasLastSubscriber = Interlocked.Decrement(ref _subscriberCount) == 0;
        if (wasLastSubscriber)
            _wakeSignal.Reset();
    }

    public void SetUnitCount(int unitCount)
    {
        if (unitCount < 0 || unitCount > _options.MaximumUnitCount)
            throw new ArgumentException($"count must be between 0 and {_options.MaximumUnitCount}.");

        _pendingCommands.Enqueue(() => _world.SetUnitCount(unitCount));
    }

    public void MoveUnits(IReadOnlyList<int>? unitIndices, float destinationX, float destinationY)
    {
        if (!(destinationX >= 0 && destinationX < _options.WorldSize && destinationY >= 0 && destinationY < _options.WorldSize))
            throw new ArgumentException($"The destination must be inside the world (0 to {_options.WorldSize}).");
        if (unitIndices is not null && unitIndices.Any(unitIndex => unitIndex < 0))
            throw new ArgumentException("A unit index cannot be negative.");

        int[]? copiedUnitIndices = unitIndices?.ToArray(); // the caller may reuse its list before the tick thread gets to it
        _pendingCommands.Enqueue(() => _world.IssueMoveOrder(copiedUnitIndices, destinationX, destinationY));
    }

    public void StartGame()
    {
        if (_unitDefinitionCatalog is null || !_hasGameRules)
            throw new InvalidOperationException("Starting a game needs the unit definitions and the game rules.");

        _pendingCommands.Enqueue(() => _world.StartGame());
    }

    public void BuildStructure(IReadOnlyList<int>? builderIndices, string unitTypeIdentifier, float positionX, float positionY)
    {
        int unitTypeIndex = ResolveUnitTypeIndex(unitTypeIdentifier);
        if (!(positionX >= 0 && positionX < _options.WorldSize && positionY >= 0 && positionY < _options.WorldSize))
            throw new ArgumentException($"The position must be inside the world (0 to {_options.WorldSize}).");
        int[]? copiedBuilderIndices = CopyIndices(builderIndices);

        _pendingCommands.Enqueue(() => _world.TryIssueBuildOrder(copiedBuilderIndices, unitTypeIndex, positionX, positionY, out _));
    }

    public void AssistConstruction(IReadOnlyList<int>? builderIndices, int targetUnitIndex)
    {
        if (targetUnitIndex < 0)
            throw new ArgumentException("The target unit index cannot be negative.");
        int[]? copiedBuilderIndices = CopyIndices(builderIndices);

        _pendingCommands.Enqueue(() => _world.TryIssueAssistOrder(copiedBuilderIndices, targetUnitIndex));
    }

    public void QueueProduction(int factoryIndex, string unitTypeIdentifier, int count)
    {
        int unitTypeIndex = ResolveUnitTypeIndex(unitTypeIdentifier);
        if (factoryIndex < 0)
            throw new ArgumentException("The factory index cannot be negative.");
        if (count < 1)
            throw new ArgumentException("The count must be at least 1.");

        _pendingCommands.Enqueue(() => _world.TryEnqueueProduction(factoryIndex, unitTypeIndex, count));
    }

    int ResolveUnitTypeIndex(string unitTypeIdentifier)
    {
        if (_unitDefinitionCatalog is null)
            throw new InvalidOperationException("The unit definitions are not available.");
        return _unitDefinitionCatalog.GetIndexOfIdentifier(unitTypeIdentifier); // ArgumentException when unknown
    }

    /// <summary>A copy, because the caller may reuse its list before the tick thread gets to the command.</summary>
    static int[]? CopyIndices(IReadOnlyList<int>? unitIndices)
    {
        if (unitIndices is not null && unitIndices.Any(unitIndex => unitIndex < 0))
            throw new ArgumentException("A unit index cannot be negative.");
        return unitIndices?.ToArray();
    }

    public void Pause() => _pendingCommands.Enqueue(() => _isPaused = true);

    public void Resume() => _pendingCommands.Enqueue(() => _isPaused = false);

    public void Reset() => _pendingCommands.Enqueue(() =>
    {
        _currentSeed++;
        _world.Reset(_currentSeed);
    });

    public Task WaitForSnapshotAsync(long afterSequenceNumber, CancellationToken cancellationToken)
    {
        // Read the signal first and the sequence number second: if a snapshot is published in between, the signal we hold is completed.
        var signal = Volatile.Read(ref _snapshotPublishedSignal);
        if (Volatile.Read(ref _latestSequenceNumber) > afterSequenceNumber)
            return Task.CompletedTask;

        return signal.Task.WaitAsync(cancellationToken);
    }

    public bool TryAcquireLatestSnapshot(long afterSequenceNumber, out SnapshotLease lease)
    {
        lock (_snapshotRingLock)
        {
            if (_latestSlot is { } latestSlot && latestSlot.SequenceNumber > afterSequenceNumber)
            {
                latestSlot.AddLease();
                lease = new SnapshotLease(latestSlot);
                return true;
            }
        }

        lease = default;
        return false;
    }

    void RunTickLoop()
    {
        long tickIntervalInStopwatchTicks = Stopwatch.Frequency / _options.TicksPerSecond;
        float secondsPerTick = 1f / _options.TicksPerSecond;
        long nextTickDeadline = Stopwatch.GetTimestamp();

        while (!_stopSource.IsCancellationRequested)
        {
            if (Volatile.Read(ref _subscriberCount) == 0)
            {
                try
                {
                    _wakeSignal.Wait(_stopSource.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                nextTickDeadline = Stopwatch.GetTimestamp();
                continue;
            }

            long tickStartTimestamp = Stopwatch.GetTimestamp();

            while (_pendingCommands.TryDequeue(out var command))
            {
                command();
                _hasUnpublishedChange = true;
            }

            bool worldAdvanced = false;
            if (!_isPaused)
            {
                _world.AdvanceOneTick(secondsPerTick);
                worldAdvanced = true;
            }

            if (worldAdvanced || _hasUnpublishedChange)
                PublishSnapshot();
            _hasUnpublishedChange = false;

            long tickDurationInStopwatchTicks = Stopwatch.GetTimestamp() - tickStartTimestamp;
            _lastTickDurationMicroseconds = (uint)(tickDurationInStopwatchTicks * 1_000_000 / Stopwatch.Frequency);

            nextTickDeadline += tickIntervalInStopwatchTicks;
            long currentTimestamp = Stopwatch.GetTimestamp();
            if (currentTimestamp > nextTickDeadline + tickIntervalInStopwatchTicks)
            {
                // More than one tick behind: do not try to catch up, that would only make it worse.
                nextTickDeadline = currentTimestamp;
            }
            else
            {
                WaitUntilTimestamp(nextTickDeadline);
            }
        }
    }

    /// <summary>Sleeps for most of the wait and spins for the last millisecond: Thread.Sleep alone is too coarse for a 33 ms rhythm.</summary>
    static void WaitUntilTimestamp(long deadlineTimestamp)
    {
        long remainingMilliseconds = (deadlineTimestamp - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency;
        if (remainingMilliseconds > 2)
            Thread.Sleep((int)(remainingMilliseconds - 1));

        var spinWaiter = new SpinWait();
        while (Stopwatch.GetTimestamp() < deadlineTimestamp)
            spinWaiter.SpinOnce(-1);
    }

    void PublishSnapshot()
    {
        SnapshotSlot? slotToWrite = null;
        lock (_snapshotRingLock)
        {
            foreach (var slot in _snapshotRing)
            {
                if (slot != _latestSlot && slot.LeaseCount == 0)
                {
                    slotToWrite = slot;
                    break;
                }
            }
        }

        // Every slot is being sent to a client: skip this snapshot, the next tick will publish a newer one anyway.
        if (slotToWrite is null)
            return;

        int neededSizeInBytes = SnapshotLayout.TotalSizeInBytes(_world.UnitCount);
        if (slotToWrite.Buffer.Length < neededSizeInBytes)
            slotToWrite.Buffer = new byte[neededSizeInBytes]; // happens only when the unit count grows

        var flags = _isPaused ? SimulationFlags.Paused : SimulationFlags.None;
        slotToWrite.LengthInBytes = _world.WriteSnapshot(slotToWrite.Buffer, _lastTickDurationMicroseconds, flags, _options.TicksPerSecond);

        TaskCompletionSource completedSignal;
        lock (_snapshotRingLock)
        {
            slotToWrite.SequenceNumber = ++_latestSequenceNumber;
            _latestSlot = slotToWrite;
            completedSignal = Interlocked.Exchange(ref _snapshotPublishedSignal, CreateSignal());
        }
        completedSignal.TrySetResult();
    }

    static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Dispose()
    {
        _stopSource.Cancel();
        _wakeSignal.Set();
        _tickThread.Join(TimeSpan.FromSeconds(2));
        _stopSource.Dispose();
        _wakeSignal.Dispose();
    }

    sealed class Subscription : IDisposable
    {
        SimulationService? _owner;

        public Subscription(SimulationService owner) => _owner = owner;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Unsubscribe();
    }
}
