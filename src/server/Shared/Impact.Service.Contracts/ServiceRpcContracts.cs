namespace Impact.Service.Contracts;

// Closed service operations; no arbitrary method name, SQL or callback travels
// on this wire. The authenticated handler must additionally enforce its role.
public enum ServiceRpcOperation
{
    GameConfigurationRead = 92,
    MapManagement = 93,
    LoginRegister = 1, LoginAuthenticate = 2, LoginConsumeLauncher = 3,
    LoginIssueWorld = 4, LoginConsumeWorld = 5, ArchiveAccountOperation = 6, LoginConnectionClosed = 7,
    CompatibilityOpen = 20, CompatibilityInput = 21, CompatibilityClose = 22, CompatibilityResolveInput = 23,
    GatewayOutput = 30, GatewayFlush = 31, GatewayAbort = 32,
    BusinessHealth = 40,
    GameZoneEntry = 50, GameZoneEntryResolve = 51,
    MapRouteOpen = 52, MapRouteInput = 53, MapRouteResolveInput = 54, MapRouteClose = 55,
    MapRouteOutput = 60, MapRouteFlush = 61, MapRouteAbort = 62,
    CommonPrepare = 70, CommonDecision = 71, CommonFinalize = 72, CommonConfirmCompletion = 73,
    CommonResolve = 74, CommonCapture = 75, CommonRetire = 76, CommonResolveRetirement = 77,
    CommonConfirmSavedPrefix = 78, CommonConfirmFence = 79,
    GameNaturalEvent = 80, GameAssetCost = 81, MapActorReserve = 82,
    MapRetirementCapture = 83, MapRetirementConfirm = 84, CommonRelease = 85,
    CommonRejectedOwnerRelease = 86, GameZoneBusiness = 87, GameZoneBusinessResolve = 88,
    MapBusinessPublication = 89, MapBusinessPresence = 90, MapGameLocalCompletion = 91
}

public enum ClientEndpoint { Login = 1, World = 2, Zone = 3 }

public sealed record GatewayConnectionIdentity(ServiceInstanceIdentity Gateway, long ConnectionId,
    Guid ConnectionGeneration, ClientEndpoint Endpoint)
{
    public void Validate()
    {
        Gateway.Validate();
        ContractValue.Require(Gateway.Kind == ServiceKind.Gateway && ConnectionId > 0,
            "Only a real Gateway may own a client connection.");
        ContractValue.Guid(ConnectionGeneration); ContractValue.Enum(Endpoint);
    }
}

public sealed record CompatibilityOpenRequest(GatewayConnectionIdentity Connection);
public sealed record CompatibilityInputRequest(GatewayConnectionIdentity Connection, long ReceiveSequence, byte[] Plaintext);
public sealed record CompatibilityCloseRequest(GatewayConnectionIdentity Connection, long LastReceiveSequence, bool PeerClosed);
public sealed record CompatibilityAccepted(GatewayConnectionIdentity Connection, long AcceptedReceiveSequence, bool Admitted = true);
public sealed record CompatibilityClosed(GatewayConnectionIdentity Connection, bool Finalized, int UnresolvedOperations);
public sealed record CompatibilityResolveInputRequest(GatewayConnectionIdentity Connection, long ReceiveSequence, Guid OriginalInputRequestId);
public sealed record CompatibilityInputResolution(GatewayConnectionIdentity Connection, long ReceiveSequence, bool Accepted,
    bool RejectedBeforeExecution, long AcceptedReceiveSequence, bool Finalized, int UnresolvedOperations);
public enum ServiceRpcRequestState { NotRetained = 1, Pending = 2, Completed = 3, Consumed = 4 }
public sealed record ServiceRpcRequestObservation(Guid RequestId, ServiceRpcOperation Operation,
    ServiceRpcRequestState State, string? CallHash);
public sealed record GatewayOutputRequest(GatewayConnectionIdentity Connection, long SendSequence, byte[][] PlaintextFrames, bool RequireWritten);
public sealed record GatewayOutputResult(GatewayConnectionIdentity Connection, long SendSequence, bool Admitted, bool Written);
public sealed record GatewayFlushRequest(GatewayConnectionIdentity Connection, long LastSendSequence);
public sealed record GatewayFlushResult(GatewayConnectionIdentity Connection, long LastSendSequence, bool Written);
public sealed record GatewayAbortRequest(GatewayConnectionIdentity Connection, string Diagnostic);
public sealed record ServiceBusinessHealthRequest;
public sealed record ServiceBusinessHealthResult(ServiceInstanceIdentity Identity, bool AdmitsNewWork, string Diagnostic);
