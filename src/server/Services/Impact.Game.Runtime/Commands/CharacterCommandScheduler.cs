namespace Impact.Server.Runtime;

// Only admitted work is retained. One ready marker per role/lane feeds fixed worker
// lanes. Unfinished operations reserve their actual conflict domains: unrelated
// extracted scene work may continue while an asset operation waits for I/O.
public sealed partial class CharacterCommandScheduler : IAsyncDisposable
{
    private sealed class Work(CommandEnvelope envelope, OperationTicket ticket,
        Func<CharacterCommandContext, CharacterCommandStep> execute, CancellationToken cancellation,
        CommandExecutionMode mode = CommandExecutionMode.PreparedSteps, Action? retire = null)
    {
        internal readonly CommandEnvelope Envelope = envelope;
        internal readonly OperationTicket Ticket = ticket;
        internal readonly CancellationToken Cancellation = cancellation;
        internal readonly CommandExecutionMode Mode = mode;
        internal readonly Action? Retire = retire;
        internal Func<CharacterCommandContext, CharacterCommandStep> Execute = execute;
        internal LinkedListNode<Work>? Node;
        internal Task? Dependency;
        internal bool Started, Finished, Accepted, Running, Waiting;
        internal long AssetSequence, CommitSequence;
        internal long AcceptedCommitOrdinal;
        internal int AcceptedCommitCount;
        internal CommandCompletionKind? Acceptance;
    }

    private sealed class OwnerState(OwnerKey owner, int shard, long epoch)
    {
        internal readonly OwnerKey Owner = owner;
        internal readonly int Shard = shard;
        internal readonly long Epoch = epoch;
        internal readonly LinkedList<Work> Queue = new();
        internal LinkedListNode<OwnerState>? ReadyCpu, ReadyStorage;
        internal readonly HashSet<ExecutionTurn> Turns = new();
        internal Work? ReadyCpuWork, ReadyStorageWork;
        internal long Bytes;
        internal bool Running => Turns.Count != 0;
        internal bool Waiting => Queue.Any(w => w.Waiting);
        internal bool Legacy, Faulted;
    }

    internal sealed class ExecutionTurn(CharacterCommandScheduler scheduler, CharacterExecutionIdentity identity)
    {
        internal readonly CharacterCommandScheduler Scheduler = scheduler;
        internal readonly CharacterExecutionIdentity Identity = identity;
        internal readonly int ThreadId = Environment.CurrentManagedThreadId;
        internal bool Live = true;
        internal int BorrowedScopes;
        internal bool LegacyAcceptanceNoted;
    }

    [ThreadStatic] private static ExecutionTurn? currentTurn;
    private readonly object gate = new();
    private readonly CharacterCommandSchedulerOptions options;
    private readonly Dictionary<OwnerKey, OwnerState> owners = new();
    private readonly Dictionary<long, OwnerKey> characterOwners = new();
    private readonly Dictionary<Guid, Work> activeCommands = new();
    private readonly LinkedList<OwnerState>[] ready;
    private readonly LinkedList<OwnerState>[] storageReady;
    private readonly Task[] workers;
    private readonly Task maintenance;
    private readonly CancellationTokenSource maintenanceStop = new();
    private TaskCompletionSource changed = NewSignal();
    private Task? disposal;
    private int nextShard, nextStorageShard, commandCount;
    private long bytes, ordinal, commitOrdinal, admitted, completed, rejected, slowSteps, cpuMilliseconds;
    private bool closed, workersStopped, faulted;
    private int maintenanceSourceDisposed;

    public CharacterCommandScheduler(CharacterCommandSchedulerOptions? options = null)
    {
        this.options = options ?? new();
        if (this.options.Shards is < 1 or > 256 || this.options.Workers is < 1 or > 256
            || this.options.StorageWorkers is < 1 or > 256
            || this.options.MaximumOwners < 1 || this.options.MaximumCommandsPerOwner < 1
            || this.options.MaximumBytesPerOwner < 1 || this.options.MaximumCommands < 1
            || this.options.MaximumBytes < 1 || this.options.MaintenanceIntervalMilliseconds < 1
            || this.options.ShutdownTimeoutMilliseconds < 1 || this.options.SlowStepMilliseconds < 1
            || this.options.MaximumContinuationsPerCommand < 1 || this.options.ContinuationRetainedBytes < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        ready = Enumerable.Range(0, this.options.Shards).Select(_ => new LinkedList<OwnerState>()).ToArray();
        storageReady = Enumerable.Range(0, this.options.Shards).Select(_ => new LinkedList<OwnerState>()).ToArray();
        workers = Enumerable.Range(0, this.options.Workers).Select(_ => Task.Run(() => Run(false)))
            .Concat(Enumerable.Range(0, this.options.StorageWorkers).Select(_ => Task.Run(() => Run(true)))).ToArray();
        maintenance = Task.Run(Maintain);
    }

    public CharacterExecutionIdentity? CurrentExecution
        => currentTurn is { Live: true } turn && ReferenceEquals(turn.Scheduler, this)
            && turn.ThreadId == Environment.CurrentManagedThreadId ? turn.Identity : null;

    public CharacterCommandAcceptance? CurrentAcceptance
        => CurrentExecution is not null && currentTurn is { } turn ? ReadAcceptance(turn) : null;

    public CommandDescriptor? CurrentDescriptor
    {
        get
        {
            if (CurrentExecution?.CommandId is not { } commandId) return null;
            lock (gate) return activeCommands.GetValueOrDefault(commandId)?.Envelope.Descriptor;
        }
    }

    public bool HasQuarantinedOwner(OwnerKey owner)
    {
        owner.Validate();
        lock (gate) return faulted || owners.TryGetValue(owner, out var state) && state.Faulted;
    }

    public bool HasPendingOwner(OwnerKey owner)
    {
        owner.Validate();
        lock (gate) return owners.TryGetValue(owner, out var state)
            && (state.Running || state.Waiting || state.Queue.Count != 0);
    }

    public int ShardFor(OwnerKey owner)
    {
        owner.Validate();
        return ShardFor(owner.CharacterId);
    }

    public int ShardFor(long character)
    {
        if (character <= 0) throw new ArgumentOutOfRangeException(nameof(character));
        return (int)((ulong)character % (ulong)options.Shards);
    }

    public bool TrySubmit(CommandEnvelope envelope, Func<CharacterCommandContext, CharacterCommandStep> execute,
        out OperationTicket? ticket, out CommandAdmissionFailure failure, CancellationToken cancellation = default)
        => TrySubmitCore(envelope, execute, out ticket, out failure, cancellation);

    private bool TrySubmitCore(CommandEnvelope envelope, Func<CharacterCommandContext, CharacterCommandStep> execute,
        out OperationTicket? ticket, out CommandAdmissionFailure failure, CancellationToken cancellation,
        CommandExecutionMode mode = CommandExecutionMode.PreparedSteps, Action? retire = null)
    {
        ArgumentNullException.ThrowIfNull(envelope); ArgumentNullException.ThrowIfNull(execute);
        envelope.Owner.Validate();
        if (mode != CommandExecutionMode.LegacyCoroutine && envelope.Descriptor.ExecutionLane == CommandExecutionLane.LegacyStorage)
            throw new ArgumentException("The legacy storage lane is confined to transitional coroutine handlers.", nameof(envelope));
        if (mode == CommandExecutionMode.SceneCoroutine
            && (envelope.Descriptor.Writes & CommandDomain.LegacySession) != 0)
            throw new ArgumentException("Extracted scene commands cannot own legacy session state.", nameof(envelope));
        lock (gate)
        {
            ticket = null;
            failure = AdmissionFailure(envelope, cancellation);
            if (failure != CommandAdmissionFailure.None) { rejected++; return false; }
            if (!owners.TryGetValue(envelope.Owner, out var state))
                state = AddOwner(envelope.Owner, envelope.OwnerEpoch);
            ticket = new(envelope.Owner, envelope.CommandId, NextOrdinal());
            var work = new Work(envelope, ticket, execute, cancellation, mode, retire);
            work.Node = state.Queue.AddLast(work); state.Bytes += envelope.RetainedBytes;
            commandCount++; bytes += envelope.RetainedBytes; admitted++;
            activeCommands.Add(envelope.CommandId, work);
            Publish(state); Pulse();
            return true;
        }
    }

    private CommandAdmissionFailure AdmissionFailure(CommandEnvelope envelope, CancellationToken cancellation)
    {
        if (faulted) return CommandAdmissionFailure.SchedulerFaulted;
        if (closed) return CommandAdmissionFailure.Closed;
        if (CurrentExecution is { } executing && executing.Owner == envelope.Owner
            || CharacterCommandExecution.HasOwnerReservation(this, envelope.Owner))
            return CommandAdmissionFailure.NestedOwnerCommand;
        if (envelope.Descriptor.Cancellation != CommandCancellationBoundary.NotCancelable
            && cancellation.IsCancellationRequested) return CommandAdmissionFailure.Cancelled;
        if (Environment.TickCount64 >= envelope.DeadlineTick) return CommandAdmissionFailure.DeadlineExpired;
        if (activeCommands.ContainsKey(envelope.CommandId)) return CommandAdmissionFailure.DuplicateCommand;
        if (characterOwners.TryGetValue(envelope.Owner.CharacterId, out var knownOwner) && knownOwner != envelope.Owner)
            return CommandAdmissionFailure.OwnerIdentityConflict;
        if (owners.TryGetValue(envelope.Owner, out var state))
        {
            if (state.Faulted) return CommandAdmissionFailure.OwnerFaulted;
            // Epoch zero is an explicitly transitional legacy-only turn. Queued
            // commands may join it, but the existing asset authority still
            // validates real ownership; mixed queued epochs never coexist.
            if (state.Epoch != 0 && state.Epoch != envelope.OwnerEpoch)
                return CommandAdmissionFailure.OwnerEpochConflict;
            if (state.Queue.Any(w => w.Envelope.OwnerEpoch != envelope.OwnerEpoch))
                return CommandAdmissionFailure.OwnerEpochConflict;
            if (state.Queue.Count >= options.MaximumCommandsPerOwner
                || envelope.RetainedBytes > options.MaximumBytesPerOwner - state.Bytes)
                return CommandAdmissionFailure.OwnerCapacity;
        }
        else if (owners.Count >= options.MaximumOwners) return CommandAdmissionFailure.OwnerCapacity;
        if (envelope.RetainedBytes > options.MaximumBytesPerOwner) return CommandAdmissionFailure.OwnerCapacity;
        if (commandCount >= options.MaximumCommands || envelope.RetainedBytes > options.MaximumBytes - bytes)
            return CommandAdmissionFailure.GlobalCapacity;
        return CommandAdmissionFailure.None;
    }

    // Transitional bridge only: acquire immediately or decline. It never waits
    // while the caller holds a scene gate, and never overtakes a queued command.
    public CharacterMutationLease? TryEnterLegacyMutation(long account, long character)
    {
        var owner = new OwnerKey(account, character);
        if (currentTurn is { Live: true } existing)
        {
            if (!ReferenceEquals(existing.Scheduler, this) || existing.Identity.Owner != owner
                || existing.ThreadId != Environment.CurrentManagedThreadId) return null;
            lock (gate)
            {
                // Shutdown closes new admission, not the already running
                // operation's exact-thread child mutations or cleanup.
                if (workersStopped || faulted || owners[owner].Faulted) return null;
                AssertTurn(existing);
                if (existing.Identity.CommandId is { } commandId
                    && (activeCommands[commandId].Envelope.Descriptor.Writes & CommandDomain.Assets) == 0) return null;
                existing.BorrowedScopes++;
                return new(this, existing, borrowed: true);
            }
        }
        lock (gate)
        {
            if (closed || faulted || characterOwners.TryGetValue(character, out var knownOwner) && knownOwner != owner)
                return null;
            if (owners.TryGetValue(owner, out var state))
            {
                if (state.Running || state.Waiting || state.Faulted || state.Queue.Count != 0) return null;
            }
            else
            {
                if (owners.Count >= options.MaximumOwners) return null;
                state = AddOwner(owner, epoch: 0);
            }
            state.Legacy = true;
            var turn = new ExecutionTurn(this, new(owner, NextOrdinal(), null, true, Mode: CommandExecutionMode.LegacyBridge));
            state.Turns.Add(turn); currentTurn = turn;
            return new(this, turn, borrowed: false);
        }
    }

    internal void AssertTurn(ExecutionTurn turn)
    {
        if (!turn.Live || !ReferenceEquals(turn.Scheduler, this) || !ReferenceEquals(currentTurn, turn)
            || turn.ThreadId != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Character mutation authority belongs to a different or finished synchronous turn.");
        lock (gate)
            if (!owners.TryGetValue(turn.Identity.Owner, out var state) || !state.Turns.Contains(turn))
                throw new InvalidOperationException("Character mutation authority is no longer registered with its owner.");
    }

    // Called by the existing common asset entrance after its complete atomic
    // memory installation, before any later publisher can fail. Legacy-only
    // turns have no synthetic business ticket or invented durable receipt.
    public void NoteMemoryAcceptance(long account, long character, long assetSequence, long commitSequence = 0)
    {
        var owner = new OwnerKey(account, character);
        var turn = currentTurn ?? throw new InvalidOperationException("Character acceptance requires a current mutation turn.");
        AssertTurn(turn);
        if (turn.Identity.Owner != owner) throw new InvalidOperationException("Character acceptance owner differs from the current turn.");
        if (assetSequence < 0 || commitSequence < 0) throw new ArgumentOutOfRangeException(nameof(assetSequence));
        lock (gate)
        {
            if (turn.Identity.CommandId is { } commandId)
            {
                var work = activeCommands[commandId];
                MarkAcceptance(work, CommandCompletionKind.AcceptedMemory, assetSequence, commitSequence);
            }
            else turn.LegacyAcceptanceNoted = true;
        }
    }

    // The common asset entrance calls this before planning/installing anything.
    // A queued operation has one atomic acceptance, never a second Mutate that
    // would only discover its conflicting receipt after changing live assets.
    public void RequireMemoryAcceptanceAvailable(long account, long character)
    {
        var owner = new OwnerKey(account, character);
        var turn = currentTurn ?? throw new InvalidOperationException("Character acceptance requires a current mutation turn.");
        AssertTurn(turn);
        if (turn.Identity.Owner != owner) throw new InvalidOperationException("Character acceptance owner differs from the current turn.");
        lock (gate)
        {
            if (owners[owner].Faulted)
                throw new InvalidOperationException("The current owner requires recovery before further asset acceptance.");
            if (turn.Identity.CommandId is { } declaredCommand
                && (activeCommands[declaredCommand].Envelope.Descriptor.Writes & CommandDomain.Assets) == 0)
                throw new InvalidOperationException("The command did not declare an asset write dependency.");
            if (commitOrdinal == long.MaxValue)
                throw new InvalidOperationException("Character commit execution ordinal is exhausted before acceptance.");
            if (turn.Identity.CommandId is { } commandId && activeCommands[commandId] is { } work)
            {
                if (work.Accepted && work.Mode is not (CommandExecutionMode.LegacyCoroutine or CommandExecutionMode.SceneCoroutine))
                    throw new InvalidOperationException("A queued command already used its one atomic memory acceptance.");
                if (work.AcceptedCommitCount == int.MaxValue)
                    throw new InvalidOperationException("Character commit count is exhausted before acceptance.");
            }
        }
    }

    internal CharacterCommandAcceptance ReadAcceptance(ExecutionTurn turn)
    {
        AssertTurn(turn);
        lock (gate)
        {
            if (turn.Identity.CommandId is not { } id) return new(turn.LegacyAcceptanceNoted, 0, 0, 0, 0);
            var work = activeCommands[id];
            return new(work.Accepted, work.AssetSequence, work.CommitSequence,
                work.AcceptedCommitOrdinal, work.AcceptedCommitCount);
        }
    }

    private void MarkAcceptance(Work work, CommandCompletionKind kind, long assetSequence, long commitSequence)
    {
        var legacy = work.Mode is CommandExecutionMode.LegacyCoroutine or CommandExecutionMode.SceneCoroutine;
        if (legacy && kind != CommandCompletionKind.AcceptedMemory)
            throw new InvalidOperationException("Legacy execution tracking cannot prove a durable transaction commit.");
        if (legacy && work.Accepted && (assetSequence <= work.AssetSequence
            || commitSequence != 0 && commitSequence < work.CommitSequence))
            throw new InvalidOperationException("Legacy atomic child commits must advance the actual asset sequence.");
        if (!legacy && work.Acceptance is not null && (work.AssetSequence != assetSequence || work.CommitSequence != commitSequence))
            throw new InvalidOperationException("An accepted command cannot change its fixed commit identity.");
        if (work.Acceptance == CommandCompletionKind.CommittedDurable && kind != work.Acceptance)
            throw new InvalidOperationException("A committed command cannot downgrade its success point.");
        if (kind == CommandCompletionKind.CommittedDurable
            && work.Envelope.Descriptor.Persistence != CommandPersistencePolicy.DurableBeforeSuccess)
            throw new InvalidOperationException("A deferred command cannot claim durable success through the scheduler.");
        var newCommit = legacy || work.Acceptance is null;
        work.Accepted = true; work.Acceptance = kind;
        work.AssetSequence = assetSequence; work.CommitSequence = commitSequence;
        if (newCommit)
        {
            work.AcceptedCommitOrdinal = checked(++commitOrdinal);
            work.AcceptedCommitCount = checked(work.AcceptedCommitCount + 1);
        }
        work.Ticket.SetState(kind == CommandCompletionKind.CommittedDurable
            ? CommandOperationState.CommittedDurable : CommandOperationState.AcceptedMemory);
    }

    internal void ReleaseLegacy(ExecutionTurn turn, bool borrowed)
    {
        AssertTurn(turn);
        lock (gate)
        {
            if (borrowed)
            {
                if (turn.BorrowedScopes <= 0) throw new InvalidOperationException("Character mutation scope was already released.");
                turn.BorrowedScopes--; return;
            }
            if (!turn.Identity.IsLegacyBridge || turn.BorrowedScopes != 0)
                throw new InvalidOperationException("Nested character mutation scopes must finish before the owning scope.");
            var state = owners[turn.Identity.Owner];
            if (!state.Turns.Remove(turn)) throw new InvalidOperationException("Character mutation turn differs.");
            turn.Live = false; currentTurn = null; state.Legacy = false;
            Publish(state); ForgetIdle(state); StopDrainedWorkers(); Pulse();
        }
    }

    private OwnerState AddOwner(OwnerKey owner, long epoch)
    {
        var state = new OwnerState(owner, ShardFor(owner), epoch);
        owners.Add(owner, state); characterOwners.Add(owner.CharacterId, owner);
        return state;
    }

    private long NextOrdinal()
    {
        if (ordinal == long.MaxValue) throw new InvalidOperationException("Character command ordinal exhausted.");
        return ++ordinal;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private void Pulse() { var previous = changed; changed = NewSignal(); previous.TrySetResult(); }

    private Work? FindRunnable(OwnerState state, bool storageLane)
    {
        if (state.Legacy) return null;
        var predecessorReads = CommandDomain.None;
        var predecessorWrites = CommandDomain.None;
        foreach (var candidate in state.Queue)
        {
            var descriptor = candidate.Envelope.Descriptor;
            if ((candidate.Envelope.Descriptor.ExecutionLane == CommandExecutionLane.LegacyStorage) == storageLane
                && !candidate.Running && !candidate.Waiting && (!closed || candidate.Started)
                && (!state.Faulted || candidate.Started)
                && (descriptor.Writes & (predecessorReads | predecessorWrites)) == 0
                && (predecessorWrites & (descriptor.Reads | descriptor.Writes | descriptor.Qualifications)) == 0)
                return candidate;
            predecessorReads |= descriptor.Reads | descriptor.Qualifications;
            predecessorWrites |= descriptor.Writes;
        }
        return null;
    }

    private void Publish(OwnerState state)
    {
        if (workersStopped || faulted) return;
        if (state.ReadyCpu is null && FindRunnable(state, storageLane: false) is { } cpu)
        {
            state.ReadyCpuWork = cpu;
            state.ReadyCpu = ready[state.Shard].AddLast(state);
        }
        if (state.ReadyStorage is null && FindRunnable(state, storageLane: true) is { } storage)
        {
            state.ReadyStorageWork = storage;
            state.ReadyStorage = storageReady[state.Shard].AddLast(state);
        }
    }
    private void RemoveReady(OwnerState state, bool? storageLane = null)
    {
        if (storageLane != true)
        {
            if (state.ReadyCpu is { } cpu) cpu.List!.Remove(cpu);
            state.ReadyCpu = null; state.ReadyCpuWork = null;
        }
        if (storageLane != false)
        {
            if (state.ReadyStorage is { } storage) storage.List!.Remove(storage);
            state.ReadyStorage = null; state.ReadyStorageWork = null;
        }
    }
    private void ForgetIdle(OwnerState state)
    {
        if (state.Running || state.Waiting || state.Faulted || state.Queue.Count != 0) return;
        RemoveReady(state); owners.Remove(state.Owner); characterOwners.Remove(state.Owner.CharacterId);
    }

    private OwnerState? TakeReady(bool storageLane, out Work? work)
    {
        work = null;
        var lane = storageLane ? storageReady : ready;
        for (var i = 0; i < ready.Length; i++)
        {
            var shard = storageLane ? nextStorageShard : nextShard;
            if (storageLane) nextStorageShard = (nextStorageShard + 1) % ready.Length;
            else nextShard = (nextShard + 1) % ready.Length;
            if (lane[shard].First is not { } node) continue;
            var state = node.Value; work = storageLane ? state.ReadyStorageWork : state.ReadyCpuWork;
            RemoveReady(state, storageLane); return state;
        }
        return null;
    }

    private CharacterCommandResult? ExpiredBeforeStart(Work work)
    {
        if (work.Started) return null;
        if (work.Envelope.Descriptor.Cancellation != CommandCancellationBoundary.NotCancelable
            && (work.Cancellation.IsCancellationRequested || work.Ticket.CancellationRequested))
            return new(CommandCompletionKind.CancelledBeforeExecution);
        return Environment.TickCount64 >= work.Envelope.DeadlineTick
            ? new(CommandCompletionKind.DeadlineBeforeExecution) : null;
    }

    private async Task Run(bool storageLane)
    {
        try
        {
            while (true)
            {
                OwnerState? state; Work? work; Task? wait;
                lock (gate)
                {
                    if (workersStopped || faulted) return;
                    state = TakeReady(storageLane, out work);
                    if (state is not null && work is not null)
                    {
                        if (ExpiredBeforeStart(work) is { } expired)
                        { Finish(state, work, expired); Publish(state); ForgetIdle(state); continue; }
                        work.Running = true; work.Started = true;
                        work.Ticket.SetState(CommandOperationState.Executing); wait = null;
                        Publish(state);
                    }
                    else wait = changed.Task;
                }
                if (wait is not null) { await wait.ConfigureAwait(false); continue; }
                if (state is null || work is null) continue;
                Execute(state, work);
            }
        }
        catch (Exception error)
        {
            lock (gate)
            {
                faulted = true;
                foreach (var state in owners.Values.ToArray())
                {
                    RemoveReady(state);
                    foreach (var work in state.Queue.ToArray())
                        if (!work.Running)
                            Finish(state, work, FaultResult(work, error));
                    state.Faulted = true;
                }
                Pulse();
            }
        }
    }

    private void Execute(OwnerState state, Work work)
    {
        CharacterCommandStep? step = null; Exception? failure = null;
        var startedAt = Environment.TickCount64;
        var turn = new ExecutionTurn(this, new(state.Owner, work.Ticket.CommandOrdinal, work.Envelope.CommandId,
            false, work.Envelope.OwnerEpoch, work.Mode));
        lock (gate) state.Turns.Add(turn);
        currentTurn = turn;
        try
        {
            var context = new CharacterCommandContext(this, turn, work.Envelope, work.Ticket, work.Dependency,
                work.Cancellation, (kind, assetSequence, commitSequence) =>
                {
                    lock (gate)
                    {
                        MarkAcceptance(work, kind, assetSequence, commitSequence);
                    }
                });
            step = work.Execute(context) ?? throw new InvalidOperationException("A command step returned no result.");
            if (turn.BorrowedScopes != 0) throw new InvalidOperationException("A command step leaked a borrowed mutation scope.");
        }
        catch (Exception error) { failure = error; }
        finally { turn.Live = false; currentTurn = null; }
        var elapsed = Math.Max(0, Environment.TickCount64 - startedAt);
        Task? dependency = null;
        lock (gate)
        {
            cpuMilliseconds += elapsed;
            if (elapsed > options.SlowStepMilliseconds) slowSteps++;
            work.Running = false; state.Turns.Remove(turn);
            if (work.Finished) { ForgetIdle(state); Pulse(); return; }
            if (failure is not null)
            {
                Quarantine(state, work, FaultResult(work, failure));
            }
            else if (step!.Kind == CharacterCommandStep.StepKind.Complete)
            {
                var result = step.Result!;
                if (!ValidResult(work, result))
                    Quarantine(state, work, FaultResult(work,
                        new InvalidOperationException("The command result contradicts its acceptance or persistence policy.")));
                else if (result.Kind is CommandCompletionKind.CommitUnknown or CommandCompletionKind.FaultedBeforeAcceptance
                    or CommandCompletionKind.FaultedAfterAcceptance or CommandCompletionKind.OwnerFaulted
                    or CommandCompletionKind.ShutdownUnresolved)
                    Quarantine(state, work, result);
                else Finish(state, work, result);
            }
            else
            {
                work.Execute = step.Next!; work.Dependency = step.Dependency;
                if (step.Kind == CharacterCommandStep.StepKind.Wait && !step.Dependency!.IsCompleted)
                {
                    work.Waiting = true; dependency = step.Dependency;
                    work.Ticket.SetState(CommandOperationState.WaitingExternal);
                }
            }
            Publish(state); ForgetIdle(state); Pulse();
        }
        if (dependency is not null)
        {
            // One callback per admitted waiting head, no Task.Run per operation
            // or retry, and no business continuation on the completing thread.
            _ = dependency.ContinueWith(static (task, boxed) =>
            {
                var pending = ((CharacterCommandScheduler Scheduler, OwnerState Owner, Work Work))boxed!;
                _ = task.Exception;
                pending.Scheduler.DependencyCompleted(pending.Owner, pending.Work, task);
            }, (this, state, work), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private static bool ValidResult(Work work, CharacterCommandResult result)
    {
        if (result.Kind is CommandCompletionKind.Executed or CommandCompletionKind.ExecutedFailure
            && work.Mode is not (CommandExecutionMode.LegacyCoroutine or CommandExecutionMode.SceneCoroutine)) return false;
        if (result.Kind == CommandCompletionKind.AcceptedMemory
            && (work.Acceptance != CommandCompletionKind.AcceptedMemory
                || work.Envelope.Descriptor.Persistence == CommandPersistencePolicy.DurableBeforeSuccess)) return false;
        if (result.Kind == CommandCompletionKind.CommittedDurable
            && (work.Acceptance != CommandCompletionKind.CommittedDurable
                || work.Envelope.Descriptor.Persistence != CommandPersistencePolicy.DurableBeforeSuccess)) return false;
        if (result.Kind == CommandCompletionKind.Published
            && (!work.Accepted || work.Envelope.Descriptor.Persistence == CommandPersistencePolicy.DurableBeforeSuccess
                && work.Acceptance != CommandCompletionKind.CommittedDurable)) return false;
        if (result.Kind is CommandCompletionKind.CancelledBeforeExecution or CommandCompletionKind.DeadlineBeforeExecution)
            return false; // Only the scheduler may prove that no step started.
        if (result.Kind == CommandCompletionKind.FaultedAfterAcceptance && !work.Accepted) return false;
        if (work.Accepted && result.Kind is CommandCompletionKind.RejectedBeforeAcceptance
            or CommandCompletionKind.CancelledBeforeExecution or CommandCompletionKind.DeadlineBeforeExecution
            or CommandCompletionKind.FaultedBeforeAcceptance) return false;
        if (work.Accepted && (result.AssetSequence != work.AssetSequence || result.CommitSequence != work.CommitSequence)) return false;
        return true;
    }

    private void DependencyCompleted(OwnerState state, Work work, Task task)
    {
        lock (gate)
        {
            if (work.Finished || !ReferenceEquals(work.Dependency, task)) return;
            work.Waiting = false; Publish(state); Pulse();
        }
    }

    private static CharacterCommandResult FaultResult(Work work, Exception error)
    {
        var diagnostic = $"{error.GetType().Name}: {error.Message}";
        if (diagnostic.Length > 1024) diagnostic = diagnostic[..1024];
        return new(work.Accepted ? CommandCompletionKind.FaultedAfterAcceptance : CommandCompletionKind.FaultedBeforeAcceptance,
            work.AssetSequence, work.CommitSequence, diagnostic);
    }

    private void Quarantine(OwnerState state, Work work, CharacterCommandResult result)
    {
        state.Faulted = true; RemoveReady(state); Finish(state, work, result);
        foreach (var queued in state.Queue.ToArray())
            if (!queued.Started)
                Finish(state, queued, new(CommandCompletionKind.OwnerFaulted, diagnostic: "The preceding role operation needs explicit recovery."));
        // Independently started scene/asset operations keep their real coroutine
        // until its finally completes. Faulted ownership rejects new mutations
        // and remains retained for explicit recovery; never retire a live await.
    }

    private void Finish(OwnerState state, Work work, CharacterCommandResult result)
    {
        if (work.Finished) return;
        work.Finished = true;
        work.Waiting = false;
        if (ReferenceEquals(state.ReadyCpuWork, work)) RemoveReady(state, false);
        if (ReferenceEquals(state.ReadyStorageWork, work)) RemoveReady(state, true);
        if (work.Node is { } node) { state.Queue.Remove(node); work.Node = null; }
        state.Bytes -= work.Envelope.RetainedBytes; bytes -= work.Envelope.RetainedBytes; commandCount--;
        activeCommands.Remove(work.Envelope.CommandId); completed++;
        work.Retire?.Invoke();
        work.Ticket.Complete(new(state.Owner, work.Envelope.CommandId, work.Ticket.CommandOrdinal,
            result.Kind, work.Accepted, result.AssetSequence, result.CommitSequence, result.Diagnostic)
        { AcceptedCommitOrdinal = work.AcceptedCommitOrdinal, AcceptedCommitCount = work.AcceptedCommitCount });
        StopDrainedWorkers();
    }

    // Called under gate. A timed-out Dispose remains failed, but the original
    // heads can still genuinely finish. Stop their now-idle workers exactly
    // once instead of leaving a closed scheduler permanently waiting.
    private void StopDrainedWorkers()
    {
        if (!closed || workersStopped || faulted
            || owners.Values.Any(s => s.Running || s.Waiting || s.Queue.Count != 0)) return;
        workersStopped = true; Pulse();
        _ = Task.WhenAll(workers.Append(maintenance)).ContinueWith(static (completed, boxed) =>
        {
            _ = completed.Exception;
            ((CharacterCommandScheduler)boxed!).DisposeMaintenanceSource();
        }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void DisposeMaintenanceSource()
    {
        lock (gate)
            if (Interlocked.Exchange(ref maintenanceSourceDisposed, 1) == 0) maintenanceStop.Dispose();
    }

    private async Task Maintain()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(options.MaintenanceIntervalMilliseconds));
        try
        {
            while (await timer.WaitForNextTickAsync(maintenanceStop.Token).ConfigureAwait(false))
            {
                lock (gate)
                {
                    foreach (var state in owners.Values.ToArray())
                    {
                        foreach (var work in state.Queue.ToArray())
                            if (ExpiredBeforeStart(work) is { } expired) Finish(state, work, expired);
                        Publish(state); ForgetIdle(state);
                    }
                    Pulse();
                }
            }
        }
        catch (OperationCanceledException) when (maintenanceStop.IsCancellationRequested) { }
    }

    public CharacterCommandSchedulerSnapshot Snapshot()
    {
        lock (gate)
        {
            var oldest = owners.Values.SelectMany(s => s.Queue).Select(w => w.Envelope.AdmittedAtTick).DefaultIfEmpty(Environment.TickCount64).Min();
            return new(owners.Count, commandCount, bytes, owners.Values.Count(s => s.ReadyCpu is not null || s.ReadyStorage is not null), owners.Values.Count(s => s.Running),
                owners.Values.Count(s => s.Waiting), owners.Values.Count(s => s.Faulted), owners.Values.Count(s => s.Legacy),
                Math.Max(0, Environment.TickCount64 - oldest), admitted, completed, rejected, slowSteps, cpuMilliseconds, closed, faulted)
            { LiveWorkers = workers.Count(worker => !worker.IsCompleted) };
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return new(disposal ??= Stop());
    }

    // A failed aggregate drain must not cause persistence to release an owner
    // whose actual callback, SQL completion or coroutine cleanup is still live.
    // Idle successful owners are forgotten; quarantined owners are retained.
    public bool CanReleaseOwnerAfterShutdown(OwnerKey owner)
    {
        owner.Validate();
        lock (gate) return closed && !faulted && !owners.ContainsKey(owner);
    }

    private async Task Stop()
    {
        // Stop is first entered under gate; RunContinuationsAsynchronously on
        // every ticket/signal prevents user code executing in this critical section.
        var deadline = checked(Environment.TickCount64 + options.ShutdownTimeoutMilliseconds);
        lock (gate)
        {
            closed = true;
            foreach (var state in owners.Values.ToArray())
            {
                RemoveReady(state);
                foreach (var work in state.Queue.ToArray())
                {
                    if (work.Started) continue;
                    Finish(state, work, new(CommandCompletionKind.CancelledBeforeExecution,
                        diagnostic: "Scheduler admission is closed before execution."));
                }
                Publish(state);
                ForgetIdle(state);
            }
            maintenanceStop.Cancel(); Pulse();
        }
        // Started heads, including async external waits, keep their real
        // context and continuation route. Cancel only work proven unstarted.
        // Legacy synchronous callers also retain their exact active turn.
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (faulted)
                    throw new InvalidOperationException("Character scheduler faulted; unresolved owners remain retained and cannot be released.");
                if (owners.Values.All(s => !s.Running && !s.Waiting && s.Queue.Count == 0))
                {
                    StopDrainedWorkers(); break;
                }
                wait = changed.Task;
            }
            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) throw ShutdownTimeout();
            try { await wait.WaitAsync(TimeSpan.FromMilliseconds(remaining)).ConfigureAwait(false); }
            catch (TimeoutException) { throw ShutdownTimeout(); }
        }
        var workerDrain = Task.WhenAll(workers.Append(maintenance));
        if (!workerDrain.IsCompleted)
        {
            var remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) throw ShutdownTimeout();
            try { await workerDrain.WaitAsync(TimeSpan.FromMilliseconds(remaining)).ConfigureAwait(false); }
            catch (TimeoutException) { throw ShutdownTimeout(); }
        }
        else await workerDrain.ConfigureAwait(false);
        DisposeMaintenanceSource();
        lock (gate)
            if (owners.Values.Any(s => s.Faulted))
                throw new InvalidOperationException("Character shutdown retained quarantined or unknown-commit owners; recovery is required before releasing persistence ownership.");
    }

    private TimeoutException ShutdownTimeout()
    {
        lock (gate)
        {
            var pending = owners.Values.Count(s => s.Running || s.Waiting || s.Queue.Count != 0);
            // Do not Finish tickets or Retire coroutine contexts. A later real
            // completion can still run its finally and update its true result.
            return new TimeoutException($"Character shutdown deadline exceeded with {pending} active owners; heads, contexts and ownership remain retained for actual completion or recovery.");
        }
    }
}
