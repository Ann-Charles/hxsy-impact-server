using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

public sealed class ServiceRpcClient : IAsyncDisposable
{
    private readonly ServiceRpcClientOptions options;
    private readonly IServiceRpcHandler? incomingHandler;
    private readonly ServiceRpcLedger ledger;
    private readonly SemaphoreSlim connecting = new(1);
    private readonly byte[] key;
    private readonly IPAddress address;
    private ServiceRpcPeer? peer;
    private bool disposed;
    private int resourcesRetired;
    public ServiceInstanceIdentity? TargetIdentity { get; private set; }
    public bool IsConnected => peer?.IsConnected == true;
    public Guid? ConnectionGeneration => peer?.SessionId;
    public bool ResourcesRetired => Volatile.Read(ref resourcesRetired) != 0;
    // Bounded diagnostic evidence, never a transport/business confirmation.
    public Exception? LastRetiredTransportFailure { get; private set; }
    public ServiceRpcClient(ServiceRpcClientOptions options, IServiceRpcHandler? incomingHandler = null)
    {
        ArgumentNullException.ThrowIfNull(options); options.Identity.Validate(); ServiceControlWire.Sha256(options.BuildHash);
        ServiceRpcWire.Require(IPAddress.TryParse(options.Host, out var parsed) && IPAddress.IsLoopback(parsed)
            && options.Port is > 0 and <= 65535 && Enum.IsDefined(options.ExpectedKind) && options.ExpectedDeploymentId != Guid.Empty
            && options.ExpectedInstanceId != Guid.Empty && options.MaximumPendingRequests is > 0 and <= 4096
            && options.MaximumRetainedBytes is >= 65536 and <= 512L * 1024 * 1024
            && options.ConnectTimeoutMilliseconds is > 0 and <= 60000 && options.RequestTimeoutMilliseconds is > 0 and <= 300000
            && options.WriteTimeoutMilliseconds is > 0 and <= 60000, "Service RPC client options are invalid.");
        _ = ServiceRpcWire.Limits(options.MaximumFrameBytes); TransportMessageAuthentication.ValidateKey(options.Key);
        ServiceRpcWire.Require(!options.AllowArchiveRuntimeRecovery || options.ExpectedKind == ServiceKind.Archive && options.ExpectedInstanceId is null,
            "Cross-runtime reconnection is restricted to explicit same-deployment durable Archive recovery.");
        this.options = options; this.incomingHandler = incomingHandler; address = parsed!;
        ledger = new(options.MaximumPendingRequests, options.MaximumRetainedBytes); key = options.Key.ToArray();
    }
    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        await connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (peer?.IsConnected == true) return;
            if (peer is { } previous)
            {
                Exception? cleanupFailure = null;
                try { await previous.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { cleanupFailure = error; }
                if (!previous.CanReconnectAfterRetirement(cleanupFailure))
                {
                    if (cleanupFailure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
                    throw new ServiceRpcException("The previous RPC link is not physically retired or failed protocol validation; retain its original roots.",
                        true, previous.RetirementDiagnostic);
                }
                LastRetiredTransportFailure = cleanupFailure ?? previous.RetirementDiagnostic;
                peer = null;
            }
            var socket = new TcpClient(address.AddressFamily) { NoDelay = true };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.ConnectTimeoutMilliseconds);
            var limits = ServiceRpcWire.Limits(options.MaximumFrameBytes);
            try
            {
                await socket.ConnectAsync(address, options.Port, timeout.Token).ConfigureAwait(false);
                var hello = new RpcHello(ServiceRpcWire.Version, options.Identity, options.BuildHash, options.ExpectedKind,
                    options.ExpectedDeploymentId, options.AllowArchiveRuntimeRecovery ? null : TargetIdentity?.InstanceId ?? options.ExpectedInstanceId,
                    Guid.NewGuid(), TransportMessageAuthentication.CreateNonce(), limits.MaximumFrameBytes);
                await ServiceRpcWire.WriteAsync(socket.GetStream(), RpcWireKind.Hello, hello, limits, timeout.Token).ConfigureAwait(false);
                var challengePacket = await ServiceRpcWire.ReadAsync(socket.GetStream(), limits, timeout.Token).ConfigureAwait(false);
                ServiceRpcWire.Require(challengePacket.Kind == RpcWireKind.Challenge, "Service RPC server did not send its challenge.");
                var challenge = ServiceRpcWire.Decode<RpcChallenge>(challengePacket.Payload, limits);
                challenge.Target.Validate(); ServiceControlWire.Sha256(challenge.TargetBuildHash); ServiceControlWire.Nonce(challenge.Nonce);
                ServiceRpcWire.Require(challenge.Version == ServiceRpcWire.Version && challenge.Target.Kind == hello.ExpectedKind
                    && challenge.Target.DeploymentId == hello.ExpectedDeploymentId
                    && (!hello.ExpectedInstanceId.HasValue || hello.ExpectedInstanceId == challenge.Target.InstanceId),
                    "Service RPC target changed role, deployment or actual runtime.");
                limits = ServiceRpcWire.Limits(Math.Min(limits.MaximumFrameBytes, challenge.MaximumFrameBytes));
                var proof = new RpcProof(TransportMessageAuthentication.CreateProof(ServiceRpcWire.AuthenticationContext(
                    "impact.service.rpc.client-auth.v1", hello, challenge, limits), key));
                await ServiceRpcWire.WriteAsync(socket.GetStream(), RpcWireKind.Proof, proof, limits, timeout.Token).ConfigureAwait(false);
                var acceptedPacket = await ServiceRpcWire.ReadAsync(socket.GetStream(), limits, timeout.Token).ConfigureAwait(false);
                ServiceRpcWire.Require(acceptedPacket.Kind == RpcWireKind.Accepted, "Service RPC authentication did not complete.");
                var accepted = ServiceRpcWire.Decode<RpcAccepted>(acceptedPacket.Payload, limits);
                ServiceRpcWire.Require(accepted.Target == challenge.Target && TransportMessageAuthentication.VerifyProof(
                    ServiceRpcWire.AuthenticationContext("impact.service.rpc.server-auth.v1", hello, challenge, limits), key, accepted.Proof),
                    "Service RPC server authentication failed.");
                TargetIdentity = accepted.Target;
                peer = new(socket, hello.SessionId, ServiceRpcWire.Binding(hello, challenge, limits), options.Identity,
                    accepted.Target, options.BuildHash, challenge.TargetBuildHash, key, limits, incomingHandler, ledger, options.MaximumPendingRequests, options.MaximumRetainedBytes,
                    options.RequestTimeoutMilliseconds, options.WriteTimeoutMilliseconds);
            }
            catch { socket.Dispose(); throw; }
        }
        finally { connecting.Release(); }
    }
    public async Task<TResponse> InvokeAsync<TRequest, TResponse>(ServiceRpcOperation operation, Guid requestId,
        TRequest arguments, CancellationToken cancellationToken = default)
    {
        await ConnectAsync(cancellationToken).ConfigureAwait(false);
        return await peer!.InvokeAsync<TRequest, TResponse>(operation, requestId, arguments, cancellationToken).ConfigureAwait(false);
    }
    public async ValueTask DisposeAsync()
    {
        await connecting.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            disposed = true; ledger.Seal();
            await Task.WhenAll(ledger.CaptureWork()).ConfigureAwait(false);
            Exception? outputFailure = null;
            if (peer is not null)
            {
                try { await peer.FlushAcceptedRepliesAsync().ConfigureAwait(false); }
                catch (Exception error) { outputFailure = error; }
                finally { await peer.DisposeAsync().ConfigureAwait(false); }
            }
            CryptographicOperations.ZeroMemory(key);
            Volatile.Write(ref resourcesRetired, 1);
            if (outputFailure is not null) throw new ServiceRpcException("Service RPC client retired after an accepted reply prefix failed to write.", true, outputFailure);
        }
        finally { connecting.Release(); }
    }
}
