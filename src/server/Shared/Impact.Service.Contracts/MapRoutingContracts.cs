namespace Impact.Service.Contracts;

// Game grants the character owner; Map grants the concrete scene actor. Neither
// construction nor an endpoint address authenticates either grant. Gateway must
// obtain Admission from its authenticated Game and Open from this exact Map.
public sealed record MapRouteBinding
{
    public CharacterOwnerIdentity Owner { get; }
    public SceneActorIdentity Actor { get; }
    public GatewayConnectionIdentity Connection { get; }
    public long RouteGeneration { get; }
    public ServiceInstanceIdentity Map { get; }
    public Guid EntryOperationId { get; }
    public MapRouteBinding(CharacterOwnerIdentity owner, SceneActorIdentity actor,
        GatewayConnectionIdentity connection, long routeGeneration, ServiceInstanceIdentity map, Guid entryOperationId)
    {
        ArgumentNullException.ThrowIfNull(owner); ArgumentNullException.ThrowIfNull(connection);
        owner.Validate(); actor.Validate(); connection.Validate(); map.RequireKind(ServiceKind.Map);
        ContractValue.Require(connection.Endpoint == ClientEndpoint.Zone && routeGeneration > 0 && map == actor.Scene.Authority,
            "A Map route binds the exact Zone connection, positive route generation and real actor authority.");
        ContractValue.Guid(entryOperationId);
        Owner = owner; Actor = actor; Connection = connection; RouteGeneration = routeGeneration;
        Map = map; EntryOperationId = entryOperationId;
    }
    public void RequireCompletion(CommonCompletionProof completion, bool entry = false)
    {
        ArgumentNullException.ThrowIfNull(completion);
        var identity = completion.Finalize.Commit.Plan.Identity;
        ContractValue.Require(identity.Owner == Owner && identity.Actor == Actor && (!entry || identity.OperationId == EntryOperationId),
            "A route completion must preserve its real owner, actor incarnation and entry operation.", ServiceContractError.IdentityConflict);
    }
}

public sealed record GameZoneEntryRequest(GatewayConnectionIdentity Connection, long ReceiveSequence, byte[] Plaintext);
public sealed record GameZoneEntryResolveRequest(GatewayConnectionIdentity Connection, Guid OriginalEntryRequestId);
public enum GameZoneAuthorizationFailure
{
    InvalidConnection = 1, TicketUnavailable = 2, SelectionChanged = 3,
    CharacterUnavailable = 4, AlreadyConnected = 5,
    PreparationRejectedBeforeAssets = 6, PreparationOwnerReleased = 7,
    MalformedInput = 8, AdmissionUnavailable = 9, MapReservationOwnerReleased = 10
}

// No Map actor was created, or the actual Map issued a reservation refusal.
// Failed prepared owners additionally require actual Archive release evidence.
public sealed record GameZoneEntryEarlyRejection(ServiceInstanceIdentity Game,
    GatewayConnectionIdentity Connection, Guid EntryOperationId, GameZoneAuthorizationFailure Reason)
{
    public CommonGameFenceEvidence? PreparationRelease { get; init; }
    public MapActorReservationRejection? MapReservationRejection { get; init; }
    public void Validate(ServiceInstanceIdentity expectedGame, GatewayConnectionIdentity expectedConnection, Guid original)
    {
        Game.RequireKind(ServiceKind.Game); Connection.Validate(); ContractValue.Guid(EntryOperationId);
        ContractValue.Require(Game == expectedGame && Connection == expectedConnection && EntryOperationId == original
            && Connection.Endpoint == ClientEndpoint.Zone && Enum.IsDefined(Reason),
            "An early entry refusal must preserve its real Game, Zone generation, original root and authorization reason.",
            ServiceContractError.IdentityConflict);
        if (Reason is GameZoneAuthorizationFailure.PreparationOwnerReleased or GameZoneAuthorizationFailure.MapReservationOwnerReleased)
            ContractValue.Require(PreparationRelease is { Kind: CommonGameFenceEvidenceKind.ReleasedByArchive } release
                && release.Owner.Authority == Game && release.Verifier.Kind == ServiceKind.Archive,
                "A prepared entry refusal requires its real Game owner and Archive writer release.");
        else ContractValue.Require(PreparationRelease is null,
            "A refusal before asset ownership cannot claim a released writer.");
        if (Reason == GameZoneAuthorizationFailure.MapReservationOwnerReleased)
        {
            ContractValue.Require(MapReservationRejection is not null, "Map refusal requires its actual negative reservation receipt.");
            MapReservationRejection!.Validate(MapReservationRejection.Map, PreparationRelease!.Owner, original,
                MapReservationRejection.FixedSeedHash);
        }
        else ContractValue.Require(MapReservationRejection is null, "An unrequested Map reservation cannot carry actor refusal evidence.");
    }
}
public sealed record MapRouteAdmission
{
    public MapRouteBinding Binding { get; }
    public CommonCompletionProof Completion { get; }
    public long AcceptedReceiveSequence { get; }
    public MapRouteAdmission(MapRouteBinding binding, CommonCompletionProof completion, long acceptedReceiveSequence)
    {
        ArgumentNullException.ThrowIfNull(binding); binding.RequireCompletion(completion, true);
        ContractValue.Require(acceptedReceiveSequence == 1, "A Zone admission consumes only its original first authorization frame.");
        Binding = binding; Completion = completion; AcceptedReceiveSequence = acceptedReceiveSequence;
    }
}
public sealed record GameZoneEntryResolution(GatewayConnectionIdentity Connection, MapRouteAdmission? Admission,
    bool RejectedBeforeExecution, int UnresolvedOperations)
{
    public CommonRejectedOwnerRelease? RejectedOwnerRelease { get; init; }
    public GameZoneEntryEarlyRejection? EarlyRejection { get; init; }
    public void Validate(ServiceInstanceIdentity expectedGame, GatewayConnectionIdentity expectedConnection, Guid original)
    {
        Connection.Validate(); ContractValue.Guid(original);
        ContractValue.Require(Connection == expectedConnection && UnresolvedOperations >= 0
            && !(Admission is not null && RejectedBeforeExecution)
            && !(EarlyRejection is not null && RejectedOwnerRelease is not null),
            "Zone entry resolution changed its original connection or mixed incompatible outcomes.", ServiceContractError.IdentityConflict);
        if (Admission is not null)
            ContractValue.Require(UnresolvedOperations == 0 && EarlyRejection is null && RejectedOwnerRelease is null,
                "A completed entry cannot also carry a negative receipt or unresolved work.");
        if (EarlyRejection is not null)
        {
            EarlyRejection.Validate(expectedGame, expectedConnection, original);
            ContractValue.Require(Admission is null && RejectedBeforeExecution && UnresolvedOperations == 0,
                "An early entry refusal cannot carry an admitted actor or unresolved work.");
        }
        if (RejectedOwnerRelease is not null)
            ContractValue.Require(Admission is null && RejectedBeforeExecution && UnresolvedOperations == 0,
                "A jointly rejected entry cannot carry an admitted actor or unresolved work.");
        if (RejectedBeforeExecution)
            ContractValue.Require(UnresolvedOperations == 0 && (EarlyRejection is not null || RejectedOwnerRelease is not null),
                "A certain entry refusal requires its real early refusal or actual rejected-owner closure.");
    }
}
public sealed record MapRouteOpenRequest(MapRouteAdmission Admission);
public sealed record MapRouteAccepted(MapRouteBinding Binding, long AcceptedReceiveSequence, bool Admitted = true);
public sealed record MapRouteInputRequest(MapRouteBinding Binding, long ReceiveSequence, byte[] Plaintext);
public sealed record MapRouteResolveInputRequest(MapRouteBinding Binding, long ReceiveSequence, Guid OriginalInputRequestId);
public sealed record MapRouteInputResolution(MapRouteBinding Binding, long ReceiveSequence, bool Accepted,
    bool RejectedBeforeExecution, long AcceptedReceiveSequence, bool Finalized, int UnresolvedOperations);
public sealed record MapRouteCloseRequest(MapRouteBinding Binding, long LastReceiveSequence, bool PeerClosed);
public sealed record MapRouteClosed(MapRouteBinding Binding, long AcceptedReceiveSequence, bool Finalized,
    int UnresolvedOperations, CommonCompletionProof? RetirementCompletion);

// Zone has one publication producer: Map. Game asset completion values first
// install through Map's common-result entrance, never race a second RC4 writer.
public sealed record MapRouteOutputRequest(MapRouteBinding Binding, long SendSequence, long RequiredInputPrefix,
    byte[][] PlaintextFrames, bool RequireWritten, CommonCompletionProof? Completion = null);
public sealed record MapRouteOutputResult(MapRouteBinding Binding, long SendSequence, bool Admitted, bool Written);
public sealed record MapRouteFlushRequest(MapRouteBinding Binding, long LastSendSequence);
public sealed record MapRouteFlushResult(MapRouteBinding Binding, long LastSendSequence, bool Written);
public sealed record MapRouteAbortRequest(MapRouteBinding Binding, string Diagnostic);
