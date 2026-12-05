using Impact.Server.Domain;

namespace Impact.Server.Runtime;

// Account identity is mandatory even when a storage table uses character_id.
// Constructing a key does not authenticate it; the caller must use a verified
// account and the existing asset authority must still verify ownership/epoch.
public readonly record struct OwnerKey
{
    public long AccountId { get; }
    public long CharacterId { get; }

    public OwnerKey(long accountId, long characterId)
    {
        if (accountId <= 0) throw new ArgumentOutOfRangeException(nameof(accountId));
        if (characterId <= 0) throw new ArgumentOutOfRangeException(nameof(characterId));
        AccountId = accountId;
        CharacterId = characterId;
    }

    public void Validate()
    {
        if (AccountId <= 0 || CharacterId <= 0)
            throw new ArgumentException("An owner key requires a positive account and character identity.");
    }
}

[Flags]
public enum CommandDomain
{
    None = 0,
    Assets = 1,
    PermanentAttributes = 2,
    Quests = 4,
    SceneState = 8,
    Movement = 16,
    RuntimeHealth = 32,
    Presentation = 64,
    // Unmigrated handlers still own the session's mutable protocol state.
    // Scene commands use their explicit state domains instead of borrowing it.
    LegacySession = 128,
    Lifecycle = 256,
    AccountWallet = 512,
    Delivery = 1024,
    All = Assets | PermanentAttributes | Quests | SceneState | Movement | RuntimeHealth | Presentation | LegacySession | Lifecycle | AccountWallet | Delivery
}

public enum CommandOwnerKind { Character, CharacterAndScene }
public enum CommandPersistencePolicy { MemoryOnly, DeferredSave, DurableBeforeSuccess }
public enum CommandCancellationBoundary { BeforeExecution, CooperativeUntilAcceptance, NotCancelable }
public enum CommandExecutionMode { PreparedSteps, LegacyCoroutine, LegacyBridge, SceneCoroutine }
public enum CommandExecutionLane { Cpu, LegacyStorage }

public sealed record CommandDescriptor
{
    public string Kind { get; }
    public CommandOwnerKind OwnerKind { get; }
    public CommandDomain Reads { get; }
    public CommandDomain Writes { get; }
    public CommandDomain Qualifications { get; }
    public CommandPersistencePolicy Persistence { get; }
    public CommandCancellationBoundary Cancellation { get; }
    public bool RequiresCommonCommit { get; }
    public string? NaturalSourceKind { get; }
    public CommandExecutionLane ExecutionLane { get; }

    public CommandDescriptor(string kind, CommandOwnerKind ownerKind, CommandDomain reads,
        CommandDomain writes, CommandDomain qualifications, CommandPersistencePolicy persistence,
        CommandCancellationBoundary cancellation = CommandCancellationBoundary.BeforeExecution,
        bool requiresCommonCommit = false, string? naturalSourceKind = null,
        CommandExecutionLane executionLane = CommandExecutionLane.Cpu)
    {
        if (string.IsNullOrWhiteSpace(kind) || kind.Length > 128)
            throw new ArgumentException("A bounded command kind is required.", nameof(kind));
        if (!Enum.IsDefined(ownerKind) || !Enum.IsDefined(persistence) || !Enum.IsDefined(cancellation)
            || !Enum.IsDefined(executionLane))
            throw new ArgumentOutOfRangeException(nameof(ownerKind));
        const CommandDomain all = CommandDomain.All;
        if (((reads | writes | qualifications) & ~all) != 0)
            throw new ArgumentOutOfRangeException(nameof(writes));
        if (requiresCommonCommit && ownerKind != CommandOwnerKind.CharacterAndScene)
            throw new ArgumentException("A common role/scene commit needs both authorities.", nameof(ownerKind));
        if (naturalSourceKind is { Length: > 128 } || naturalSourceKind is not null && string.IsNullOrWhiteSpace(naturalSourceKind))
            throw new ArgumentException("A natural source kind must be bounded and nonempty.", nameof(naturalSourceKind));
        Kind = kind; OwnerKind = ownerKind; Reads = reads; Writes = writes; Qualifications = qualifications;
        Persistence = persistence; Cancellation = cancellation; RequiresCommonCommit = requiresCommonCommit;
        NaturalSourceKind = naturalSourceKind;
        ExecutionLane = executionLane;
    }

    public bool ConflictsWith(CommandDescriptor other)
        => (Writes & (other.Reads | other.Writes | other.Qualifications)) != 0
            || (other.Writes & (Reads | Writes | Qualifications)) != 0;
}

public sealed record CommandSourceIdentity
{
    public string Producer { get; }
    public string? NaturalKey { get; }
    public long ConnectionGeneration { get; }
    public long ReceiveSequence { get; }

    public CommandSourceIdentity(string producer, string? naturalKey = null,
        long connectionGeneration = 0, long receiveSequence = 0)
    {
        if (string.IsNullOrWhiteSpace(producer) || producer.Length > 128)
            throw new ArgumentException("A bounded producer identity is required.", nameof(producer));
        if (naturalKey is { Length: > 512 } || naturalKey is not null && string.IsNullOrWhiteSpace(naturalKey))
            throw new ArgumentException("A source key must be bounded and nonempty.", nameof(naturalKey));
        if (connectionGeneration < 0 || receiveSequence < 0
            || (connectionGeneration == 0) != (receiveSequence == 0))
            throw new ArgumentException("Connection generation and receive sequence must both be present or both absent.");
        Producer = producer; NaturalKey = naturalKey; ConnectionGeneration = connectionGeneration;
        ReceiveSequence = receiveSequence;
    }
}

// A value identity, never a live scene object or a reusable commit capability.
public sealed record CommandSceneIdentity
{
    public SceneInstanceKey Scene { get; }
    public uint ActorId { get; }
    public Guid LeaseToken { get; }
    public Guid ActorIncarnation { get; }

    public CommandSceneIdentity(SceneInstanceKey scene, uint actorId, Guid leaseToken, Guid actorIncarnation)
    {
        if (string.IsNullOrWhiteSpace(scene.MapId) || scene.MapId.Length > 256
            || actorId == 0 || leaseToken == Guid.Empty || actorIncarnation == Guid.Empty)
            throw new ArgumentException("An actual scene, actor and existing lease/incarnation identities are required.");
        Scene = scene; ActorId = actorId; LeaseToken = leaseToken; ActorIncarnation = actorIncarnation;
    }
}

public sealed record CommandEnvelope
{
    public CommandDescriptor Descriptor { get; }
    public OwnerKey Owner { get; }
    public long OwnerEpoch { get; }
    public Guid CommandId { get; }
    public Guid TraceId { get; }
    public CommandSourceIdentity Source { get; }
    public CommandSceneIdentity? Scene { get; }
    public string? RequestHash { get; }
    public long AdmittedAtTick { get; }
    public long DeadlineTick { get; }
    public long RetainedBytes { get; }

    // RetainedBytes is the producer's conservative budget for envelope, fixed
    // payload, planner and captured references; it is not a CLR heap measurement.
    public CommandEnvelope(CommandDescriptor descriptor, OwnerKey owner, long ownerEpoch,
        Guid commandId, Guid traceId, CommandSourceIdentity source, long retainedBytes,
        long admittedAtTick, long deadlineTick, CommandSceneIdentity? scene = null, string? requestHash = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor); ArgumentNullException.ThrowIfNull(source);
        owner.Validate();
        if (ownerEpoch <= 0 || commandId == Guid.Empty || traceId == Guid.Empty || retainedBytes < 1
            || admittedAtTick < 0 || deadlineTick < admittedAtTick)
            throw new ArgumentException("Command identity, epoch, capacity and monotonic deadline are required.");
        if (descriptor.OwnerKind == CommandOwnerKind.CharacterAndScene && scene is null)
            throw new ArgumentException("This command requires an actual scene identity.", nameof(scene));
        if (descriptor.NaturalSourceKind is not null && source.NaturalKey is null)
            throw new ArgumentException("This command requires its natural source identity.", nameof(source));
        if (requestHash is not null && (requestHash.Length != 64 || requestHash.Any(c => !Uri.IsHexDigit(c))))
            throw new ArgumentException("A frozen ingress request hash must be a complete SHA-256 value.", nameof(requestHash));
        Descriptor = descriptor; Owner = owner; OwnerEpoch = ownerEpoch; CommandId = commandId; TraceId = traceId;
        Source = source; RetainedBytes = retainedBytes; AdmittedAtTick = admittedAtTick; DeadlineTick = deadlineTick;
        Scene = scene;
        RequestHash = requestHash;
    }
}

public enum CommandAdmissionFailure
{
    None, Closed, SchedulerFaulted, OwnerFaulted, OwnerIdentityConflict, OwnerEpochConflict,
    OwnerCapacity, GlobalCapacity, DuplicateCommand, Cancelled, DeadlineExpired, NestedOwnerCommand
}

public enum CommandOperationState { Queued, Executing, WaitingExternal, AcceptedMemory, CommittedDurable, Completed }
public enum CommandCompletionKind
{
    AcceptedMemory, CommittedDurable, Published, RejectedBeforeAcceptance, CommitUnknown,
    CancelledBeforeExecution, DeadlineBeforeExecution, FaultedBeforeAcceptance, FaultedAfterAcceptance,
    OwnerFaulted, ShutdownUnresolved, Executed, ExecutedFailure
}

// This receipt never pretends that a scheduler admission is an asset acceptance,
// or that an asset acceptance is a PostgreSQL commit. Existing source/receipt
// roots remain authoritative for business deduplication and persistence.
public sealed record CommandReceipt(OwnerKey Owner, Guid CommandId, long CommandOrdinal,
    CommandCompletionKind Kind, bool Accepted, long AssetSequence, long CommitSequence, string? Diagnostic)
{
    // A legacy coroutine can contain several independently atomic common
    // mutations. These are execution ordinals, never scene or PG versions.
    public long AcceptedCommitOrdinal { get; init; }
    public int AcceptedCommitCount { get; init; }
}

public readonly record struct CharacterCommandAcceptance(bool Accepted, long AssetSequence,
    long CommitSequence, long AcceptedCommitOrdinal, int AcceptedCommitCount);

public sealed record CharacterCommandResult
{
    public CommandCompletionKind Kind { get; }
    public long AssetSequence { get; }
    public long CommitSequence { get; }
    public string? Diagnostic { get; }

    public CharacterCommandResult(CommandCompletionKind kind, long assetSequence = 0,
        long commitSequence = 0, string? diagnostic = null)
    {
        if (!Enum.IsDefined(kind) || assetSequence < 0 || commitSequence < 0 || diagnostic is { Length: > 1024 })
            throw new ArgumentException("A known result, nonnegative sequences and bounded diagnostic are required.");
        Kind = kind; AssetSequence = assetSequence; CommitSequence = commitSequence; Diagnostic = diagnostic;
    }
}

public sealed class OperationTicket
{
    private readonly TaskCompletionSource<CommandReceipt> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int operationState = (int)CommandOperationState.Queued;
    private int cancellationRequested;
    public OwnerKey Owner { get; }
    public Guid CommandId { get; }
    public long CommandOrdinal { get; }
    public CommandOperationState State => (CommandOperationState)Volatile.Read(ref operationState);
    public Task<CommandReceipt> Completion => completion.Task;
    public bool CancellationRequested => Volatile.Read(ref cancellationRequested) != 0;

    internal OperationTicket(OwnerKey owner, Guid commandId, long ordinal)
    { Owner = owner; CommandId = commandId; CommandOrdinal = ordinal; }

    // Once a step has begun, cancellation is only a cooperative request. It
    // cannot erase a transaction, release an unresolved head or imply rollback.
    public void RequestCancellation() => Interlocked.Exchange(ref cancellationRequested, 1);
    internal void SetState(CommandOperationState state)
    {
        while (true)
        {
            var previous = Volatile.Read(ref operationState);
            if (previous == (int)CommandOperationState.Completed) return;
            if (Interlocked.CompareExchange(ref operationState, (int)state, previous) == previous) return;
        }
    }
    internal void Complete(CommandReceipt receipt)
    { SetState(CommandOperationState.Completed); completion.TrySetResult(receipt); }
}

public sealed record CharacterCommandSchedulerOptions(int Shards = 4, int Workers = 4,
    int MaximumOwners = 256, int MaximumCommandsPerOwner = 256, long MaximumBytesPerOwner = 1024 * 1024,
    int MaximumCommands = 16384, long MaximumBytes = 64 * 1024 * 1024,
    int MaintenanceIntervalMilliseconds = 100, int ShutdownTimeoutMilliseconds = 5000,
    int SlowStepMilliseconds = 1, int MaximumContinuationsPerCommand = 64,
    int ContinuationRetainedBytes = 512, int StorageWorkers = 4);

public sealed record CharacterCommandSchedulerSnapshot(int Owners, int Commands, long RetainedBytes,
    int ReadyOwners, int RunningOwners, int WaitingOwners, int FaultedOwners, int LegacyOwners,
    long OldestQueuedMilliseconds, long Admitted, long Completed, long Rejected, long SlowSteps,
    long CpuMilliseconds, bool Closed, bool Faulted)
{
    public int LiveWorkers { get; init; }
}
