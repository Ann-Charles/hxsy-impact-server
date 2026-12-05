using System.Net;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

public interface IServiceControlApplication
{
    ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
        => throw new ServiceControlException("This role has no operator business capability.");
    ServiceHealthSnapshot GetHealth();
    ValueTask<ServiceDrainStatus> BeginDrainAsync(ServiceDrainIdentity drain, CancellationToken applicationLifetime);
    ServiceDrainStatus ResolveDrain(Guid operationId);
    ValueTask<ServiceDrainStatus> QuiesceAsync(Guid operationId, CancellationToken applicationLifetime);
    void OnQuiesceReplyWritten(ServiceDrainIdentity drain);
}

public sealed record ServiceControlServerOptions
{
    public required ServiceInstanceIdentity Identity { get; init; }
    public required IPAddress Address { get; init; }
    public required int Port { get; init; }
    public required Guid ManagementPrincipalId { get; init; }
    public required byte[] AuthenticationKey { get; init; }
    public required string BuildHash { get; init; }
    public ServiceControlPermissions AllowedOperations { get; init; } = ServiceControlPermissions.All;
    public int MaximumConnections { get; init; } = 16;
    public int MaximumFrameBytes { get; init; } = 64 * 1024;
    public int MaximumRetainedRequests { get; init; } = 256;
    public long MaximumRetainedBytes { get; init; } = 16L * 1024 * 1024;
    public int HandshakeTimeoutMilliseconds { get; init; } = 5000;
    public int WriteTimeoutMilliseconds { get; init; } = 10000;
    public int OperationWaitTimeoutMilliseconds { get; init; } = 5000;
    public int IdleTimeoutMilliseconds { get; init; } = 60000;
}

public sealed record ServiceControlClientOptions
{
    public required string Host { get; init; }
    public required int Port { get; init; }
    public required Guid ManagementPrincipalId { get; init; }
    public required byte[] AuthenticationKey { get; init; }
    public required ServiceKind ExpectedKind { get; init; }
    public required Guid ExpectedDeploymentId { get; init; }
    public Guid? ExpectedInstanceId { get; init; }
    public Guid ClientInstanceId { get; init; } = Guid.NewGuid();
    public int MaximumFrameBytes { get; init; } = 64 * 1024;
    public int ConnectTimeoutMilliseconds { get; init; } = 5000;
    public int RequestTimeoutMilliseconds { get; init; } = 15000;
    public int MaximumPendingRequests { get; init; } = 16;
    public int MaximumRetainedRequests { get; init; } = 128;
}

public sealed class ServiceControlException(string message, Exception? inner = null) : IOException(message, inner);
