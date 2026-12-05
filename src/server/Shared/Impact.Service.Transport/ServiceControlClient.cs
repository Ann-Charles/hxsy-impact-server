using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

public sealed class ServiceControlClient : IAsyncDisposable
{
    private sealed class Connection(TcpClient socket, Guid session, string binding, ArchiveProtocolLimits limits)
    {
        public TcpClient Socket { get; } = socket;
        public Guid Session { get; } = session;
        public string Binding { get; } = binding;
        public ArchiveProtocolLimits Limits { get; } = limits;
        public FairTransportOutbox<ControlOutputFrame> Output { get; set; } = null!;
        public long Sent;
        public long Received;
    }
    private readonly ServiceControlClientOptions options;
    private readonly byte[] key;
    private readonly IPAddress address;
    private readonly ServiceControlPrincipalIdentity principal;
    private readonly SemaphoreSlim gate = new(1);
    private readonly Dictionary<(ServiceControlOperation, Guid), ControlRequest> retained = new();
    private Connection? connection;
    private int pending;
    private bool disposed;
    public ServiceInstanceIdentity? TargetIdentity { get; private set; }

    public ServiceControlClient(ServiceControlClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ServiceControlWire.Require(IPAddress.TryParse(options.Host, out var parsed) && IPAddress.IsLoopback(parsed), "Management control currently permits literal loopback addresses only.");
        address = parsed!; this.options = options;
        principal = new(ServiceControlPrincipalKind.Management, options.ManagementPrincipalId, options.ClientInstanceId);
        ServiceControlWire.Require(Enum.IsDefined(options.ExpectedKind) && options.ExpectedDeploymentId != Guid.Empty
            && options.ExpectedInstanceId != Guid.Empty && options.Port is > 0 and <= 65535
            && options.ConnectTimeoutMilliseconds is > 0 and <= 60000 && options.RequestTimeoutMilliseconds is > 0 and <= 300000
            && options.MaximumPendingRequests is > 0 and <= 128 && options.MaximumRetainedRequests is > 0 and <= 4096,
            "Management client options are invalid.");
        _ = ServiceControlWire.Limits(options.MaximumFrameBytes);
        TransportMessageAuthentication.ValidateKey(options.AuthenticationKey);
        key = options.AuthenticationKey.ToArray();
    }
    public async Task<ServiceManagementResult> ManageAsync(ServiceManagementRequest request, CancellationToken token = default)
    {
        var response = await InvokeAsync(ServiceControlOperation.Management, request.RequestId, token, request).ConfigureAwait(false);
        ServiceControlWire.Require(response.Management is not null && response.Health is null && response.Drain is null,
            "Operator response must retain its declared business result.");
        return response.Management!;
    }
    public async Task<ServiceHealthSnapshot> HealthAsync(CancellationToken cancellationToken = default)
    {
        var response = await InvokeAsync(ServiceControlOperation.Health, null, cancellationToken).ConfigureAwait(false);
        ServiceControlWire.Require(response.Health is not null && response.Drain is null && response.Health.Identity == TargetIdentity,
            "Health did not identify the exact authenticated target.");
        return response.Health!;
    }
    public Task<ServiceDrainStatus> BeginDrainAsync(Guid operationId, CancellationToken cancellationToken = default)
        => DrainAsync(ServiceControlOperation.BeginDrain, operationId, cancellationToken);
    public Task<ServiceDrainStatus> ResolveDrainAsync(Guid operationId, CancellationToken cancellationToken = default)
        => DrainAsync(ServiceControlOperation.ResolveDrain, operationId, cancellationToken);
    public Task<ServiceDrainStatus> QuiesceAsync(Guid operationId, CancellationToken cancellationToken = default)
        => DrainAsync(ServiceControlOperation.Quiesce, operationId, cancellationToken);
    private async Task<ServiceDrainStatus> DrainAsync(ServiceControlOperation operation, Guid operationId, CancellationToken token)
    {
        ServiceControlWire.Require(operationId != Guid.Empty, "Drain operation ID cannot be empty.");
        var response = await InvokeAsync(operation, operationId, token).ConfigureAwait(false);
        var status = response.Drain;
        ServiceControlWire.Require(response.Health is null && status is not null && status.OperationId == operationId && status.Target == TargetIdentity,
            "Drain observation changed its original operation or authenticated target.");
        if (status!.Drain is { } root)
            ServiceControlWire.Require(root.Requester.PrincipalId == principal.PrincipalId && root.Requester.Kind == principal.Kind,
                "The returned drain root belongs to another management principal.");
        return status;
    }
    private async Task<ControlResponse> InvokeAsync(ServiceControlOperation operation, Guid? operationId, CancellationToken cancellationToken,
        ServiceManagementRequest? management = null)
    {
        if (Interlocked.Increment(ref pending) > options.MaximumPendingRequests)
        { Interlocked.Decrement(ref pending); throw new ServiceControlException("Management client pending capacity is full."); }
        var entered = false;
        try
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false); entered = true;
            ObjectDisposedException.ThrowIf(disposed, this);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.RequestTimeoutMilliseconds);
            var active = await ConnectAsync(timeout.Token).ConfigureAwait(false);
            var target = TargetIdentity!.Value;
            ControlRequest request;
            if (operationId is { } id && operation is ServiceControlOperation.BeginDrain or ServiceControlOperation.Quiesce)
            {
                if (!retained.TryGetValue((operation, id), out request!))
                {
                    ServiceControlWire.Require(retained.Count < options.MaximumRetainedRequests, "Management client retained request capacity is full.");
                    retained.Add((operation, id), request = ServiceControlWire.Request(operation, id, principal, target));
                }
            }
            else request = ServiceControlWire.Request(operation, operationId, principal, target, management);
            var correlation = Guid.NewGuid();
            var payload = ArchiveJson.ToElement(request, active.Limits);
            if (!active.Output.TryEnqueue(new ControlOutputFrame(ControlWireKind.Request, correlation, payload,
                    ArchiveJson.Canonicalize(payload, active.Limits).Length + 2048), principal.PrincipalId.ToString("N")))
                throw new ServiceControlException("Management request output could not be admitted.");
            await active.Output.FlushAcceptedPrefixAsync(timeout.Token).ConfigureAwait(false);
            var packet = await ServiceControlWire.ReadAsync(active.Socket.GetStream(), active.Limits, timeout.Token).ConfigureAwait(false);
            var message = ServiceControlWire.Verify(packet, ControlWireKind.Response, active.Session,
                checked(++active.Received), principal, target, active.Binding, key, active.Limits);
            ServiceControlWire.Require(message.CorrelationId == correlation, "Management response correlation changed.");
            var result = ServiceControlWire.Value<ControlResponse>(message.Payload, active.Limits);
            ServiceControlWire.Require(result.RequestId == request.RequestId && result.CanonicalPayloadHash == request.CanonicalPayloadHash,
                "Management response replaced the original request or semantic hash.");
            if (result.Error is not null) throw new ServiceControlException(result.Error);
            return result;
        }
        catch
        {
            if (entered) await CloseConnectionAsync().ConfigureAwait(false);
            throw;
        }
        finally { if (entered) gate.Release(); Interlocked.Decrement(ref pending); }
    }
    private async Task<Connection> ConnectAsync(CancellationToken cancellationToken)
    {
        if (connection is { } existing) return existing;
        var socket = new TcpClient(address.AddressFamily) { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.ConnectTimeoutMilliseconds);
        var limits = ServiceControlWire.Limits(options.MaximumFrameBytes);
        try
        {
            await socket.ConnectAsync(address, options.Port, timeout.Token).ConfigureAwait(false);
            var session = Guid.NewGuid();
            var expectedInstance = TargetIdentity?.InstanceId ?? options.ExpectedInstanceId;
            var hello = new ControlHello(ServiceControlWire.Version, session, principal, options.ExpectedKind,
                options.ExpectedDeploymentId, expectedInstance, TransportMessageAuthentication.CreateNonce(), limits.MaximumFrameBytes);
            await ServiceControlWire.WriteAsync(socket.GetStream(), ControlWireKind.Hello, hello, limits, timeout.Token).ConfigureAwait(false);
            var challengePacket = await ServiceControlWire.ReadAsync(socket.GetStream(), limits, timeout.Token).ConfigureAwait(false);
            ServiceControlWire.Require(challengePacket.Kind == ControlWireKind.Challenge, "Management server did not send its challenge.");
            var challenge = ServiceControlWire.Value<ControlChallenge>(challengePacket.Payload, limits);
            challenge.Target.Validate(); ServiceControlWire.Nonce(challenge.ServerNonce); ServiceControlWire.Sha256(challenge.BuildHash);
            ServiceControlWire.Require(challenge.Version == ServiceControlWire.Version && challenge.Target.Kind == options.ExpectedKind
                && challenge.Target.DeploymentId == options.ExpectedDeploymentId
                && (!expectedInstance.HasValue || expectedInstance == challenge.Target.InstanceId)
                && challenge.ExpiresUtcMilliseconds > 0, "Management target identity or negotiated contract changed.");
            limits = ServiceControlWire.Limits(Math.Min(limits.MaximumFrameBytes, challenge.MaximumFrameBytes));
            var proof = new ControlProof(TransportMessageAuthentication.CreateProof(
                ServiceControlWire.AuthenticationContext("impact.service.control.client-auth.v1", hello, challenge, limits), key));
            await ServiceControlWire.WriteAsync(socket.GetStream(), ControlWireKind.Proof, proof, limits, timeout.Token).ConfigureAwait(false);
            var acceptedPacket = await ServiceControlWire.ReadAsync(socket.GetStream(), limits, timeout.Token).ConfigureAwait(false);
            ServiceControlWire.Require(acceptedPacket.Kind == ControlWireKind.Accepted, "Management peer did not complete authentication.");
            var accepted = ServiceControlWire.Value<ControlAccepted>(acceptedPacket.Payload, limits);
            ServiceControlWire.Require(accepted.Target == challenge.Target && accepted.MaximumFrameBytes == limits.MaximumFrameBytes
                && TransportMessageAuthentication.VerifyProof(ServiceControlWire.AuthenticationContext(
                    "impact.service.control.server-auth.v1", hello, challenge, limits, accepted), key, accepted.Proof),
                "Management server authentication failed.");
            TargetIdentity = accepted.Target;
            var active = new Connection(socket, session, ServiceControlWire.Binding(hello, challenge, limits), limits);
            active.Output = new(async (frame, token) =>
            {
                var signed = ServiceControlWire.Sign(frame.Kind, session, checked(++active.Sent), frame.Correlation,
                    principal, accepted.Target, frame.Payload, active.Binding, key, limits);
                await ServiceControlWire.WriteAsync(socket.GetStream(), frame.Kind, signed, limits, token).ConfigureAwait(false);
            }, _ => socket.Dispose(), 64, 4L * 1024 * 1024, Math.Min(options.RequestTimeoutMilliseconds, 60000));
            return connection = active;
        }
        catch { socket.Dispose(); throw; }
    }
    private async Task CloseConnectionAsync()
    {
        var previous = connection; connection = null;
        if (previous is null) return;
        previous.Socket.Dispose();
        await previous.Output.DisposeAsync().ConfigureAwait(false);
    }
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (disposed) return;
            disposed = true; await CloseConnectionAsync().ConfigureAwait(false); retained.Clear(); CryptographicOperations.ZeroMemory(key);
        }
        finally { gate.Release(); }
    }
}
