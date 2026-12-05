using System.Net;
using System.Text.Json;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

public sealed record ServicePeerAuthorization(ServiceKind Kind, Guid DeploymentId, Guid? InstanceId = null, string? BuildHash = null);
public sealed record ServiceRpcServerOptions
{
    public required ServiceInstanceIdentity Identity { get; init; }
    public required string BuildHash { get; init; }
    public required IPAddress Address { get; init; }
    public required int Port { get; init; }
    public required byte[] Key { get; init; }
    public required IReadOnlyList<ServicePeerAuthorization> AllowedPeers { get; init; }
    public int MaximumConnections { get; init; } = 32;
    public int MaximumPendingRequests { get; init; } = 256;
    public long MaximumRetainedBytes { get; init; } = 64L * 1024 * 1024;
    public int MaximumFrameBytes { get; init; } = 4 * 1024 * 1024;
    public int HandshakeTimeoutMilliseconds { get; init; } = 5000;
    public int WriteTimeoutMilliseconds { get; init; } = 10000;
}
public sealed record ServiceRpcClientOptions
{
    public required ServiceInstanceIdentity Identity { get; init; }
    public required string BuildHash { get; init; }
    public required string Host { get; init; }
    public required int Port { get; init; }
    public required ServiceKind ExpectedKind { get; init; }
    public required Guid ExpectedDeploymentId { get; init; }
    public Guid? ExpectedInstanceId { get; init; }
    // Only durable Archive callers may reconnect to a new runtime under the
    // same explicit deployment. Domain receipt/root validation is still required.
    public bool AllowArchiveRuntimeRecovery { get; init; }
    public required byte[] Key { get; init; }
    public int MaximumPendingRequests { get; init; } = 256;
    public long MaximumRetainedBytes { get; init; } = 64L * 1024 * 1024;
    public int MaximumFrameBytes { get; init; } = 4 * 1024 * 1024;
    public int ConnectTimeoutMilliseconds { get; init; } = 5000;
    public int RequestTimeoutMilliseconds { get; init; } = 30000;
    public int WriteTimeoutMilliseconds { get; init; } = 10000;
}
public interface IServiceRpcHandler
{
    // Source/Target are authenticated transport facts, never caller payload
    // authority. Accepted work survives a disconnected caller's observation.
    ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime);
}
public sealed class ServiceRpcRequestContext
{
    private readonly ServiceRpcPeer peer;
    internal ServiceRpcRequestContext(ServiceRpcPeer peer) { this.peer = peer; }
    public ServiceInstanceIdentity Source => peer.Remote;
    public ServiceInstanceIdentity Target => peer.Local;
    public string SourceBuildHash => peer.RemoteBuildHash;
    public string TargetBuildHash => peer.LocalBuildHash;
    public bool IsConnected => peer.IsConnected;
    public Task<ServiceRpcRequestObservation> WaitForRequestAsync(Guid originalRequestId, ServiceRpcOperation expectedOperation,
        CancellationToken cancellationToken = default) => peer.WaitForRequestAsync(originalRequestId, expectedOperation, cancellationToken);
    public Task<TResponse> InvokeAsync<TRequest, TResponse>(ServiceRpcOperation operation, Guid requestId,
        TRequest arguments, CancellationToken cancellationToken = default)
        => peer.InvokeAsync<TRequest, TResponse>(operation, requestId, arguments, cancellationToken);
}
public sealed class ServiceRpcException(string message, bool mayHaveExecuted = false, Exception? inner = null)
    : IOException(message, inner)
{ public bool MayHaveExecuted { get; } = mayHaveExecuted; }
