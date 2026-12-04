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
    const int TicksBetweenEconomyReports = 8;
    const int TicksBetweenFogFrames = 30;
    const int TicksBetweenProductionReports = 8;
    const int MaximumQueuedRejectionsPerSubscription = 50;

    readonly SimulationOptions _options;
    readonly IUnitDefinitionCatalog? _unitDefinitionCatalog;
    readonly GameRules? _gameRules;
    SimulationWorld _world;
    readonly List<Subscription> _subscriptions = new();
    readonly object _subscriptionsLock = new();
    volatile bool _isGameMode;
    bool _opponentAi = true;
    bool _fogOfWar = true;
    bool _fogFrameIsDue; // tick thread only: publish the fog right after a game starts
    AiPlayer[] _aiPlayers = Array.Empty<AiPlayer>(); // only the tick thread touches this
    bool _worldIsAGame; // tick thread only: the world is really the game world (_isGameMode is set earlier, by the calling thread)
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
        _gameRules = gameRulesService?.Rules;
        _currentSeed = options.Seed;
        _world = CreateDemoWorld();

        for (int slotIndex = 0; slotIndex < SnapshotRingSize; slotIndex++)
            _snapshotRing[slotIndex] = new SnapshotSlot();

        _tickThread = new Thread(RunTickLoop) { IsBackground = true, Name = "beyon2reason-simulation" };
        _tickThread.Start();
    }

    /// <summary>The wandering stress-test world the UI demo uses.</summary>
    SimulationWorld CreateDemoWorld() => new(
        _currentSeed,
        Math.Clamp(_options.InitialUnitCount, 0, _options.MaximumUnitCount),
        _options.WorldSize,
        _options.WorldSize,
        _options.MaximumDegreeOfParallelism,
        _unitDefinitionCatalog,
        _options.IdleBehavior,
        _gameRules,
        _options.CombatEnabled);

    /// <summary>Replaces the world by a new game and sets up the AI players of the other teams (none when the opponent is switched off).</summary>
    void StartNewGame()
    {
        _world = CreateGameWorld();
        _worldIsAGame = true;
        _world.RecordEffects = true; // a game shows its shots, impacts and build beams
        if (_fogOfWar)
            _world.EnableFogOfWar(0); // the person at the keyboard is team 0
        _fogFrameIsDue = true; // with fog the map, without fog a "fog is off" frame, so a client clears the old fog
        _aiPlayers = _opponentAi && _unitDefinitionCatalog is not null && _gameRules is not null
            ? _gameRules.TeamStarts
                .Where(teamStart => teamStart.TeamIndex != 0)
                .Select(teamStart => new AiPlayer(teamStart.TeamIndex, _gameRules, _unitDefinitionCatalog, _options.TicksPerSecond))
                .ToArray()
            : Array.Empty<AiPlayer>();
    }

    /// <summary>An empty world in game mode: units stand still, armed units shoot, and the economy runs.</summary>
    SimulationWorld CreateGameWorld()
    {
        var gameWorld = new SimulationWorld(
            _currentSeed,
            0,
            _options.WorldSize,
            _options.WorldSize,
            _options.MaximumDegreeOfParallelism,
            _unitDefinitionCatalog,
            IdleBehavior.Stand,
            _gameRules,
            combatEnabled: true);
        gameWorld.StartGame();
        return gameWorld;
    }

    public SimulationInformation GetInformation() => new(
        _options.WorldSize,
        _options.WorldSize,
        _options.TicksPerSecond,
        _options.MaximumUnitCount,
        SnapshotLayout.Version,
        SnapshotLayout.HeaderBytes,
        SnapshotLayout.UnitBytes);

    public ISimulationSubscription Subscribe()
    {
        var subscription = new Subscription(this);
        lock (_subscriptionsLock)
            _subscriptions.Add(subscription);

        bool isFirstSubscriber = Interlocked.Increment(ref _subscriberCount) == 1;
        if (isFirstSubscriber)
            _wakeSignal.Set();
        return subscription;
    }

    void Unsubscribe(Subscription subscription)
    {
        lock (_subscriptionsLock)
            _subscriptions.Remove(subscription);

        bool wasLastSubscriber = Interlocked.Decrement(ref _subscriberCount) == 0;
        if (wasLastSubscriber)
            _wakeSignal.Reset();
    }

    Subscription[] CopyOfSubscriptions()
    {
        lock (_subscriptionsLock)
            return _subscriptions.ToArray();
    }

    public void SetUnitCount(int unitCount)
    {
        if (_isGameMode)
            throw new InvalidOperationException("A game is running. Stop the game first.");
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
        _pendingCommands.Enqueue(() =>
        {
            int unitsOrdered = _world.IssueMoveOrder(copiedUnitIndices, destinationX, destinationY);
            if (unitsOrdered == 0)
                PublishRejection("move", OrderRejection.NoUnitCanMove);
        });
    }

    public void MoveUnitsInFormation(IReadOnlyList<int> unitIndices, IReadOnlyList<float> slotPositions)
    {
        if (slotPositions.Count == 0 || slotPositions.Count % 2 != 0)
            throw new ArgumentException("The formation needs its places as x, y pairs (at least one).");
        if (unitIndices.Count == 0)
            throw new ArgumentException("The formation needs at least one unit.");
        if (unitIndices.Any(unitIndex => unitIndex < 0))
            throw new ArgumentException("A unit index cannot be negative.");
        for (int position = 0; position < slotPositions.Count; position++)
        {
            if (!(slotPositions[position] >= 0 && slotPositions[position] < _options.WorldSize))
                throw new ArgumentException($"Every place of the formation must be inside the world (0 to {_options.WorldSize}).");
        }

        int[] copiedUnitIndices = unitIndices.ToArray();
        float[] slotPositionsX = Enumerable.Range(0, slotPositions.Count / 2).Select(slotIndex => slotPositions[slotIndex * 2]).ToArray();
        float[] slotPositionsY = Enumerable.Range(0, slotPositions.Count / 2).Select(slotIndex => slotPositions[slotIndex * 2 + 1]).ToArray();
        _pendingCommands.Enqueue(() =>
        {
            if (_world.IssueFormationOrder(copiedUnitIndices, slotPositionsX, slotPositionsY) == 0)
                PublishRejection("move", OrderRejection.NoUnitCanMove);
        });
    }

    public void StartGame(bool opponentAi = true, bool fogOfWar = true)
    {
        if (_unitDefinitionCatalog is null || _gameRules is null)
            throw new InvalidOperationException("Starting a game needs the unit definitions and the game rules.");

        _isGameMode = true; // at once, so a setCount that follows is already refused
        _pendingCommands.Enqueue(() =>
        {
            _opponentAi = opponentAi;
            _fogOfWar = fogOfWar;
            StartNewGame();
        });
    }

    public void SpawnArmies(int unitsPerTeam)
    {
        if (!_isGameMode)
            throw new InvalidOperationException("Start a game first.");
        int teamCount = _gameRules?.TeamStarts.Count ?? 0;
        if (unitsPerTeam < 1 || (long)unitsPerTeam * teamCount > _options.MaximumUnitCount)
            throw new ArgumentException($"Units per team must be between 1 and {(teamCount == 0 ? 0 : _options.MaximumUnitCount / teamCount)}.");

        uint seed = _currentSeed;
        _pendingCommands.Enqueue(() =>
        {
            if (_worldIsAGame)
                _world.SpawnArmies(unitsPerTeam, seed);
        });
    }

    public void StopGame()
    {
        if (!_isGameMode)
            return; // nothing to stop: the demo world keeps its units (a view may send this safely every time it opens)

        _isGameMode = false;
        _pendingCommands.Enqueue(() =>
        {
            _aiPlayers = Array.Empty<AiPlayer>();
            _world = CreateDemoWorld();
            _worldIsAGame = false;
        });
    }

    public void BuildStructure(IReadOnlyList<int>? builderIndices, string unitTypeIdentifier, float positionX, float positionY)
    {
        int unitTypeIndex = ResolveUnitTypeIndex(unitTypeIdentifier);
        if (!(positionX >= 0 && positionX < _options.WorldSize && positionY >= 0 && positionY < _options.WorldSize))
            throw new ArgumentException($"The position must be inside the world (0 to {_options.WorldSize}).");
        int[]? copiedBuilderIndices = CopyIndices(builderIndices);

        _pendingCommands.Enqueue(() => PublishRejection("build", _world.TryIssueBuildOrder(copiedBuilderIndices, unitTypeIndex, positionX, positionY, out _)));
    }

    public void AssistConstruction(IReadOnlyList<int>? builderIndices, int targetUnitIndex)
    {
        if (targetUnitIndex < 0)
            throw new ArgumentException("The target unit index cannot be negative.");
        int[]? copiedBuilderIndices = CopyIndices(builderIndices);

        _pendingCommands.Enqueue(() => PublishRejection("assist", _world.TryIssueAssistOrder(copiedBuilderIndices, targetUnitIndex)));
    }

    public void QueueProduction(int factoryIndex, string unitTypeIdentifier, int count)
    {
        int unitTypeIndex = ResolveUnitTypeIndex(unitTypeIdentifier);
        if (factoryIndex < 0)
            throw new ArgumentException("The factory index cannot be negative.");
        if (count < 1)
            throw new ArgumentException("The count must be at least 1.");

        _pendingCommands.Enqueue(() => PublishRejection("produce", _world.TryEnqueueProduction(factoryIndex, unitTypeIndex, count)));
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
        if (_isGameMode)
            StartNewGame(); // a new game, with the same opponent setting
        else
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
                foreach (var aiPlayer in _aiPlayers)
                    aiPlayer.Think(_world);
                worldAdvanced = true;
            }

            if (worldAdvanced || _hasUnpublishedChange)
                PublishSnapshot();
            bool fogFrameIsDue = _fogFrameIsDue || (_world.FogViewerTeam is not null && worldAdvanced && _world.TickNumber % TicksBetweenFogFrames == 0);
            if (_worldIsAGame && fogFrameIsDue)
                PublishFogFrame();
            if (_worldIsAGame && worldAdvanced)
                PublishEffectsFrame();
            if (_worldIsAGame && (_hasUnpublishedChange || (worldAdvanced && _world.TickNumber % TicksBetweenProductionReports == 0)))
                PublishProductionReport();
            if (_worldIsAGame && (_hasUnpublishedChange || (worldAdvanced && _world.TickNumber % TicksBetweenEconomyReports == 0)))
                PublishEconomyReport();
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

    /// <summary>Tick thread: the economy of every team, as the latest report of every subscription (a newer one replaces an unread one).</summary>
    void PublishEconomyReport()
    {
        var reports = _world.GetTeamEconomyReports(_gameRules?.TeamStarts.Count ?? 0);
        string reportJson = JsonHelper.Serialize(new { type = "economy", tick = _world.TickNumber, teams = reports });
        foreach (var subscription in CopyOfSubscriptions())
            subscription.SetLatestEconomyReport(reportJson);
    }

    /// <summary>Tick thread: what the factories of the viewer's team are making, as the latest production report of every subscription.</summary>
    void PublishProductionReport()
    {
        int viewerTeam = _world.FogViewerTeam ?? 0;
        string reportJson = JsonHelper.Serialize(new { type = "production", tick = _world.TickNumber, factories = _world.GetFactoryProductionReports(viewerTeam) });
        foreach (var subscription in CopyOfSubscriptions())
            subscription.SetLatestProductionReport(reportJson);
    }

    /// <summary>Tick thread: the projectiles, events and build beams of this tick, as the newest effects frame of every subscription.</summary>
    void PublishEffectsFrame()
    {
        byte[] effectsFrame = _world.WriteEffectsFrame();
        foreach (var subscription in CopyOfSubscriptions())
            subscription.SetLatestEffectsFrame(effectsFrame);
    }

    /// <summary>Tick thread: what the viewer's team knows of the map, as the latest fog frame of every subscription.</summary>
    void PublishFogFrame()
    {
        _fogFrameIsDue = false;
        if (_world.FogViewerTeam is not { } viewerTeam)
        {
            string fogIsOffJson = JsonHelper.Serialize(new { type = "fog", enabled = false });
            foreach (var subscription in CopyOfSubscriptions())
                subscription.SetLatestFogFrame(fogIsOffJson);
            return;
        }

        string frameJson = JsonHelper.Serialize(new
        {
            type = "fog",
            viewerTeam,
            columns = _world.FogColumnCount,
            rows = _world.FogRowCount,
            cells = _world.EncodeFogOfWar(viewerTeam),
        });
        foreach (var subscription in CopyOfSubscriptions())
            subscription.SetLatestFogFrame(frameJson);
    }

    /// <summary>
    /// Tick thread: tells the clients why an order was dropped. Every subscriber gets it (there is one player; whose order it was is not tracked yet).
    /// </summary>
    void PublishRejection(string commandName, OrderRejection rejection)
    {
        if (rejection == OrderRejection.None)
            return;

        string reason = char.ToLowerInvariant(rejection.ToString()[0]) + rejection.ToString()[1..];
        string rejectionJson = JsonHelper.Serialize(new { type = "orderRejected", command = commandName, reason });
        foreach (var subscription in CopyOfSubscriptions())
            subscription.EnqueueRejection(rejectionJson, MaximumQueuedRejectionsPerSubscription);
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

    sealed class Subscription : ISimulationSubscription
    {
        SimulationService? _owner;
        readonly ConcurrentQueue<string> _rejections = new();
        string? _latestEconomyReportJson;
        long _latestEconomyReportNumber;
        long _handedOutEconomyReportNumber; // only the one reading thread touches this
        string? _latestFogFrameJson;
        long _latestFogFrameNumber;
        long _handedOutFogFrameNumber;
        string? _latestProductionReportJson;
        long _latestProductionReportNumber;
        long _handedOutProductionReportNumber;
        byte[]? _latestEffectsFrame;
        long _latestEffectsFrameNumber;
        long _handedOutEffectsFrameNumber;

        public Subscription(SimulationService owner) => _owner = owner;

        public void EnqueueRejection(string rejectionJson, int maximumQueued)
        {
            while (_rejections.Count >= maximumQueued)
                _rejections.TryDequeue(out _); // the oldest one is the least interesting
            _rejections.Enqueue(rejectionJson);
        }

        public void SetLatestEconomyReport(string reportJson)
        {
            Volatile.Write(ref _latestEconomyReportJson, reportJson);
            Interlocked.Increment(ref _latestEconomyReportNumber);
        }

        public void SetLatestFogFrame(string frameJson)
        {
            Volatile.Write(ref _latestFogFrameJson, frameJson);
            Interlocked.Increment(ref _latestFogFrameNumber);
        }

        public void SetLatestProductionReport(string reportJson)
        {
            Volatile.Write(ref _latestProductionReportJson, reportJson);
            Interlocked.Increment(ref _latestProductionReportNumber);
        }

        public void SetLatestEffectsFrame(byte[] effectsFrame)
        {
            Volatile.Write(ref _latestEffectsFrame, effectsFrame);
            Interlocked.Increment(ref _latestEffectsFrameNumber);
        }

        public bool TryDequeueEffectsFrame(out byte[] effectsFrame)
        {
            long frameNumber = Volatile.Read(ref _latestEffectsFrameNumber);
            if (frameNumber == _handedOutEffectsFrameNumber)
            {
                effectsFrame = Array.Empty<byte>();
                return false;
            }

            _handedOutEffectsFrameNumber = frameNumber;
            effectsFrame = Volatile.Read(ref _latestEffectsFrame) ?? Array.Empty<byte>();
            return effectsFrame.Length > 0;
        }

        public bool TryDequeueNotification(out string notificationJson)
        {
            if (_rejections.TryDequeue(out var rejectionJson))
            {
                notificationJson = rejectionJson;
                return true;
            }

            long reportNumber = Volatile.Read(ref _latestEconomyReportNumber);
            if (reportNumber != _handedOutEconomyReportNumber)
            {
                _handedOutEconomyReportNumber = reportNumber;
                notificationJson = Volatile.Read(ref _latestEconomyReportJson) ?? "";
                return true;
            }

            long fogFrameNumber = Volatile.Read(ref _latestFogFrameNumber);
            if (fogFrameNumber != _handedOutFogFrameNumber)
            {
                _handedOutFogFrameNumber = fogFrameNumber;
                notificationJson = Volatile.Read(ref _latestFogFrameJson) ?? "";
                return true;
            }

            long productionReportNumber = Volatile.Read(ref _latestProductionReportNumber);
            if (productionReportNumber != _handedOutProductionReportNumber)
            {
                _handedOutProductionReportNumber = productionReportNumber;
                notificationJson = Volatile.Read(ref _latestProductionReportJson) ?? "";
                return true;
            }

            notificationJson = "";
            return false;
        }

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Unsubscribe(this);
    }
}
