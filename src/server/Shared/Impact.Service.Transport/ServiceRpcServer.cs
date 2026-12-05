using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Impact.Service.Transport;

public sealed class ServiceRpcServer : IAsyncDisposable
{
    private readonly ServiceRpcServerOptions options;
    private readonly IServiceRpcHandler handler;
    private readonly ServiceRpcLedger ledger;
    private readonly byte[] key;
    private readonly TcpListener listener;
    private readonly CancellationTokenSource acceptingStopped = new();
    private readonly ConcurrentDictionary<long, Task> sessions = new();
    private readonly ConcurrentDictionary<long, ServiceRpcPeer> peers = new();
    private readonly object gate = new();
    private Task? accepting;
    private Task? stopping;
    private long nextSession;
    private bool started;
    private int resourcesRetired;
    public int PendingRequests => ledger.Pending;
    public long RetainedBytes => ledger.RetainedBytes;
    public long OldestAgeMilliseconds => ledger.OldestAgeMilliseconds;
    public int RetainedRequests => ledger.RetainedRequests;
    public bool AdmitsNewWork => IsListening && ledger.AdmitsNewWork;
    public bool IsListening => started && accepting?.IsCompleted == false && !acceptingStopped.IsCancellationRequested;
    public bool ResourcesRetired => Volatile.Read(ref resourcesRetired) != 0;
    public Task Completion => stopping ?? accepting ?? Task.CompletedTask;
    public ServiceRpcServer(ServiceRpcServerOptions options, IServiceRpcHandler handler)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(handler); options.Identity.Validate(); ServiceControlWire.Sha256(options.BuildHash);
        ServiceRpcWire.Require(IPAddress.IsLoopback(options.Address) && options.Port is > 0 and <= 65535
            && options.MaximumConnections is > 0 and <= 256 && options.MaximumPendingRequests is > 0 and <= 4096
            && options.MaximumRetainedBytes is >= 65536 and <= 512L * 1024 * 1024
            && options.HandshakeTimeoutMilliseconds is > 0 and <= 60000 && options.WriteTimeoutMilliseconds is > 0 and <= 60000
            && options.AllowedPeers.Count is > 0 and <= 64 && options.AllowedPeers.All(value => Enum.IsDefined(value.Kind) && value.DeploymentId != Guid.Empty),
            "Service RPC server options or real service ACL are invalid.");
        _ = ServiceRpcWire.Limits(options.MaximumFrameBytes); TransportMessageAuthentication.ValidateKey(options.Key);
        foreach (var authorization in options.AllowedPeers)
        {
            ServiceRpcWire.Require(authorization.InstanceId != Guid.Empty, "Service RPC ACL runtime cannot be empty.");
            if (authorization.BuildHash is not null) ServiceControlWire.Sha256(authorization.BuildHash);
        }
        this.options = options; this.handler = handler; ledger = new(options.MaximumPendingRequests, options.MaximumRetainedBytes);
        listener = new(options.Address, options.Port); key = options.Key.ToArray();
    }
    public Task StartAsync(CancellationToken startupToken = default)
    {
        startupToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            ServiceRpcWire.Require(!started && stopping is null, "Service RPC listener already started or stopped.");
            listener.Start(options.MaximumConnections); started = true; accepting = AcceptAsync();
        }
        return Task.CompletedTask;
    }
    private async Task AcceptAsync()
    {
        while (!acceptingStopped.IsCancellationRequested)
        {
            TcpClient socket;
            try { socket = await listener.AcceptTcpClientAsync(acceptingStopped.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (acceptingStopped.IsCancellationRequested) { return; }
            catch (SocketException) when (acceptingStopped.IsCancellationRequested) { return; }
            catch (ObjectDisposedException) when (acceptingStopped.IsCancellationRequested) { return; }
            if (sessions.Count >= options.MaximumConnections || socket.Client.RemoteEndPoint is not IPEndPoint endpoint || !IPAddress.IsLoopback(endpoint.Address))
            { socket.Dispose(); continue; }
            socket.NoDelay = true; var id = Interlocked.Increment(ref nextSession);
            var session = ServeAsync(id, socket); sessions[id] = session;
            _ = session.ContinueWith(_ => sessions.TryRemove(id, out var ignored), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
    private async Task ServeAsync(long id, TcpClient socket)
    {
        ServiceRpcPeer? peer = null;
        try
        {
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(acceptingStopped.Token);
            handshake.CancelAfter(options.HandshakeTimeoutMilliseconds);
            var limits = ServiceRpcWire.Limits(options.MaximumFrameBytes);
            var packet = await ServiceRpcWire.ReadAsync(socket.GetStream(), limits, handshake.Token).ConfigureAwait(false);
            ServiceRpcWire.Require(packet.Kind == RpcWireKind.Hello, "Service RPC connection must begin with Hello.");
            var hello = ServiceRpcWire.Decode<RpcHello>(packet.Payload, limits); ServiceRpcWire.ValidateHello(hello);
            ServiceRpcWire.Require(hello.ExpectedKind == options.Identity.Kind && hello.ExpectedDeploymentId == options.Identity.DeploymentId
                && (!hello.ExpectedInstanceId.HasValue || hello.ExpectedInstanceId == options.Identity.InstanceId)
                && options.AllowedPeers.Any(value => value.Kind == hello.Source.Kind && value.DeploymentId == hello.Source.DeploymentId
                    && (!value.InstanceId.HasValue || value.InstanceId == hello.Source.InstanceId)
                    && (value.BuildHash is null || value.BuildHash == hello.SourceBuildHash)),
                "Service RPC peer or target role/deployment/runtime is unauthorized.");
            limits = ServiceRpcWire.Limits(Math.Min(limits.MaximumFrameBytes, hello.MaximumFrameBytes));
            var challenge = new RpcChallenge(ServiceRpcWire.Version, options.Identity, options.BuildHash, TransportMessageAuthentication.CreateNonce(), limits.MaximumFrameBytes);
            await ServiceRpcWire.WriteAsync(socket.GetStream(), RpcWireKind.Challenge, challenge, limits, handshake.Token).ConfigureAwait(false);
            var proofPacket = await ServiceRpcWire.ReadAsync(socket.GetStream(), limits, handshake.Token).ConfigureAwait(false);
            ServiceRpcWire.Require(proofPacket.Kind == RpcWireKind.Proof, "Service RPC peer must authenticate its current challenge.");
            var proof = ServiceRpcWire.Decode<RpcProof>(proofPacket.Payload, limits);
            ServiceRpcWire.Require(TransportMessageAuthentication.VerifyProof(ServiceRpcWire.AuthenticationContext(
                "impact.service.rpc.client-auth.v1", hello, challenge, limits), key, proof.Proof), "Service RPC peer proof failed.");
            var accepted = new RpcAccepted(options.Identity, TransportMessageAuthentication.CreateProof(ServiceRpcWire.AuthenticationContext(
                "impact.service.rpc.server-auth.v1", hello, challenge, limits), key));
            await ServiceRpcWire.WriteAsync(socket.GetStream(), RpcWireKind.Accepted, accepted, limits, handshake.Token).ConfigureAwait(false);
            peer = new(socket, hello.SessionId, ServiceRpcWire.Binding(hello, challenge, limits), options.Identity, hello.Source, options.BuildHash, hello.SourceBuildHash, key,
                limits, handler, ledger, options.MaximumPendingRequests, options.MaximumRetainedBytes, 30000, options.WriteTimeoutMilliseconds);
            peers[id] = peer; await peer.Completion.ConfigureAwait(false);
        }
        catch { /* Only this physical link failed. Ledger retains accepted roots. */ }
        finally { if (peer is not null) await peer.DisposeAsync().ConfigureAwait(false); socket.Dispose(); peers.TryRemove(id, out _); }
    }
    public void CloseAdmission() => ledger.CloseAdmission();
    public async Task DrainAsync(CancellationToken cancellationToken = default)
    {
        ledger.CloseAdmission();
        await Task.WhenAll(ledger.CaptureWork()).WaitAsync(cancellationToken).ConfigureAwait(false);
        foreach (var peer in peers.Values) await peer.FlushAcceptedRepliesAsync(cancellationToken).ConfigureAwait(false);
    }
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Task actual; lock (gate) actual = stopping ??= StopCoreAsync(); return actual.WaitAsync(cancellationToken);
    }
    private async Task StopCoreAsync()
    {
        await Task.Yield(); ledger.Seal(); acceptingStopped.Cancel(); listener.Stop();
        Exception? acceptFailure = null;
        if (accepting is not null) try { await accepting.ConfigureAwait(false); } catch (Exception error) { acceptFailure = error; }
        await Task.WhenAll(ledger.CaptureWork()).ConfigureAwait(false);
        Exception? outputFailure = null;
        foreach (var peer in peers.Values)
        {
            try { await peer.FlushAcceptedRepliesAsync().ConfigureAwait(false); } catch (Exception error) { outputFailure ??= error; }
            await peer.DisposeAsync().ConfigureAwait(false);
        }
        await Task.WhenAll(sessions.Values).ConfigureAwait(false); CryptographicOperations.ZeroMemory(key);
        Volatile.Write(ref resourcesRetired, 1);
        if (acceptFailure is not null) throw new ServiceRpcException("Service RPC listener failed before retirement.", true, acceptFailure);
        if (outputFailure is not null) throw new ServiceRpcException("Service RPC resources retired after an accepted reply failed to write.", true, outputFailure);
    }
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);
}
