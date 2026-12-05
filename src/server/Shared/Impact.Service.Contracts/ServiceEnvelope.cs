namespace Impact.Service.Contracts;

public static class ServiceContractVersions { public const int Current = 1; }
public enum ServiceChannel { Control = 1, Realtime = 2, Persistence = 3 }
public enum ServiceMessageKind
{
    HealthRequest = 1, HealthResponse = 2, RouteBind = 3, RouteRevoke = 4, RouteReceipt = 5,
    Authentication = 6, CharacterOperation = 7, SceneOperation = 8, ResultPublication = 9,
    CommonPrepare = 10, CommonPrepared = 11, CommonCommit = 12, CommonAbort = 13,
    CommonApplied = 14, CommonFinalize = 15, CommonFinalized = 16, CommonResolve = 17,
    NaturalEvent = 18, NaturalEventReceipt = 19, PersistenceCompatibility = 20
}

// A reference to already frozen canonical content, not another canonicalizer.
// Schema is a registered vocabulary key, never a reflection/method/type name.
public sealed record ServicePayloadIdentity
{
    public string Schema { get; }
    public int SchemaVersion { get; }
    public int CanonicalizationVersion { get; }
    public string CanonicalPayloadHash { get; }
    public long SerializedBytes { get; }
    public ServicePayloadIdentity(string schema, int schemaVersion, int canonicalizationVersion,
        string canonicalPayloadHash, long serializedBytes)
    {
        ContractValue.Identifier(schema); ContractValue.Sha256(canonicalPayloadHash);
        ContractValue.Require(schemaVersion > 0 && canonicalizationVersion > 0 && serializedBytes > 0,
            "A fixed payload requires its schema, canonicalization and actual serialized size.");
        Schema = schema; SchemaVersion = schemaVersion; CanonicalizationVersion = canonicalizationVersion;
        CanonicalPayloadHash = canonicalPayloadHash; SerializedBytes = serializedBytes;
    }
}

public sealed record ServiceAdmissionBudget
{
    public long RetainedBytes { get; }
    public int RemainingAdmissionMilliseconds { get; }
    public ServiceAdmissionBudget(long retainedBytes, int remainingAdmissionMilliseconds)
    {
        ContractValue.Require(retainedBytes > 0 && remainingAdmissionMilliseconds > 0,
            "Admission requires a conservative retained-byte budget and a positive remaining duration.");
        RetainedBytes = retainedBytes; RemainingAdmissionMilliseconds = remainingAdmissionMilliseconds;
    }
    // A receiving scheduler applies its own configured caps and starts a local
    // monotonic deadline. Sender TickCount is never compared across processes.
}

// No payload object, callback, Task, live actor, database or execution authority.
// Correlation/transport may change on reconnect; Command/Operation/root hash do not.
public sealed record ServiceEnvelopeMetadata
{
    public int ContractVersion { get; }
    public ServiceMessageKind Kind { get; }
    public ServiceChannel Channel { get; }
    public TransportSessionIdentity Transport { get; }
    public Guid CorrelationId { get; }
    public Guid? CommandId { get; }
    public Guid? OperationId { get; }
    public CharacterOwnerIdentity? Owner { get; }
    public SceneActorIdentity? Actor { get; }
    public ReceivedInputIdentity? Input { get; }
    public long? RouteGeneration { get; }
    public long? SubmitOrdinal { get; }
    public ServicePayloadIdentity Payload { get; }
    public ServiceAdmissionBudget Budget { get; }

    public ServiceEnvelopeMetadata(int contractVersion, ServiceMessageKind kind, ServiceChannel channel,
        TransportSessionIdentity transport, Guid correlationId, Guid? commandId, Guid? operationId,
        CharacterOwnerIdentity? owner, SceneActorIdentity? actor, ReceivedInputIdentity? input,
        long? routeGeneration, long? submitOrdinal, ServicePayloadIdentity payload, ServiceAdmissionBudget budget)
    {
        ArgumentNullException.ThrowIfNull(payload); ArgumentNullException.ThrowIfNull(budget);
        ContractValue.Require(contractVersion == ServiceContractVersions.Current, "Unsupported common service contract version.", ServiceContractError.Incompatible);
        ContractValue.Enum(kind); ContractValue.Enum(channel); transport.Validate(); ContractValue.Guid(correlationId);
        if (commandId is { } command) ContractValue.Guid(command);
        if (operationId is { } operation) ContractValue.Guid(operation);
        owner?.Validate(); actor?.Validate(); input?.Validate();
        ContractValue.Require((routeGeneration is null or > 0) && (submitOrdinal is null or > 0),
            "Present route and submit sequences must be positive.");
        ContractValue.Require(budget.RetainedBytes >= payload.SerializedBytes, "The retained budget cannot be smaller than the frozen payload.");
        if (kind is ServiceMessageKind.CharacterOperation or ServiceMessageKind.SceneOperation)
        {
            ContractValue.Require(commandId.HasValue && owner is not null, "A gameplay command needs its original command and character owner.");
            if (kind == ServiceMessageKind.SceneOperation)
                ContractValue.Require(actor.HasValue && routeGeneration.HasValue, "A scene input needs its actor and acknowledged route generation.");
        }
        if (kind is ServiceMessageKind.CommonPrepare or ServiceMessageKind.CommonPrepared or ServiceMessageKind.CommonCommit
            or ServiceMessageKind.CommonAbort or ServiceMessageKind.CommonApplied or ServiceMessageKind.CommonFinalize
            or ServiceMessageKind.CommonFinalized or ServiceMessageKind.CommonResolve)
            ContractValue.Require(operationId.HasValue && commandId.HasValue && owner is not null && actor.HasValue,
                "A common operation needs stable command/operation and both state authorities.");
        if (kind is ServiceMessageKind.HealthRequest or ServiceMessageKind.HealthResponse or ServiceMessageKind.RouteBind
            or ServiceMessageKind.RouteRevoke or ServiceMessageKind.RouteReceipt or ServiceMessageKind.CommonPrepared
            or ServiceMessageKind.CommonCommit or ServiceMessageKind.CommonAbort
            or ServiceMessageKind.CommonApplied or ServiceMessageKind.CommonFinalize or ServiceMessageKind.CommonFinalized
            or ServiceMessageKind.CommonResolve or ServiceMessageKind.NaturalEventReceipt)
            ContractValue.Require(channel == ServiceChannel.Control, "Completion, resolution and routing require reserved control capacity.");
        ContractVersion = contractVersion; Kind = kind; Channel = channel; Transport = transport; CorrelationId = correlationId;
        CommandId = commandId; OperationId = operationId; Owner = owner; Actor = actor; Input = input;
        RouteGeneration = routeGeneration; SubmitOrdinal = submitOrdinal; Payload = payload; Budget = budget;
    }
}
