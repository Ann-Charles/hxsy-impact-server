using System.Text.Json.Serialization;

namespace Impact.Service.Contracts;

public enum ServiceControlPrincipalKind { Management = 1 }
public enum ServiceControlOperation { Health = 1, BeginDrain = 2, ResolveDrain = 3, Quiesce = 4, Management = 5 }
[Flags]
public enum ServiceControlPermissions { Health = 1, BeginDrain = 2, ResolveDrain = 4, Quiesce = 8, Management = 16, All = 31 }
public enum ServiceDrainPhase { Running = 1, Draining = 2, Drained = 3, Quiesced = 4, RecoveryRequired = 5, Unknown = 6, Rejected = 7 }

// Operators are an independent management principal, never a fabricated Game,
// Gateway or Archive service instance. The pair key authenticates this identity.
public readonly record struct ServiceControlPrincipalIdentity
{
    public ServiceControlPrincipalKind Kind { get; }
    public Guid PrincipalId { get; }
    public Guid InstanceId { get; }
    [JsonConstructor]
    public ServiceControlPrincipalIdentity(ServiceControlPrincipalKind kind, Guid principalId, Guid instanceId)
    { Kind = kind; PrincipalId = principalId; InstanceId = instanceId; Validate(); }
    public void Validate() { ContractValue.Enum(Kind); ContractValue.Guid(PrincipalId); ContractValue.Guid(InstanceId); }
}

// This is the original admitted drain root. A restarted authorized manager may
// resolve it, but must retain the old requester/request/hash and target instance.
public sealed record ServiceDrainIdentity
{
    public Guid OperationId { get; }
    public Guid BeginRequestId { get; }
    public ServiceControlPrincipalIdentity Requester { get; }
    public ServiceInstanceIdentity Target { get; }
    public string BeginRequestHash { get; }
    public ServiceDrainIdentity(Guid operationId, Guid beginRequestId, ServiceControlPrincipalIdentity requester,
        ServiceInstanceIdentity target, string beginRequestHash)
    {
        ContractValue.Guid(operationId); ContractValue.Guid(beginRequestId); requester.Validate(); target.Validate();
        ContractValue.Sha256(beginRequestHash);
        OperationId = operationId; BeginRequestId = beginRequestId; Requester = requester; Target = target; BeginRequestHash = beginRequestHash;
    }
}

// Construction validates the declaration; only the trusted application's actual
// accepted-prefix/unknown-result observations may produce Drained/Quiesced.
public sealed record ServiceDrainStatus
{
    public Guid OperationId { get; }
    public ServiceInstanceIdentity Target { get; }
    public ServiceDrainPhase Phase { get; }
    public ServiceDrainIdentity? Drain { get; }
    public int PendingOperations { get; }
    public int UnresolvedOperations { get; }
    public string Diagnostic { get; }
    public ServiceDrainStatus(Guid operationId, ServiceInstanceIdentity target, ServiceDrainPhase phase,
        ServiceDrainIdentity? drain, int pendingOperations, int unresolvedOperations, string diagnostic)
    {
        ContractValue.Guid(operationId); target.Validate(); ContractValue.Enum(phase);
        ContractValue.Require(pendingOperations >= 0 && unresolvedOperations >= 0, "Drain observations cannot contain negative work counts.");
        ContractValue.Text(diagnostic, 2048);
        ContractValue.Require(drain is null || (drain.OperationId == operationId && drain.Target == target),
            "Drain status must retain its exact original operation and target instance.", ServiceContractError.IdentityConflict);
        if (phase is ServiceDrainPhase.Draining or ServiceDrainPhase.Drained or ServiceDrainPhase.Quiesced)
            ContractValue.Require(drain is not null, "An accepted drain status requires its original admitted request root.");
        if (phase is ServiceDrainPhase.Drained or ServiceDrainPhase.Quiesced)
            ContractValue.Require(pendingOperations == 0 && unresolvedOperations == 0, "Drained/Quiesced cannot conceal pending or unknown accepted work.");
        OperationId = operationId; Target = target; Phase = phase; Drain = drain;
        PendingOperations = pendingOperations; UnresolvedOperations = unresolvedOperations; Diagnostic = diagnostic;
    }
}
