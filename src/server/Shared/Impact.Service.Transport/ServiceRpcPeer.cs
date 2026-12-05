using System.Net.Sockets;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Service.Transport;

internal sealed class ServiceRpcPeer : IAsyncDisposable
{
    private sealed record Waiting(Guid Correlation, RpcCall Call, long Bytes, TaskCompletionSource<RpcResponse> Result);
    private sealed record RawIncoming(byte[] Bytes, double ReadWaitMilliseconds);
    private sealed record PreparedIncoming(long Sequence, RpcWireKind Kind, RpcAuthenticated Message,
        RpcCall? Call, RpcResponse? Response, RpcConfirm? Confirm, long RetainedBytes, int FrameBytes,
        double ReadWaitMilliseconds, double FrameDecodeMilliseconds, RpcVerificationMeasurements Verification,
        double PayloadDecodeMilliseconds, double CallHashMilliseconds, double RetainedMilliseconds,
        double PreprocessMilliseconds);
    private readonly TcpClient socket;
    private readonly Guid session;
    private readonly string binding;
    private readonly byte[] key;
    private readonly ArchiveProtocolLimits limits;
    private readonly IServiceRpcHandler? handler;
    private readonly ServiceRpcLedger ledger;
    private readonly int maximumPending;
    private readonly int requestTimeout;
    private readonly long maximumBytes;
    private readonly object gate = new();
    private readonly Dictionary<Guid, Waiting> waiting = new();
    private readonly Dictionary<Guid, Waiting> requestWaiters = new();
    private readonly Dictionary<Guid, (RpcResponse Response, long Bytes)> observed = new();
    private readonly Queue<Guid> observationOrder = new();
    private long waitingBytes;
    private long observedBytes;
    private readonly HashSet<Task> incoming = new();
    private readonly CancellationTokenSource stopped = new();
    private readonly FairTransportOutbox<RpcOutput> output;
    private readonly Task reader;
    private long sent;
    private long received;
    private Task? disposal;
    private Exception? failure;
    private Exception? acceptedReplyFailure;
    private int physicalResourcesRetired;
    internal bool PhysicalResourcesRetired => Volatile.Read(ref physicalResourcesRetired) != 0;
    internal Exception? RetirementDiagnostic { get { lock (gate) return acceptedReplyFailure ?? failure; } }
    internal bool CanReconnectAfterRetirement(Exception? cleanupFailure)
    {
        lock (gate) return PhysicalResourcesRetired && IsPhysicalFailure(failure) && IsPhysicalFailure(cleanupFailure);
    }
    private static bool IsPhysicalFailure(Exception? error) => error switch
    {
        null => true,
        AggregateException aggregate => aggregate.InnerExceptions.All(IsPhysicalFailure),
        ArchiveProtocolException => false,
        TransportFrameException frame => frame.Failure == TransportFrameFailure.IncompleteFrame,
        ServiceRpcException rpc => rpc.MayHaveExecuted && IsPhysicalFailure(rpc.InnerException),
        SocketException or IOException or ObjectDisposedException or OperationCanceledException => true,
        _ => false
    };
    public ServiceInstanceIdentity Local { get; }
    public ServiceInstanceIdentity Remote { get; }
    public string LocalBuildHash { get; }
    public string RemoteBuildHash { get; }
    public bool IsConnected => !stopped.IsCancellationRequested;
    public Task Completion => reader;
    public Guid SessionId => session;
    public Task<ServiceRpcRequestObservation> WaitForRequestAsync(Guid requestId, ServiceRpcOperation expectedOperation, CancellationToken token)
        => ledger.WaitForRequestAsync(Remote, requestId, expectedOperation, token);
    public ServiceRpcPeer(TcpClient socket, Guid session, string binding, ServiceInstanceIdentity local,
        ServiceInstanceIdentity remote, string localBuildHash, string remoteBuildHash, byte[] key, ArchiveProtocolLimits limits, IServiceRpcHandler? handler,
        ServiceRpcLedger ledger, int maximumPending, long maximumBytes, int requestTimeout, int writeTimeout)
    {
        this.socket = socket; this.session = session; this.binding = binding; Local = local; Remote = remote;
        LocalBuildHash = localBuildHash; RemoteBuildHash = remoteBuildHash;
        this.key = key; this.limits = limits; this.handler = handler; this.ledger = ledger;
        this.maximumPending = maximumPending; this.requestTimeout = requestTimeout; this.maximumBytes = maximumBytes;
        output = new(async (frame, token) =>
        {
            var started = ServicePerformanceDiagnostics.Timestamp();
            var signed = ServiceRpcWire.Sign(frame.Kind, session, checked(++sent), frame.Correlation,
                Local, Remote, frame.Payload, binding, key, limits);
            var signMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
            started = ServicePerformanceDiagnostics.Timestamp();
            var encoded = ServiceRpcWire.Encode(frame.Kind, signed, limits);
            var encodeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
            started = ServicePerformanceDiagnostics.Timestamp();
            try { await LengthPrefixedFrameCodec.WriteAsync(socket.GetStream(), encoded, limits.MaximumFrameBytes, token).ConfigureAwait(false); }
            finally
            {
                if (ServicePerformanceDiagnostics.Enabled)
                    ServicePerformanceDiagnostics.Record("rpc-write", frame.DiagnosticOperation, frame.DiagnosticRequestId, encoded.Length,
                        [("signMs", signMs), ("encodeMs", encodeMs), ("writeMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))],
                        Local.Kind + "->" + Remote.Kind + "/" + frame.Kind);
            }
        }, Abort, maximumPending, maximumBytes, writeTimeout, Math.Min(32, maximumPending / 4), Math.Min(4L * 1024 * 1024, maximumBytes / 4));
        reader = ReadAsync();
    }
    public async Task<TResponse> InvokeAsync<TRequest, TResponse>(ServiceRpcOperation operation, Guid requestId,
        TRequest arguments, CancellationToken cancellationToken)
    {
        ServiceRpcWire.Require(Enum.IsDefined(operation) && requestId != Guid.Empty, "Service RPC needs a closed operation and stable request ID.");
        var started = ServicePerformanceDiagnostics.Timestamp();
        var frozenArguments = ArchiveJson.Freeze(arguments, limits);
        var value = frozenArguments.Element;
        var encodeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        started = ServicePerformanceDiagnostics.Timestamp();
        var call = new RpcCall(requestId, operation, value, "") { FrozenArguments = frozenArguments };
        call = call with { CallHash = ServiceRpcWire.CallHash(call, Local, Remote, limits) };
        var hashMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        Waiting? current = null; RpcResponse? prior = null; var send = false;
        started = ServicePerformanceDiagnostics.Timestamp();
        var retained = checked(frozenArguments.CanonicalLength * 3L + 4096);
        var retainedMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        started = ServicePerformanceDiagnostics.Timestamp();
        lock (gate)
        {
            ServiceRpcWire.Require(IsConnected, "Service RPC connection is closed.");
            if (observed.TryGetValue(requestId, out var completed))
            {
                ServiceRpcWire.Require(completed.Response.CallHash == call.CallHash, "An observed service RPC root changed its original content.");
                prior = completed.Response;
            }
            else if (requestWaiters.TryGetValue(requestId, out current))
                ServiceRpcWire.Require(current.Call.CallHash == call.CallHash, "An outstanding service RPC root changed content.");
            else
            {
                var control = ServiceRpcLedger.UsesControlReserve(call, retained);
                var requestLimit = control ? maximumPending : maximumPending - Math.Min(32, maximumPending / 4);
                var byteLimit = control ? maximumBytes : maximumBytes - Math.Min(4L * 1024 * 1024, maximumBytes / 4);
                ServiceRpcWire.Require(waiting.Count < requestLimit && retained <= byteLimit - waitingBytes, "Service RPC outgoing retained budget is full before admission.");
                current = new(Guid.NewGuid(), call, retained, new(TaskCreationOptions.RunContinuationsAsynchronously));
                waiting.Add(current.Correlation, current); requestWaiters.Add(requestId, current); waitingBytes += retained; send = true;
            }
        }
        if (ServicePerformanceDiagnostics.Enabled)
            ServicePerformanceDiagnostics.Record("rpc-invoke-encode", operation.ToString(), requestId, retained,
                [("encodeMs", encodeMs), ("callHashMs", hashMs), ("retainedMs", retainedMs),
                    ("metadataMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))], Local.Kind + "->" + Remote.Kind);
        if (prior is not null) return DecodeResponse<TResponse>(prior, operation);
        try
        {
            if (send)
            {
                try { Send(RpcWireKind.Request, current!.Correlation, call, requestId.ToString("N")); }
                catch (Exception error)
                {
                    lock (gate) RemoveWaiting(current!);
                    current!.Result.TrySetResult(new(call.RequestId, call.CallHash, ServiceRpcWire.Null, false, "Service RPC output rejected this original request before transmission."));
                    throw new ServiceRpcException("Service RPC output did not admit the original request.", false, error);
                }
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(requestTimeout);
            return DecodeResponse<TResponse>(await current!.Result.Task.WaitAsync(timeout.Token).ConfigureAwait(false), operation);
        }
        catch (OperationCanceledException error)
        {
            // Keep this bounded correlation/root until its late response or real
            // link failure. One role's observation deadline cannot abort others.
            throw new ServiceRpcException("Service RPC observation expired; resolve the original request and business source.", true, error);
        }
        catch (ServiceRpcException) { throw; }
        catch (Exception error) { throw new ServiceRpcException("Service RPC response did not match its typed contract; retain the original request.", true, error); }
    }
    private TResponse DecodeResponse<TResponse>(RpcResponse response, ServiceRpcOperation operation)
    {
        if (response.Failure is not null) throw new ServiceRpcException(response.Failure, response.Accepted);
        var started = ServicePerformanceDiagnostics.Timestamp();
        try { return response.FrozenValue is { } frozen ? frozen.DeserializeValue<TResponse>()
            : ArchiveJson.DeserializeValue<TResponse>(response.Value, limits); }
        finally
        {
            if (ServicePerformanceDiagnostics.Enabled)
                ServicePerformanceDiagnostics.Record("rpc-response-value", operation.ToString(), response.RequestId, 0,
                    [("decodeMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))], Local.Kind + "<-" + Remote.Kind);
        }
    }
    private void RemoveWaiting(Waiting entry)
    { waiting.Remove(entry.Correlation); requestWaiters.Remove(entry.Call.RequestId); waitingBytes -= entry.Bytes; }
    private void Send<T>(RpcWireKind kind, Guid correlation, T value, string owner)
    {
        var started = ServicePerformanceDiagnostics.Timestamp();
        var payload = ServiceRpcWire.FreezePayload(value, limits);
        var original = value as RpcCall;
        var frame = new RpcOutput(kind, correlation, payload, original?.Operation, original?.RequestId ?? Guid.Empty);
        var control = value is RpcCall call && ServiceRpcLedger.UsesControlReserve(call, frame.PayloadBytes)
            || frame.PayloadBytes <= 65536 && (kind is RpcWireKind.Response or RpcWireKind.Confirm);
        ServiceRpcWire.Require(output.TryEnqueue(frame, control ? "control:" + correlation.ToString("N") : owner,
            useReservedCapacity: control), "Service RPC output budget is full or closed.");
        if (ServicePerformanceDiagnostics.Enabled)
            ServicePerformanceDiagnostics.Record("rpc-freeze", frame.DiagnosticOperation, frame.DiagnosticRequestId, frame.PayloadBytes,
                [("freezeMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))], Local.Kind + "->" + Remote.Kind + "/" + kind);
    }
    private async Task SendCompletionAsync<T>(RpcWireKind kind, Guid correlation, T value, ServiceRpcOperation? operation = null)
    {
        var started = ServicePerformanceDiagnostics.Timestamp();
        var payload = ServiceRpcWire.FreezePayload(value, limits);
        var root = value is RpcResponse response ? response.RequestId : value is RpcConfirm confirm ? confirm.RequestId : Guid.Empty;
        var frame = new RpcOutput(kind, correlation, payload, operation, root);
        var freezeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        started = ServicePerformanceDiagnostics.Timestamp();
        try { await output.EnqueueAsync(frame, "control:" + correlation.ToString("N"),
            // Every response completes an already admitted request. Large
            // retirement captures must not queue behind fresh data admission.
            useReservedCapacity: true, cancellationToken: stopped.Token).ConfigureAwait(false); }
        finally
        {
            if (ServicePerformanceDiagnostics.Enabled)
                ServicePerformanceDiagnostics.Record("rpc-completion-admission", frame.DiagnosticOperation, frame.DiagnosticRequestId, frame.PayloadBytes,
                    [("freezeMs", freezeMs), ("admissionMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))],
                    Local.Kind + "->" + Remote.Kind + "/" + kind);
        }
    }
    private async Task<RawIncoming> ReadRawIncomingAsync(CancellationToken cancellationToken)
    {
        var started = ServicePerformanceDiagnostics.Timestamp();
        var bytes = await LengthPrefixedFrameCodec.ReadAsync(socket.GetStream(), limits.MaximumFrameBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new EndOfStreamException("Service RPC peer closed its physical connection.");
        return new(bytes, ServicePerformanceDiagnostics.ElapsedMilliseconds(started));
    }
    // Pure bounded preparation only. It must not inspect mutable pending roots,
    // reserve capacity, complete a TCS, admit a handler or publish a response.
    private PreparedIncoming PrepareIncoming(RawIncoming raw, long sequence)
    {
        var allStarted = ServicePerformanceDiagnostics.Timestamp();
        var started = ServicePerformanceDiagnostics.Timestamp();
        var frozenPacket = ArchiveJson.ParseFrozen(raw.Bytes, limits);
        var packet = ServiceRpcWire.Decode<RpcPacket>(frozenPacket);
        ServiceRpcWire.Require(Enum.IsDefined(packet.Kind) && packet.Payload.ValueKind == JsonValueKind.Object, "Unknown service RPC wire phase.");
        var frameDecodeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        var frozenAuthenticated = frozenPacket.Property("payload");
        var frozenPayload = frozenAuthenticated.Property("payload");
        var message = ServiceRpcWire.Verify(packet.Kind, frozenAuthenticated, frozenPayload, session, sequence,
            Remote, Local, binding, key, limits, out var verification);
        RpcCall? call = null; RpcResponse? response = null; RpcConfirm? confirm = null;
        started = ServicePerformanceDiagnostics.Timestamp();
        if (packet.Kind == RpcWireKind.Response)
            response = ServiceRpcWire.Decode<RpcResponse>(frozenPayload) with { FrozenValue = frozenPayload.Property("value") };
        else if (packet.Kind == RpcWireKind.Confirm) confirm = ServiceRpcWire.Decode<RpcConfirm>(frozenPayload);
        else call = ServiceRpcWire.Decode<RpcCall>(frozenPayload) with { FrozenArguments = frozenPayload.Property("arguments") };
        var decodeMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        double callHashMs = 0, retainedMs = 0; long retained = 0;
        if (call is not null)
        {
            ServiceRpcWire.Require(call.RequestId != Guid.Empty && Enum.IsDefined(call.Operation) && call.Arguments.ValueKind == JsonValueKind.Object,
                "Service RPC call identity or fixed hash changed.");
            started = ServicePerformanceDiagnostics.Timestamp();
            ServiceRpcWire.Require(call.CallHash == ServiceRpcWire.CallHash(call, Remote, Local, limits), "Service RPC call identity or fixed hash changed.");
            callHashMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        }
        if (packet.Kind != RpcWireKind.Confirm)
        {
            started = ServicePerformanceDiagnostics.Timestamp();
            retained = checked(frozenPayload.CanonicalLength * 3L + 4096);
            retainedMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
        }
        return new(sequence, packet.Kind, message, call, response, confirm, retained, raw.Bytes.Length,
            raw.ReadWaitMilliseconds, frameDecodeMs, verification, decodeMs, callHashMs, retainedMs,
            ServicePerformanceDiagnostics.ElapsedMilliseconds(allStarted));
    }
    private async Task ReadAsync()
    {
        OrderedTransportPreprocessor<RawIncoming, PreparedIncoming>? preprocessing = null;
        try
        {
            // Reuse the existing retained-body accounting, including its copy
            // multiplier. This is a conservative bounded receive window, not
            // exact CLR memory or a replacement for the existing ledger budget.
            var frameReservation = checked(limits.MaximumFrameBytes * 3L + 4096);
            var concurrency = Math.Min(Math.Min(8, Environment.ProcessorCount), maximumPending);
            var window = OrderedTransportPreprocessor<RawIncoming, PreparedIncoming>.CalculateWindow(concurrency, maximumBytes, frameReservation);
            // Older small-budget configurations may not reserve a complete
            // conservative window. Preserve their original serial frame path.
            if (window > 1)
                preprocessing = new(concurrency, maximumBytes, frameReservation,
                    ReadRawIncomingAsync, PrepareIncoming, stopped.Token);
            while (!stopped.IsCancellationRequested)
            {
                using var preparedFrame = preprocessing is null ? null : await preprocessing.ReadAsync().ConfigureAwait(false);
                var prepared = preparedFrame?.Value ?? PrepareIncoming(await ReadRawIncomingAsync(stopped.Token).ConfigureAwait(false), checked(received + 1));
                ServiceRpcWire.Require(prepared.Sequence == checked(received + 1), "Service RPC ordered preparation changed its original wire position.");
                received = prepared.Sequence;
                var readerStarted = ServicePerformanceDiagnostics.Timestamp();
                var message = prepared.Message;
                var verification = prepared.Verification;
                ServiceRpcOperation? diagnosticOperation = null;
                var diagnosticRoot = Guid.Empty;
                double completionMs = 0;
                try
                {
                    if (prepared.Kind == RpcWireKind.Response)
                    {
                        var response = prepared.Response!; diagnosticRoot = response.RequestId;
                        Waiting? observed;
                        lock (gate) waiting.TryGetValue(message.CorrelationId, out observed);
                        ServiceRpcWire.Require(observed is not null && response.RequestId == observed.Call.RequestId
                            && response.CallHash == observed.Call.CallHash, "Service RPC response changed correlation, request or hash.");
                        diagnosticOperation = observed!.Call.Operation;
                        var retained = prepared.RetainedBytes;
                        lock (gate)
                        {
                            RemoveWaiting(observed!);
                            while (observationOrder.Count > 0 && (observationOrder.Count >= maximumPending * 16 || retained > maximumBytes / 4 - observedBytes))
                            { var oldest = observationOrder.Dequeue(); observedBytes -= this.observed[oldest].Bytes; this.observed.Remove(oldest); }
                            if (retained <= maximumBytes / 4)
                            { this.observed[response.RequestId] = (response, retained); observationOrder.Enqueue(response.RequestId); observedBytes += retained; }
                        }
                        observed!.Result.TrySetResult(response);
                        // Even a known Failure transport value is observed/consumed.
                        // Domain unknown roots remain in their application journal.
                        var started = ServicePerformanceDiagnostics.Timestamp();
                        await SendCompletionAsync(RpcWireKind.Confirm, Guid.NewGuid(), new RpcConfirm(response.RequestId, response.CallHash), diagnosticOperation).ConfigureAwait(false);
                        completionMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
                    }
                    else if (prepared.Kind == RpcWireKind.Confirm)
                    {
                        var confirm = prepared.Confirm!; diagnosticRoot = confirm.RequestId;
                        ledger.Confirm(Remote, confirm);
                    }
                    else
                    {
                        var call = prepared.Call!; diagnosticOperation = call.Operation; diagnosticRoot = call.RequestId;
                        var retained = prepared.RetainedBytes;
                        bool allowed;
                        lock (gate) allowed = incoming.Count < (ServiceRpcLedger.UsesControlReserve(call, retained)
                            ? maximumPending : maximumPending - Math.Min(32, maximumPending / 4));
                        if (!allowed)
                        {
                            var started = ServicePerformanceDiagnostics.Timestamp();
                            await SendCompletionAsync(RpcWireKind.Response, message.CorrelationId,
                                new RpcResponse(call.RequestId, call.CallHash, ServiceRpcWire.Null, false, "This request was rejected before execution by the service RPC incoming budget."), call.Operation).ConfigureAwait(false);
                            completionMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
                            continue;
                        }
                        var result = ledger.Accept(Remote, call, retained, async () =>
                        {
                            if (handler is null) return new(call.RequestId, call.CallHash, ServiceRpcWire.Null, false, "This service does not authorize incoming business operations.");
                            var applied = await handler.HandleAsync(new(this), call.Operation, call.RequestId, call.Arguments, CancellationToken.None).ConfigureAwait(false);
                            return new(call.RequestId, call.CallHash, applied, true, null);
                        });
                        var reply = SendReplyAsync(message.CorrelationId, call.RequestId, call.Operation, result);
                        lock (gate) incoming.Add(reply);
                        _ = reply.ContinueWith(completed => { lock (gate) incoming.Remove(completed); },
                            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    }
                }
                finally
                {
                    if (ServicePerformanceDiagnostics.Enabled)
                    {
                        var commitMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(readerStarted);
                        ServicePerformanceDiagnostics.Record("rpc-reader", diagnosticOperation?.ToString() ?? prepared.Kind.ToString(), diagnosticRoot, prepared.FrameBytes,
                            [("readWaitMs", prepared.ReadWaitMilliseconds), ("frameDecodeMs", prepared.FrameDecodeMilliseconds),
                                ("verifyDecodeMs", verification.DecodeMilliseconds), ("verifyHashMs", verification.HashMilliseconds),
                                ("verifyProofMs", verification.ProofMilliseconds), ("payloadDecodeMs", prepared.PayloadDecodeMilliseconds),
                                ("callHashMs", prepared.CallHashMilliseconds), ("retainedMs", prepared.RetainedMilliseconds), ("completionMs", completionMs),
                                ("preprocessQueueMs", preparedFrame?.QueueMilliseconds ?? 0), ("preprocessMs", prepared.PreprocessMilliseconds),
                                ("orderedWaitMs", preparedFrame?.OrderedWaitMilliseconds ?? 0), ("readyWaitMs", preparedFrame?.ReadyWaitMilliseconds ?? 0),
                                ("readerCommitMs", commitMs),
                                ("readerBusyMs", prepared.PreprocessMilliseconds - prepared.FrameDecodeMilliseconds + commitMs)],
                            Local.Kind + "<-" + Remote.Kind + "/" + prepared.Kind);
                    }
                }
            }
        }
        catch (Exception error) { Abort(error); }
        finally { if (preprocessing is not null) await preprocessing.DisposeAsync().ConfigureAwait(false); }
    }
    private async Task SendReplyAsync(Guid correlation, Guid requestId, ServiceRpcOperation operation, Task<RpcResponse> completed)
    {
        try
        {
            var result = await completed.ConfigureAwait(false);
            // This request already owns a reply obligation even if the link
            // closed before its handler completed and before output enqueue.
            await SendCompletionAsync(RpcWireKind.Response, correlation, result, operation).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            var replyFailure = error;
            if (IsConnected)
            {
                try
                {
                    await SendCompletionAsync(RpcWireKind.Response, correlation,
                    new RpcResponse(requestId, (await completed.ConfigureAwait(false)).CallHash, ServiceRpcWire.Null, true,
                        "The accepted service result could not be published under the negotiated typed budget; resolve its business root."), operation).ConfigureAwait(false);
                    return;
                }
                catch (Exception fallbackFailure) { replyFailure = fallbackFailure; }
            }
            // incoming tasks retire after completion. Retain the first lost
            // reply separately, including one never admitted by the outbox.
            lock (gate) acceptedReplyFailure ??= replyFailure;
        }
    }
    private void Abort(Exception error)
    {
        Waiting[] pending;
        lock (gate)
        {
            if (failure is not null) return;
            failure = error; pending = waiting.Values.ToArray(); waiting.Clear(); requestWaiters.Clear(); waitingBytes = 0;
        }
        stopped.Cancel(); socket.Dispose(); output.Abort(error);
        foreach (var wait in pending) wait.Result.TrySetResult(new(wait.Call.RequestId, wait.Call.CallHash, ServiceRpcWire.Null, true,
            "Service RPC link was lost; the original accepted operation may still complete."));
    }
    public Task FlushAsync(CancellationToken token = default) => output.FlushAcceptedPrefixAsync(token);
    public async Task FlushAcceptedRepliesAsync(CancellationToken token = default)
    {
        Task[] prefix; lock (gate) prefix = incoming.ToArray();
        await Task.WhenAll(prefix).WaitAsync(token).ConfigureAwait(false);
        lock (gate)
            if (acceptedReplyFailure is not null)
                throw new IOException("An accepted service RPC reply could not be published.", acceptedReplyFailure);
        await output.FlushAcceptedPrefixAsync(token).ConfigureAwait(false);
    }
    public ValueTask DisposeAsync()
    {
        lock (gate) return new(disposal ??= DisposeCoreAsync());
    }
    private async Task DisposeCoreAsync()
    {
        await Task.Yield();
        Abort(new ServiceRpcException("Service RPC connection retired; accepted business roots remain owned.", true));
        Exception? readerFailure = null;
        try { await reader.ConfigureAwait(false); }
        catch (Exception error) { readerFailure = error; }
        var failures = new List<Exception>();
        if (readerFailure is not null) failures.Add(readerFailure);
        try { await output.DisposeAsync().ConfigureAwait(false); }
        catch (Exception error) { failures.Add(error); }
        try { await output.JoinPhysicalResourcesAsync().ConfigureAwait(false); }
        catch (Exception error) { failures.Add(error); }
        // A completed fault is joined; a deadline or pending callback is not.
        // Incoming business obligations stay in the shared ledger and can be
        // observed through a new authenticated link to the same real instance.
        if (reader.IsCompleted && output.PhysicalResourcesRetired)
            Volatile.Write(ref physicalResourcesRetired, 1);
        if (failures.Count > 1) throw new AggregateException("RPC physical resources joined with retained failures.", failures);
        if (failures.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
    }
}
