namespace Impact.Service.Contracts;

public enum ServiceHealthState { Alive = 1, Ready = 2, Degraded = 3, Draining = 4, RecoveryRequired = 5 }
public enum ServiceCapability
{
    Authentication = 1, CharacterLifecycle = 2, CharacterAssets = 3, SceneRuntime = 4,
    ConnectionRouting = 5, ReliablePublication = 6, Persistence = 7, CommonOperations = 8,
    ReceiptResolution = 9
}

public sealed record ServiceDependencyHealth(ServiceInstanceIdentity Service, ServiceHealthState State)
{
    public void Validate() { Service.Validate(); ContractValue.Enum(State); }
}

public sealed record ServiceQueueHealth
{
    public long RetainedBytes { get; }
    public long MaximumRetainedBytes { get; }
    public int Pending { get; }
    public int MaximumPending { get; }
    public long OldestAgeMilliseconds { get; }
    public int UnresolvedOperations { get; }
    public ServiceQueueHealth(long retainedBytes, long maximumRetainedBytes, int pending, int maximumPending,
        long oldestAgeMilliseconds, int unresolvedOperations)
    {
        ContractValue.Require(maximumRetainedBytes > 0 && retainedBytes >= 0
            && maximumPending > 0 && pending >= 0
            && oldestAgeMilliseconds >= 0 && unresolvedOperations >= 0,
            "Health must report bounded queue/byte observations without negative ages or unknown-operation counts.");
        RetainedBytes = retainedBytes; MaximumRetainedBytes = maximumRetainedBytes; Pending = pending;
        MaximumPending = maximumPending; OldestAgeMilliseconds = oldestAgeMilliseconds; UnresolvedOperations = unresolvedOperations;
    }
    public bool IsOverBudget() => RetainedBytes > MaximumRetainedBytes || Pending > MaximumPending;
}

// Ready capabilities are explicit; having a PID, or an Alive dependency, is not
// a claim that login/gameplay/storage is ready. This object performs no probe.
public sealed record ServiceHealthSnapshot
{
    public ServiceInstanceIdentity Identity { get; }
    public string BuildHash { get; }
    public int ContractVersion { get; }
    public string? CatalogHash { get; }
    public int SchemaRevision { get; }
    public ServiceHealthState State { get; }
    public string Reason { get; }
    public bool AdmitsNewWork { get; }
    public IReadOnlyList<ServiceCapability> ReadyCapabilities { get; }
    public IReadOnlyList<ServiceDependencyHealth> Dependencies { get; }
    public ServiceQueueHealth Queue { get; }

    public ServiceHealthSnapshot(ServiceInstanceIdentity identity, string buildHash, int contractVersion,
        string? catalogHash, int schemaRevision, ServiceHealthState state, string reason, bool admitsNewWork,
        IReadOnlyList<ServiceCapability> readyCapabilities, IReadOnlyList<ServiceDependencyHealth> dependencies,
        ServiceQueueHealth queue)
    {
        ArgumentNullException.ThrowIfNull(queue); identity.Validate(); ContractValue.Sha256(buildHash);
        if (catalogHash is not null) ContractValue.Sha256(catalogHash);
        ContractValue.Require(contractVersion == ServiceContractVersions.Current && schemaRevision >= 0, "Health contract/schema identity is invalid.");
        ContractValue.Enum(state); ContractValue.Text(reason, 2048);
        var capabilities = ContractValue.Freeze(readyCapabilities, 0, 32);
        foreach (var capability in capabilities) ContractValue.Enum(capability);
        ContractValue.Require(capabilities.Distinct().Count() == capabilities.Count, "Health capabilities must be unique.");
        foreach (var capability in capabilities)
            ContractValue.Require(Supports(identity.Kind, capability), "Health cannot claim another service's unique responsibility.");
        var peers = ContractValue.Freeze(dependencies, 0, 64);
        foreach (var peer in peers) peer.Validate();
        ContractValue.Require(peers.Select(peer => peer.Service).Distinct().Count() == peers.Count, "Health dependencies must be unique.");
        if (state is ServiceHealthState.Draining or ServiceHealthState.RecoveryRequired or ServiceHealthState.Alive)
            ContractValue.Require(!admitsNewWork, "Alive/draining/recovery-required cannot claim normal new-work admission.");
        if (state == ServiceHealthState.Ready)
            ContractValue.Require(admitsNewWork && capabilities.Count > 0, "Ready requires actual declared capabilities and admission.");
        if (admitsNewWork) ContractValue.Require(capabilities.Count > 0, "Admission must identify its ready capabilities, including in Degraded state.");
        if (admitsNewWork) ContractValue.Require(!queue.IsOverBudget(), "A service already beyond its queue budget cannot claim normal new-work admission.");
        if (capabilities.Contains(ServiceCapability.CharacterAssets) || capabilities.Contains(ServiceCapability.SceneRuntime))
            ContractValue.Require(catalogHash is not null, "Gameplay readiness requires its actual static catalog identity.");
        Identity = identity; BuildHash = buildHash; ContractVersion = contractVersion; CatalogHash = catalogHash;
        SchemaRevision = schemaRevision; State = state; Reason = reason; AdmitsNewWork = admitsNewWork;
        ReadyCapabilities = capabilities; Dependencies = peers; Queue = queue;
    }

    private static bool Supports(ServiceKind kind, ServiceCapability capability) => capability switch
    {
        ServiceCapability.Authentication => kind == ServiceKind.Login,
        ServiceCapability.CharacterLifecycle or ServiceCapability.CharacterAssets => kind == ServiceKind.Game,
        ServiceCapability.SceneRuntime => kind == ServiceKind.Map,
        ServiceCapability.ConnectionRouting or ServiceCapability.ReliablePublication => kind == ServiceKind.Gateway,
        ServiceCapability.Persistence => kind == ServiceKind.Archive,
        ServiceCapability.CommonOperations => kind is ServiceKind.Game or ServiceKind.Map,
        ServiceCapability.ReceiptResolution => kind is ServiceKind.Game or ServiceKind.Map or ServiceKind.Archive,
        _ => false
    };
}
