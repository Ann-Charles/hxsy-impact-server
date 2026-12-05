using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

public sealed class ServiceControlServer : IAsyncDisposable
{
    private sealed class Entry(ControlRequest request, ServiceDrainIdentity drain, bool quiesce)
    {
        public ControlRequest Request { get; } = request;
        public ServiceDrainIdentity Drain { get; } = drain;
        public bool Quiesce { get; } = quiesce;
        public TaskCompletionSource<ServiceDrainStatus> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private readonly ServiceControlServerOptions options;
    private readonly IServiceControlApplication application;
    private readonly byte[] key;
    private readonly ArchiveProtocolLimits limits;
    private readonly TcpListener listener;
    private readonly CancellationTokenSource acceptingStopped = new();
    private readonly object gate = new();
    private readonly Dictionary<Guid, Entry> begins = new();
    private readonly Dictionary<Guid, Entry> quiesces = new();
    private readonly Dictionary<Guid, ControlRequest> originalRequests = new();
    private readonly Dictionary<Guid, ControlRequest> observationWindow = new();
    private readonly Queue<Guid> observationOrder = new();
    private readonly HashSet<TaskCompletionSource> replies = new();
    private readonly ConcurrentDictionary<long, Session> connections = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? acceptLoop;
    private Task? acceptObserver;
    private Task? stopTask;
    private Exception? acceptFailure;
    private long nextConnection;
    private long retainedBytes;
    private bool started;
    private bool accepting = true;
    private int resourcesRetired;
    public Task Completion => completion.Task;
    // Transport-only retirement observation; a host must separately prove its
    // real application retirement. A faulted Completion is not this proof.
    public bool ResourcesRetired => Volatile.Read(ref resourcesRetired) != 0;

    public ServiceControlServer(ServiceControlServerOptions options, IServiceControlApplication application)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(application);
        options.Identity.Validate(); ServiceControlWire.Sha256(options.BuildHash);
        ServiceControlWire.Require(IPAddress.IsLoopback(options.Address) && options.Port is > 0 and <= 65535
            && options.ManagementPrincipalId != Guid.Empty && options.MaximumConnections is > 0 and <= 128
            && options.MaximumRetainedRequests is > 0 and <= 4096 && options.MaximumRetainedBytes is >= 1024 * 1024 and <= 256L * 1024 * 1024
            && options.HandshakeTimeoutMilliseconds is > 0 and <= 60000 && options.WriteTimeoutMilliseconds is > 0 and <= 60000
            && options.OperationWaitTimeoutMilliseconds is > 0 and <= 60000 && options.IdleTimeoutMilliseconds is > 0 and <= 300000
            && options.AllowedOperations != 0 && (options.AllowedOperations & ~ServiceControlPermissions.All) == 0,
            "Management server options are invalid.");
        this.options = options; this.application = application;
        TransportMessageAuthentication.ValidateKey(options.AuthenticationKey); limits = ServiceControlWire.Limits(options.MaximumFrameBytes);
        listener = new(options.Address, options.Port);
        key = options.AuthenticationKey.ToArray();
    }
    public Task StartAsync(CancellationToken startupToken = default)
    {
        startupToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            ServiceControlWire.Require(!started && accepting && stopTask is null, "Management listener already started or stopped.");
            listener.Start(options.MaximumConnections); started = true;
            // Startup budget is never linked to an already-running listener.
            acceptLoop = AcceptAsync(); acceptObserver = ObserveAcceptAsync(acceptLoop);
        }
        return Task.CompletedTask;
    }
    private async Task AcceptAsync()
    {
        while (!acceptingStopped.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(acceptingStopped.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (acceptingStopped.IsCancellationRequested) { return; }
            catch (SocketException) when (acceptingStopped.IsCancellationRequested) { return; }
            catch (ObjectDisposedException) when (acceptingStopped.IsCancellationRequested) { return; }
            if (connections.Count >= options.MaximumConnections || client.Client.RemoteEndPoint is not IPEndPoint remote || !IPAddress.IsLoopback(remote.Address))
            { client.Dispose(); continue; }
            client.NoDelay = true;
            var id = Interlocked.Increment(ref nextConnection);
            var session = new Session(this, id, client);
            if (!connections.TryAdd(id, session)) { client.Dispose(); continue; }
            session.Start();
        }
    }
    private async Task ObserveAcceptAsync(Task accepted)
    {
        try { await accepted.ConfigureAwait(false); }
        catch (Exception error) { acceptFailure = error; }
        try { await StopAsync().ConfigureAwait(false); }
        catch { /* Completion and the owned stop Task expose the original failure. */ }
    }
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Task owned;
        lock (gate) owned = stopTask ??= StopCoreAsync();
        return owned.WaitAsync(cancellationToken);
    }
    private async Task StopCoreAsync()
    {
        // Yield before acquiring gate again: caller publishes this owned Task first.
        await Task.Yield();
        try
        {
            Task[] acceptedReplies;
            lock (gate)
            {
                accepting = false;
                acceptedReplies = replies.Select(reply => reply.Task).ToArray();
            }
            acceptingStopped.Cancel(); listener.Stop();
            if (acceptLoop is { } acceptingTask)
            {
                try { await acceptingTask.ConfigureAwait(false); }
                catch (Exception error) { acceptFailure ??= error; }
            }
            // Socket disconnect or a caller's Stop timeout cannot cancel accepted
            // application work. The runner separately proves real application drain.
            await Task.WhenAll(acceptedReplies).ConfigureAwait(false);
            // An accepted reply may not have published its application Entry at
            // the first snapshot. Admission is closed and every accepted dispatch
            // has finished now, so this captures the complete owned work prefix.
            Task[] work;
            lock (gate) work = begins.Values.Concat(quiesces.Values).Select(entry => entry.Result.Task).ToArray();
            await Task.WhenAll(work).ConfigureAwait(false);
            var sessions = connections.Values.ToArray();
            foreach (var session in sessions) await session.CloseAsync().ConfigureAwait(false);
            await Task.WhenAll(sessions.Select(session => session.Completion)).ConfigureAwait(false);
            CryptographicOperations.ZeroMemory(key);
            Volatile.Write(ref resourcesRetired, 1);
            if (acceptFailure is { } failure) throw new ServiceControlException("Management listener failed before controlled shutdown.", failure);
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); throw; }
    }
    private TaskCompletionSource AdmitReply(ControlRequest request)
    {
        lock (gate)
        {
            ServiceControlWire.Require(accepting, "Management admission is closed.");
            var permission = request.Operation switch
            {
                ServiceControlOperation.Health => ServiceControlPermissions.Health,
                ServiceControlOperation.BeginDrain => ServiceControlPermissions.BeginDrain,
                ServiceControlOperation.ResolveDrain => ServiceControlPermissions.ResolveDrain,
                ServiceControlOperation.Quiesce => ServiceControlPermissions.Quiesce,
                ServiceControlOperation.Management => ServiceControlPermissions.Management,
                _ => (ServiceControlPermissions)0
            };
            ServiceControlWire.Require((options.AllowedOperations & permission) == permission && permission != 0, "Management principal is not authorized for this operation.");
            RequireRequestRoot(request);
            if (!observationWindow.ContainsKey(request.RequestId))
            {
                while (observationOrder.Count >= options.MaximumRetainedRequests)
                    observationWindow.Remove(observationOrder.Dequeue());
                observationWindow.Add(request.RequestId, request); observationOrder.Enqueue(request.RequestId);
            }
            var reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); replies.Add(reply); return reply;
        }
    }
    private void ReplyDone(TaskCompletionSource reply)
    { lock (gate) { reply.TrySetResult(); replies.Remove(reply); } }

    private async Task<ControlResponse> ExecuteAsync(ControlRequest request)
    {
        try
        {
            if (request.Operation == ServiceControlOperation.Management)
                return new(request.RequestId, request.CanonicalPayloadHash, null, null, null)
                { Management = await application.ManageAsync(request.Management!).ConfigureAwait(false) };
            if (request.Operation == ServiceControlOperation.Health)
            {
                var health = application.GetHealth();
                ServiceControlWire.Require(health.Identity == options.Identity, "Application health must identify its real host instance.");
                return new(request.RequestId, request.CanonicalPayloadHash, health, null, null);
            }
            var operationId = request.OperationId!.Value;
            ServiceDrainStatus status;
            if (request.Operation == ServiceControlOperation.ResolveDrain) status = application.ResolveDrain(operationId);
            else
            {
                var qualification = request.Operation == ServiceControlOperation.Quiesce ? application.ResolveDrain(operationId) : null;
                Entry? entry; var execute = false;
                lock (gate)
                {
                    RequireRequestRoot(request);
                    if (request.Operation == ServiceControlOperation.BeginDrain)
                    {
                        if (!begins.TryGetValue(operationId, out entry))
                        {
                            ReserveEntry();
                            var drain = new ServiceDrainIdentity(operationId, request.RequestId, request.Requester, options.Identity, request.CanonicalPayloadHash);
                            begins.Add(operationId, entry = new(request, drain, false)); execute = true;
                            originalRequests.Add(request.RequestId, request);
                        }
                    }
                    else
                    {
                        if (quiesces.TryGetValue(operationId, out entry)) { }
                        else if (begins.TryGetValue(operationId, out var original)
                            && qualification is { Phase: ServiceDrainPhase.Drained or ServiceDrainPhase.Quiesced }
                            && qualification.Drain == original.Drain)
                        {
                            ReserveEntry(); quiesces.Add(operationId, entry = new(request, original.Drain, true)); execute = true;
                            originalRequests.Add(request.RequestId, request);
                        }
                        else entry = null; // Not admitted Stop work: later qualified retry may actually start it.
                    }
                    if (entry is not null)
                        ServiceControlWire.Require(entry.Drain.Target == request.Target && entry.Drain.Requester.PrincipalId == request.Requester.PrincipalId
                            && entry.Drain.Requester.Kind == request.Requester.Kind,
                            "A management retry cannot replace the original target or drain principal.");
                }
                if (entry is null) status = qualification ?? application.ResolveDrain(operationId);
                else
                {
                    if (execute) _ = ExecuteOwnedAsync(entry);
                    try { status = await entry.Result.Task.WaitAsync(TimeSpan.FromMilliseconds(options.OperationWaitTimeoutMilliseconds)).ConfigureAwait(false); }
                    catch (TimeoutException) { status = application.ResolveDrain(operationId); }
                    if (status.Phase is ServiceDrainPhase.Draining or ServiceDrainPhase.Unknown or ServiceDrainPhase.RecoveryRequired)
                        status = application.ResolveDrain(operationId);
                }
            }
            ValidateStatus(status, request);
            return new(request.RequestId, request.CanonicalPayloadHash, null, status, null);
        }
        catch
        {
            // No secret, arbitrary exception/SQL text or false terminal phase is
            // serialized. The caller retains operationId and resolves its root.
            return new(request.RequestId, request.CanonicalPayloadHash, null, null,
                "Management operation failed, conflicted or remained unresolved; retain its original operation and target identity.");
        }
    }
    private void ReserveEntry()
    {
        var bytes = 3L * limits.MaximumFrameBytes + 4096;
        ServiceControlWire.Require(begins.Count + quiesces.Count < options.MaximumRetainedRequests
            && bytes <= options.MaximumRetainedBytes - retainedBytes, "Management retained operation capacity is full.");
        retainedBytes += bytes;
    }
    private void RequireRequestRoot(ControlRequest request)
    {
        if (originalRequests.TryGetValue(request.RequestId, out var original))
            ServiceControlWire.Require(original == request, "An admitted original RequestId cannot change its management identity or semantic hash.");
        if (observationWindow.TryGetValue(request.RequestId, out var recent))
            ServiceControlWire.Require(recent == request, "A recent management RequestId was replayed with different content.");
        // Only actual mutating roots are retained for the target's lifetime.
        // Read-only observations and recovery aliases use a finite window and
        // cannot consume the reserve needed to resolve the retained operation.
    }
    private async Task ExecuteOwnedAsync(Entry entry)
    {
        try
        {
            var status = entry.Quiesce
                ? await application.QuiesceAsync(entry.Drain.OperationId, CancellationToken.None).ConfigureAwait(false)
                : await application.BeginDrainAsync(entry.Drain, CancellationToken.None).ConfigureAwait(false);
            ValidateStatus(status, entry.Request);
            if (status.Drain is { } root) ServiceControlWire.Require(root == entry.Drain, "The application replaced an admitted drain root.");
            entry.Result.TrySetResult(status);
        }
        catch
        {
            entry.Result.TrySetResult(new(entry.Drain.OperationId, options.Identity, ServiceDrainPhase.RecoveryRequired,
                entry.Drain, 0, 1, "An accepted application control operation requires explicit resolution."));
        }
    }
    private void ValidateStatus(ServiceDrainStatus status, ControlRequest request)
    {
        ServiceControlWire.Require(status.OperationId == request.OperationId && status.Target == options.Identity,
            "Management status changed the requested operation or actual target instance.");
        if (status.Drain is { } root)
        {
            ServiceControlWire.Require(root.Requester.PrincipalId == request.Requester.PrincipalId && root.Requester.Kind == request.Requester.Kind,
                "Management status belongs to a different admitted principal.");
            lock (gate)
                if (begins.TryGetValue(status.OperationId, out var original))
                    ServiceControlWire.Require(root == original.Drain, "A management observation cannot replace the original admitted drain request root.");
        }
    }
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    private sealed class Session(ServiceControlServer owner, long id, TcpClient socket)
    {
        private readonly CancellationTokenSource closing = new();
        private readonly SemaphoreSlim closeGate = new(1);
        private FairTransportOutbox<ControlOutputFrame>? output;
        private Task run = Task.CompletedTask;
        private bool closed;
        private long sent;
        private long received;
        public Task Completion => run;
        public void Start() => run = RunAsync();
        private async Task RunAsync()
        {
            try
            {
                var limits = owner.limits;
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                handshake.CancelAfter(owner.options.HandshakeTimeoutMilliseconds);
                var packet = await ServiceControlWire.ReadAsync(socket.GetStream(), limits, handshake.Token).ConfigureAwait(false);
                ServiceControlWire.Require(packet.Kind == ControlWireKind.Hello, "Management connection must begin with Hello.");
                var hello = ServiceControlWire.Value<ControlHello>(packet.Payload, limits);
                hello.Principal.Validate(); ServiceControlWire.Nonce(hello.ClientNonce);
                ServiceControlWire.Require(hello.Version == ServiceControlWire.Version && hello.SessionId != Guid.Empty
                    && hello.Principal.Kind == ServiceControlPrincipalKind.Management
                    && hello.Principal.PrincipalId == owner.options.ManagementPrincipalId
                    && hello.ExpectedKind == owner.options.Identity.Kind && hello.ExpectedDeploymentId == owner.options.Identity.DeploymentId
                    && (!hello.ExpectedInstanceId.HasValue || hello.ExpectedInstanceId == owner.options.Identity.InstanceId),
                    "Management principal or expected host identity is unauthorized.");
                limits = ServiceControlWire.Limits(Math.Min(limits.MaximumFrameBytes, hello.MaximumFrameBytes));
                var challenge = new ControlChallenge(ServiceControlWire.Version, owner.options.Identity, TransportMessageAuthentication.CreateNonce(),
                    DateTimeOffset.UtcNow.AddMilliseconds(owner.options.HandshakeTimeoutMilliseconds).ToUnixTimeMilliseconds(), owner.options.BuildHash, limits.MaximumFrameBytes);
                await ServiceControlWire.WriteAsync(socket.GetStream(), ControlWireKind.Challenge, challenge, limits, handshake.Token).ConfigureAwait(false);
                var proofPacket = await ServiceControlWire.ReadAsync(socket.GetStream(), limits, handshake.Token).ConfigureAwait(false);
                ServiceControlWire.Require(proofPacket.Kind == ControlWireKind.Proof, "Management connection must prove its challenge once.");
                var proof = ServiceControlWire.Value<ControlProof>(proofPacket.Payload, limits);
                ServiceControlWire.Require(TransportMessageAuthentication.VerifyProof(ServiceControlWire.AuthenticationContext(
                    "impact.service.control.client-auth.v1", hello, challenge, limits), owner.key, proof.Proof), "Management proof failed.");
                var accepted = new ControlAccepted(owner.options.Identity, limits.MaximumFrameBytes, "");
                accepted = accepted with { Proof = TransportMessageAuthentication.CreateProof(ServiceControlWire.AuthenticationContext(
                    "impact.service.control.server-auth.v1", hello, challenge, limits, accepted), owner.key) };
                await ServiceControlWire.WriteAsync(socket.GetStream(), ControlWireKind.Accepted, accepted, limits, handshake.Token).ConfigureAwait(false);
                var binding = ServiceControlWire.Binding(hello, challenge, limits);
                output = new(async (frame, token) =>
                {
                    var signed = ServiceControlWire.Sign(frame.Kind, hello.SessionId, checked(++sent), frame.Correlation,
                        hello.Principal, owner.options.Identity, frame.Payload, binding, owner.key, limits);
                    await ServiceControlWire.WriteAsync(socket.GetStream(), frame.Kind, signed, limits, token).ConfigureAwait(false);
                }, _ => socket.Dispose(), 64, 4L * 1024 * 1024, owner.options.WriteTimeoutMilliseconds);
                while (!closing.IsCancellationRequested)
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
                    idle.CancelAfter(owner.options.IdleTimeoutMilliseconds);
                    var requestPacket = await ServiceControlWire.ReadAsync(socket.GetStream(), limits, idle.Token).ConfigureAwait(false);
                    var message = ServiceControlWire.Verify(requestPacket, ControlWireKind.Request, hello.SessionId,
                        checked(++received), hello.Principal, owner.options.Identity, binding, owner.key, limits);
                    var request = ServiceControlWire.Value<ControlRequest>(message.Payload, limits);
                    ServiceControlWire.ValidateRequest(request, hello.Principal, owner.options.Identity);
                    var reply = owner.AdmitReply(request);
                    try
                    {
                        var response = await owner.ExecuteAsync(request).ConfigureAwait(false);
                        var payload = ArchiveJson.ToElement(response, limits);
                        ServiceControlWire.Require(output.TryEnqueue(new ControlOutputFrame(ControlWireKind.Response, message.CorrelationId,
                            payload, ArchiveJson.Canonicalize(payload, limits).Length + 2048), hello.Principal.PrincipalId.ToString("N")),
                            "Management output capacity is full.");
                        await output.FlushAcceptedPrefixAsync(closing.Token).ConfigureAwait(false);
                        if (request.Operation == ServiceControlOperation.Quiesce && response.Drain is { Phase: ServiceDrainPhase.Quiesced, Drain: { } drain })
                            owner.application.OnQuiesceReplyWritten(drain);
                    }
                    finally { owner.ReplyDone(reply); }
                }
            }
            catch { /* This connection alone failed; accepted app work and roots survive. */ }
            finally { await CloseAsync().ConfigureAwait(false); owner.connections.TryRemove(id, out _); }
        }
        public async Task CloseAsync()
        {
            await closeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (closed) return;
                closed = true; closing.Cancel(); socket.Dispose();
                if (output is not null) await output.DisposeAsync().ConfigureAwait(false);
            }
            finally { closeGate.Release(); }
        }
    }
}
