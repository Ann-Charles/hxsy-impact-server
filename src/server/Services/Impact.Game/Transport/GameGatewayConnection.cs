using System.Security.Cryptography;
using Impact.Service.Contracts;
using Impact.Service.Transport;
using Impact.Server.Protocol;

namespace Impact.Game;

// Owns plaintext business queues, never a socket or cipher. Eligibility is a
// local writer decision; only the Gateway acknowledges the physical prefix.
internal sealed class GameGatewayConnection : IGameConnection
{
    private readonly object gate = new();
    private readonly Queue<byte[]> inbound = new();
    private readonly SemaphoreSlim available = new(0);
    private readonly ServiceRpcRequestContext context;
    private readonly ConnectionOutputQueue output;
    private ConnectionInputQueue? input;
    private long queuedBytes, receiveSequence, sendSequence;
    private string? lastHash;
    private bool ended;
    private int closed;
    private Task? disposal;
    internal GatewayConnectionIdentity Identity { get; }
    internal bool RouteConnected => context.IsConnected;
    public bool IsClosed => Volatile.Read(ref closed) != 0;
    public Guid Generation => Identity.ConnectionGeneration;
    public ConnectionOutputSnapshot? OutputSnapshot => output.Snapshot;
    public ConnectionInputSnapshot? InputSnapshot => input?.Snapshot;
    internal long LastReceiveSequence { get { lock (gate) return receiveSequence; } }

    internal GameGatewayConnection(GatewayConnectionIdentity identity, ServiceRpcRequestContext context)
    {
        identity.Validate();
        if (identity.Gateway != context.Source || context.Target.Kind != ServiceKind.Game)
            throw new InvalidDataException("The virtual connection differs from its authenticated Gateway/Game route.");
        Identity = identity; this.context = context;
        output = new(new(), WriteAsync, Abort);
    }
    internal void Accept(long sequence, byte[] payload)
    {
        if (payload.Length is < 2 or > GameConnection.MaximumPayload)
            throw new InvalidDataException("The plaintext input exceeds the native frame bound.");
        var hash = Convert.ToHexString(SHA256.HashData(payload));
        lock (gate)
        {
            if (sequence == receiveSequence && lastHash == hash) return;
            if (ended || IsClosed || !RouteConnected || sequence != receiveSequence + 1)
                throw new InvalidDataException("The Gateway input sequence changed or its route has retired.");
            if (inbound.Count >= 64 || queuedBytes + payload.Length > 1024 * 1024)
                throw new IOException("This connection's plaintext input budget is full.");
            inbound.Enqueue(payload.ToArray()); queuedBytes += payload.Length;
            receiveSequence = sequence; lastHash = hash; available.Release();
        }
    }
    internal void EndInput(long? expectedSequence = null)
    {
        lock (gate)
        {
            if (expectedSequence is { } expected && expected != receiveSequence)
                throw new InvalidDataException("Close must retain the actual accepted input prefix.");
            if (!ended) { ended = true; available.Release(); }
        }
    }
    public Task HandshakeAsync(CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null)
    {
        lock (gate)
        {
            if (input is not null || IsClosed) throw new InvalidOperationException("The business receive owner is already installed or closed.");
            input = new(inputOptions ?? new(), ReadAsync, Abort);
        }
    }
    private async Task<byte[]?> ReadAsync(Action<int> reserve, CancellationToken cancellationToken)
    {
        while (true)
        {
            await available.WaitAsync(cancellationToken).ConfigureAwait(false);
            byte[]? value;
            lock (gate)
            {
                if (inbound.TryDequeue(out value)) queuedBytes -= value.Length;
                else if (ended) return null;
            }
            if (value is not null) { reserve(value.Length); return value; }
        }
    }
    public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
        => (input ?? throw new InvalidOperationException("The business receive owner is not installed.")).ReceiveAsync(cancellationToken);
    public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    { output.EnqueueReliable(payload, cancellationToken); return Task.CompletedTask; }
    public Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
    { output.EnqueueReliable(frames, cancellationToken); return Task.CompletedTask; }
    public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
        => output.EnqueueLossy(payload, eligible, cancellationToken);
    private async Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var sequence = checked(++sendSequence);
        var reply = await context.InvokeAsync<GatewayOutputRequest, GatewayOutputResult>(ServiceRpcOperation.GatewayOutput,
            Guid.NewGuid(), new(Identity, sequence, [payload.ToArray()], true), cancellationToken).ConfigureAwait(false);
        if (reply.Connection != Identity || reply.SendSequence != sequence || !reply.Admitted || !reply.Written)
            throw new IOException("The original Gateway did not physically complete this output prefix.");
    }
    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        var sequence = Volatile.Read(ref sendSequence);
        var reply = await context.InvokeAsync<GatewayFlushRequest, GatewayFlushResult>(ServiceRpcOperation.GatewayFlush,
            Guid.NewGuid(), new(Identity, sequence), cancellationToken).ConfigureAwait(false);
        if (reply.Connection != Identity || reply.LastSendSequence != sequence || !reply.Written)
            throw new IOException("The original Gateway flush prefix remains unresolved.");
    }
    internal async Task RetireZoneAsync(GatewayConnectionIdentity target, Guid root, CancellationToken token)
    {
        target.Validate();
        if (target.Endpoint != ClientEndpoint.Zone || target.Gateway != Identity.Gateway || root == Guid.Empty)
            throw new InvalidDataException("Takeover must retain the exact authenticated original Gateway/Zone route.");
        if (!await context.InvokeAsync<GatewayAbortRequest, bool>(ServiceRpcOperation.GatewayAbort, root,
            new(target, "Confirmed second character selection; retire the exact old Zone normally."), token).ConfigureAwait(false))
            throw new IOException("Original Gateway did not accept the exact Zone retirement.");
    }

    public void Abort(Exception? reason = null)
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        EndInput(); var failure = reason ?? new IOException("The virtual game route closed.");
        input?.Abort(failure); output.Abort(failure);
        _ = CloseGatewayAsync();
    }
    private async Task CloseGatewayAsync()
    {
        try
        {
            await context.InvokeAsync<GatewayAbortRequest, bool>(ServiceRpcOperation.GatewayAbort, Guid.NewGuid(),
                new(Identity, "The compatibility route has retired."), CancellationToken.None).ConfigureAwait(false);
        }
        catch (IOException) { /* Retired route cannot be replayed onto another Gateway instance. */ }
    }
    public ValueTask DisposeAsync()
    { lock (gate) return new(disposal ??= DisposeCoreAsync()); }
    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); EndInput();
        if (input is not null) await input.DisposeAsync().ConfigureAwait(false);
        await output.DisposeAsync().ConfigureAwait(false);
        Interlocked.Exchange(ref closed, 1);
        await CloseGatewayAsync().ConfigureAwait(false);
    }
}
