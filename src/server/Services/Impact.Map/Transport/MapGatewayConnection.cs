using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map;

internal sealed class MapPresentationUnavailableException(string message, Exception? inner = null) : IOException(message, inner);

// A single Map route's original plaintext FIFO and common output writer. The
// external socket/RC4 remains exclusively owned by its authenticated Gateway.
internal sealed class MapGatewayConnection : IGameConnection, IMapPublicationContext
{
    private sealed class Publication(MapGatewayConnection owner, long inputPrefix, CommonCompletionProof? completion)
    {
        internal long InputPrefix { get; } = inputPrefix;
        internal CommonCompletionProof? Completion { get; } = completion;
        internal Func<IReadOnlyList<byte[]>, CancellationToken, Task> Write { get; } =
            (frames, token) => owner.WriteBatchAsync(frames, inputPrefix, completion, token);
    }
    private sealed class Scope(AsyncLocal<Publication?> target, Publication? previous) : IDisposable
    { public void Dispose() => target.Value = previous; }
    private readonly object gate = new();
    private readonly Queue<byte[]> pending = new();
    private readonly SemaphoreSlim available = new(0);
    private readonly ServiceRpcRequestContext context;
    private readonly ConnectionOutputQueue output;
    private readonly AsyncLocal<Publication?> publication = new();
    private readonly Publication defaultPublication;
    private ConnectionInputQueue? input;
    private long bytes, received = 1, delivered = 1, sent;
    private string? lastHash;
    private bool ended;
    private int closed;
    private Task? disposal;
    internal MapRouteBinding Binding { get; }
    internal bool RouteConnected => context.IsConnected;
    internal long AcceptedInputPrefix { get { lock (gate) return received; } }
    internal long DeliveredInputPrefix => Volatile.Read(ref delivered);
    internal long OutputSequence => Volatile.Read(ref sent);
    public long CurrentInputPrefix => publication.Value?.InputPrefix ?? 0;
    public bool IsClosed => Volatile.Read(ref closed) != 0;
    public Guid Generation => Binding.Connection.ConnectionGeneration;
    public ConnectionOutputSnapshot? OutputSnapshot => output.Snapshot;
    public ConnectionInputSnapshot? InputSnapshot => input?.Snapshot;

    internal MapGatewayConnection(MapRouteBinding binding, ServiceRpcRequestContext context)
        : this(binding, context, MapConfiguration.CreatePublicationOutputOptions()) { }
    internal MapGatewayConnection(MapRouteBinding binding, ServiceRpcRequestContext context, ConnectionOutputOptions outputOptions)
    {
        if (binding.Map != context.Target || binding.Connection.Gateway != context.Source)
            throw new InvalidDataException("Map's plaintext connection must retain the original authenticated Gateway and actor route.");
        Binding = binding; this.context = context; defaultPublication = new(this, 0, null);
        output = new(outputOptions, WriteDefaultAsync, RetirePresentation);
    }
    internal IDisposable BeginPublicationScope(long prefix, CommonCompletionProof? completion = null)
    {
        if (prefix < 0 || prefix > AcceptedInputPrefix) throw new InvalidDataException("Map publication cannot depend on an unaccepted input prefix.");
        if (completion is not null) Binding.RequireCompletion(completion);
        var previous = publication.Value; publication.Value = new(this, prefix, completion); return new Scope(publication, previous);
    }
    public IDisposable BindCommonCompletion(CommonCompletionProof completion)
        => BeginPublicationScope(publication.Value?.InputPrefix ?? 0, completion);
    public IDisposable BindInputPrefix(long inputPrefix) => BeginPublicationScope(inputPrefix);
    public IDisposable BindPublication(long inputPrefix, CommonCompletionProof completion)
        => BeginPublicationScope(inputPrefix, completion);
    public void EnqueueCommonResult(long inputPrefix, CommonCompletionProof completion, IReadOnlyList<byte[]> frames)
    {
        using var scope = BeginPublicationScope(inputPrefix, completion);
        _ = SendBatchAsync(frames, CancellationToken.None); // Local atomic admission only; actual output remains the one shared writer.
    }
    internal void Accept(long sequence, byte[] plaintext)
    {
        if (plaintext is null || plaintext.Length is < 2 or > GameConnection.MaximumPayload)
            throw new InvalidDataException("Map input exceeds the original native frame bound.");
        var hash = Convert.ToHexString(SHA256.HashData(plaintext));
        lock (gate)
        {
            if (sequence == received && lastHash == hash) return;
            if (ended || IsClosed || !RouteConnected || sequence != received + 1)
                throw new InvalidDataException("Map input changed its exact route or FIFO sequence.");
            if (pending.Count >= 256 || bytes + plaintext.Length > 2 * 1024 * 1024)
                throw new IOException("This Map actor's input budget is full.");
            pending.Enqueue(plaintext.ToArray()); bytes += plaintext.Length; received = sequence; lastHash = hash; available.Release();
        }
    }
    internal void EndInput(long? expectedPrefix = null)
    {
        lock (gate)
        {
            if (expectedPrefix.HasValue && expectedPrefix != received)
                throw new InvalidDataException("Map Close must preserve its real accepted input prefix.");
            if (!ended) { ended = true; available.Release(); }
        }
    }
    public Task HandshakeAsync(CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    public void EnableReceiveQueue(ConnectionInputOptions? options = null)
    {
        lock (gate)
        {
            if (input is not null || IsClosed) throw new InvalidOperationException("Map's one input pump is already installed or closed.");
            input = new(options ?? new(), ReadAsync, Abort);
        }
    }
    private async Task<byte[]?> ReadAsync(Action<int> reserve, CancellationToken cancellationToken)
    {
        while (true)
        {
            await available.WaitAsync(cancellationToken).ConfigureAwait(false); byte[]? value;
            lock (gate)
            {
                if (pending.TryDequeue(out value)) bytes -= value.Length;
                else if (ended) return null;
            }
            if (value is not null) { reserve(value.Length); return value; }
        }
    }
    public async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        var value = await (input ?? throw new InvalidOperationException("Map input pump has not started.")).ReceiveAsync(cancellationToken).ConfigureAwait(false);
        if (value is not null) Interlocked.Increment(ref delivered); return value;
    }
    public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        => SendBatchAsync([payload.ToArray()], cancellationToken);
    public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
    {
        var fixedContext = publication.Value ?? defaultPublication;
        try { output.EnqueueReliableBatchContext(frames, fixedContext.Write, cancellationToken); }
        catch (IOException error) { throw PresentationFailure(error); }
        return Task.CompletedTask;
    }
    public async Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
    {
        var fixedContext = publication.Value ?? defaultPublication;
        try { return await output.EnqueueLossyContext(payload, eligible, (frame, token) => WriteAsync(frame, fixedContext, token), cancellationToken).ConfigureAwait(false); }
        catch (IOException error) { throw PresentationFailure(error); }
        catch (OperationCanceledException error) when (IsClosed) { throw PresentationFailure(error); }
    }
    private Task WriteDefaultAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        => WriteAsync(payload, defaultPublication, cancellationToken);
    private async Task WriteAsync(ReadOnlyMemory<byte> payload, Publication fixedContext, CancellationToken cancellationToken)
        => await WriteBatchAsync([payload.ToArray()], fixedContext.InputPrefix, fixedContext.Completion, cancellationToken).ConfigureAwait(false);
    private async Task WriteBatchAsync(IReadOnlyList<byte[]> frames, long inputPrefix, CommonCompletionProof? completion,
        CancellationToken cancellationToken)
    {
        // Bound each RPC while preserving the original producer context and
        // every native frame. No priority insertion or cross-role grouping.
        for (var offset = 0; offset < frames.Count;)
        {
            var batch = new List<byte[]>(); var bytes = 0;
            while (offset < frames.Count && batch.Count < 64
                && (batch.Count == 0 || bytes + frames[offset].Length <= 32 * 1024))
            { var frame = frames[offset++]; batch.Add(frame); bytes += frame.Length; }
            await WriteGroupAsync(batch.ToArray(), inputPrefix, completion, cancellationToken).ConfigureAwait(false);
        }
    }
    private async Task WriteGroupAsync(byte[][] frames, long inputPrefix, CommonCompletionProof? completion, CancellationToken cancellationToken)
    {
        var sequence = checked(++sent); var root = Guid.NewGuid();
        var request = new MapRouteOutputRequest(Binding, sequence, inputPrefix, frames, true, completion);
        // Only the original writer can advance this sequence. Observation
        // failure does not create another send root or another client route.
        MapRouteOutputResult result;
        while (true)
        {
            try
            {
                result = await context.InvokeAsync<MapRouteOutputRequest, MapRouteOutputResult>(ServiceRpcOperation.MapRouteOutput,
                    root, request, cancellationToken).ConfigureAwait(false); break;
            }
            catch (ServiceRpcException error) when (error.MayHaveExecuted && error.InnerException is OperationCanceledException
                && !cancellationToken.IsCancellationRequested && context.IsConnected)
            { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
        }
        if (result.Binding != Binding || result.SendSequence != sequence)
            throw new InvalidDataException("Original Gateway changed the exact Map output binding or sequence.");
        if (!result.Admitted || !result.Written)
            throw new MapPresentationUnavailableException("Original Gateway cannot deliver the exact Map output prefix.");
    }
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            var sequence = OutputSequence;
            var result = await context.InvokeAsync<MapRouteFlushRequest, MapRouteFlushResult>(ServiceRpcOperation.MapRouteFlush,
                Guid.NewGuid(), new(Binding, sequence), cancellationToken).ConfigureAwait(false);
            if (result.Binding != Binding || result.LastSendSequence != sequence)
                throw new InvalidDataException("Original Gateway changed the exact Map flush binding or sequence.");
            if (!result.Written) throw new MapPresentationUnavailableException("Original Gateway cannot deliver the exact Map flush prefix.");
        }
        catch (IOException error)
        {
            var failure = PresentationFailure(error); RetirePresentation(failure); throw failure;
        }
    }
    private static MapPresentationUnavailableException PresentationFailure(Exception error)
        => error as MapPresentationUnavailableException ?? new("Original Map presentation transport is unavailable.", error);
    internal void RetirePresentation(Exception? reason = null)
        => Abort(PresentationFailure(reason ?? new IOException("Original client connection has closed.")));
    public void Abort(Exception? reason = null)
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        // Output failure retires new transport input, but the original accepted
        // FIFO is still owned and must reach its real per-frame outcome.
        EndInput(); var error = reason ?? new IOException("Original Map route retired.");
        var snapshot = output.Snapshot;
        Console.WriteLine($"Map presentation retired: character={Binding.Owner.Key.CharacterId}; reason={OutputFailureCode(error)}; error={error.GetType().Name}: {error.Message}; groups={snapshot.RetainedGroups}; bytes={snapshot.RetainedBytes}; ageMs={snapshot.OldestAgeMilliseconds}; prefix={OutputSequence}.");
        output.Abort(error);
        if (RouteConnected) _ = NotifyGatewayAbortAsync();
    }
    private static string OutputFailureCode(Exception error)
    {
        var fallback = "presentation-lost";
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
        {
            if (cause is IOException && cause.Message.Contains("maximum age", StringComparison.Ordinal)) return "queue-age";
            if (cause is IOException && cause.Message.Contains("bounded queue", StringComparison.Ordinal)) return "queue-capacity";
            if (cause is OperationCanceledException) fallback = "write-deadline";
            else if (cause is ServiceRpcException rpc) fallback = rpc.MayHaveExecuted ? "rpc-unknown" : "rpc-admission";
        }
        return fallback;
    }
    private async Task NotifyGatewayAbortAsync()
    {
        try
        {
            await context.InvokeAsync<MapRouteAbortRequest, bool>(ServiceRpcOperation.MapRouteAbort, Guid.NewGuid(),
                new(Binding, "Map presentation failed; reconnect through the original retirement route."), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or ServiceRpcException or OperationCanceledException)
        { /* The original service link/route owns its existing disconnect recovery. Never redo business input. */ }
    }
    public ValueTask DisposeAsync() { lock (gate) return new(disposal ??= DisposeCoreAsync()); }
    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); EndInput();
        if (input is not null) await input.DisposeAsync().ConfigureAwait(false);
        try { await output.DisposeAsync().ConfigureAwait(false); }
        catch (IOException) when (IsClosed) { /* Writer joined after an already-known presentation transport failure. */ }
        Interlocked.Exchange(ref closed, 1);
    }
}
