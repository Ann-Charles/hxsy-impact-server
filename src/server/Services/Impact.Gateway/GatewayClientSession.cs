using System.Buffers.Binary;
using System.Security.Cryptography;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Gateway;

internal sealed class GatewayClientSession : IAsyncDisposable
{
    private sealed record Output(GatewayOutputRequest Request, string Hash, TaskCompletionSource<GatewayOutputResult> Completed);
    private readonly object gate = new();
    private readonly SortedDictionary<long, Output> pending = new();
    private readonly Dictionary<long, string> acceptedHashes = new();
    private readonly Queue<long> acceptedOrder = new();
    private readonly SemaphoreSlim ready = new(0);
    private readonly CancellationTokenSource outputStopped = new();
    private readonly CancellationTokenSource inputStopped = new();
    private readonly GatewayApplicationConfiguration options;
    private readonly Task writer;
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource inputPrefixChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long retainedBytes;
    private long acceptedSend;
    private bool closed;
    private Task? stoppedInput;
    public GatewayConnectionIdentity Identity { get; }
    public GameConnection Connection { get; }
    public CancellationToken InputStopped => inputStopped.Token;
    public long ReceivedSequence { get; set; }
    public long AcceptedReceiveSequence { get; set; }
    public MapRouteAdmission? MapAdmission { get; set; }
    public Guid? ZoneEntryRequestId { get; set; }
    public Guid MapOpenRequestId { get; } = Guid.NewGuid();
    public bool MapOpened { get; set; }
    public Guid? MapLinkGeneration { get; set; }
    public volatile bool MapLinkLost;
    public Guid? OutstandingInputRequestId { get; set; }
    public long OutstandingInputSequence { get; set; }
    public ServiceRpcClient? LoginClient { get; set; }
    public bool BackendOpened { get; set; }
    public Guid? BackendLinkGeneration { get; set; }
    public volatile bool BackendLinkLost;
    public volatile bool Finalized;
    public volatile int Unresolved;
    public Guid CloseRequestId { get; } = Guid.NewGuid();
    public GatewayClientSession(GatewayConnectionIdentity identity, GameConnection connection, GatewayApplicationConfiguration options)
    { Identity = identity; Connection = connection; this.options = options; writer = OutputLoopAsync(); }
    public void ConfirmInputPrefix(long sequence)
    {
        lock (gate)
        {
            if (sequence < AcceptedReceiveSequence || sequence > ReceivedSequence)
                throw new InvalidDataException("A confirmed input prefix must preserve the original received sequence.");
            AcceptedReceiveSequence = sequence;
            var previous = inputPrefixChanged; inputPrefixChanged = new(TaskCreationOptions.RunContinuationsAsynchronously); previous.TrySetResult();
        }
    }
    public async Task WaitForInputPrefixAsync(long prefix, CancellationToken token)
    {
        if (prefix < 0 || prefix > ReceivedSequence) throw new InvalidDataException("Output cannot depend on a future or negative client input.");
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (closed || Connection.IsClosed) throw new IOException("A retired route cannot publish an unresolved input dependency.");
                if (AcceptedReceiveSequence >= prefix) return;
                wait = inputPrefixChanged.Task;
            }
            await wait.WaitAsync(token).ConfigureAwait(false);
        }
    }
    public Task<GatewayOutputResult> OutputAsync(GatewayOutputRequest request, string? fixedMetadataHash = null)
    {
        request.Connection.Validate();
        if (request.Connection != Identity || request.SendSequence <= 0 || request.PlaintextFrames.Length is < 1 or > 4096
            || request.PlaintextFrames.Any(frame => frame is null || frame.Length is < 2 or > GameConnection.MaximumPayload))
            throw new InvalidDataException("Gateway output changed its exact connection or frame group.");
        var bytes = request.PlaintextFrames.Sum(frame => frame.LongLength + 2);
        var hash = FrameHash(request, fixedMetadataHash);
        lock (gate)
        {
            if (closed || Connection.IsClosed) throw new IOException("The exact Gateway client route has closed.");
            if (acceptedHashes.TryGetValue(request.SendSequence, out var original))
            {
                if (original != hash) throw new InvalidDataException("A Gateway output sequence changed its original fixed frames.");
                return ObserveAlreadyAcceptedAsync(request);
            }
            if (pending.TryGetValue(request.SendSequence, out var current))
            {
                if (current.Hash != hash) throw new InvalidDataException("An outstanding Gateway output sequence changed content.");
                return current.Completed.Task;
            }
            if (request.SendSequence <= acceptedSend || request.SendSequence > acceptedSend + options.MaximumOutputGroupsPerConnection
                || pending.Count >= options.MaximumOutputGroupsPerConnection || bytes > options.MaximumOutputBytesPerConnection - retainedBytes)
                throw new IOException("Gateway output sequence or per-connection retained budget is unavailable.");
            var completion = new TaskCompletionSource<GatewayOutputResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending.Add(request.SendSequence, new(request, hash, completion)); retainedBytes += bytes; ready.Release();
            return completion.Task;
        }
    }
    private async Task<GatewayOutputResult> ObserveAlreadyAcceptedAsync(GatewayOutputRequest request)
    {
        await Task.Yield();
        if (request.RequireWritten) await Connection.FlushAsync().ConfigureAwait(false);
        return new(Identity, request.SendSequence, true, request.RequireWritten);
    }
    private async Task OutputLoopAsync()
    {
        Output? writing = null;
        try
        {
            while (true)
            {
                await ready.WaitAsync(outputStopped.Token).ConfigureAwait(false);
                while (true)
                {
                    Output? next;
                    lock (gate) pending.TryGetValue(acceptedSend + 1, out next);
                    if (next is null) break;
                    writing = next;
                    await Connection.SendBatchAsync(next.Request.PlaintextFrames, outputStopped.Token).ConfigureAwait(false);
                    lock (gate)
                    {
                        acceptedSend = next.Request.SendSequence; pending.Remove(acceptedSend);
                        retainedBytes -= next.Request.PlaintextFrames.Sum(frame => frame.LongLength + 2);
                        while (acceptedOrder.Count >= 256) acceptedHashes.Remove(acceptedOrder.Dequeue());
                        acceptedHashes[acceptedSend] = next.Hash; acceptedOrder.Enqueue(acceptedSend);
                        var previous = changed; changed = new(TaskCreationOptions.RunContinuationsAsynchronously); previous.TrySetResult();
                    }
                    if (next.Request.RequireWritten) await Connection.FlushAsync(outputStopped.Token).ConfigureAwait(false);
                    next.Completed.TrySetResult(new(Identity, next.Request.SendSequence, true, next.Request.RequireWritten));
                    writing = null;
                }
            }
        }
        catch (Exception error)
        {
            if (!outputStopped.IsCancellationRequested) Connection.Abort(error);
            Output[] remaining; lock (gate) { closed = true; remaining = pending.Values.ToArray(); pending.Clear(); retainedBytes = 0; changed.TrySetResult(); inputPrefixChanged.TrySetResult(); }
            foreach (var output in remaining) output.Completed.TrySetResult(new(Identity, output.Request.SendSequence, false, false));
            if (writing is not null) writing.Completed.TrySetResult(new(Identity, writing.Request.SendSequence,
                writing.Request.SendSequence <= acceptedSend, false));
        }
    }
    public async Task<GatewayFlushResult> FlushAsync(GatewayFlushRequest request, CancellationToken token)
    {
        if (request.Connection != Identity || request.LastSendSequence < 0) throw new InvalidDataException("Gateway flush changed its connection or prefix.");
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (closed || Connection.IsClosed) throw new IOException("Gateway output prefix cannot complete on a retired connection.");
                if (acceptedSend >= request.LastSendSequence) break;
                wait = changed.Task;
            }
            await wait.WaitAsync(token).ConfigureAwait(false);
        }
        await Connection.FlushAsync(token).ConfigureAwait(false);
        return new(Identity, request.LastSendSequence, true);
    }
    public Task StopInputAsync()
    {
        lock (gate) return stoppedInput ??= StopInputCoreAsync();
    }
    private async Task StopInputCoreAsync()
    {
        await Task.Yield(); inputStopped.Cancel();
        lock (gate)
        { var previous = inputPrefixChanged; inputPrefixChanged = new(TaskCreationOptions.RunContinuationsAsynchronously); previous.TrySetResult(); }
        await Connection.StopReceivingAsync().ConfigureAwait(false);
    }
    private static string FrameHash(GatewayOutputRequest request, string? fixedMetadataHash)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> size = stackalloc byte[4];
        hash.AppendData([request.RequireWritten ? (byte)1 : (byte)0]);
        if (fixedMetadataHash is not null) hash.AppendData(System.Text.Encoding.ASCII.GetBytes(fixedMetadataHash));
        foreach (var frame in request.PlaintextFrames) { BinaryPrimitives.WriteInt32LittleEndian(size, frame.Length); hash.AppendData(size); hash.AppendData(frame); }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    public async ValueTask DisposeAsync()
    {
        await StopInputAsync().ConfigureAwait(false);
        lock (gate) { closed = true; inputPrefixChanged.TrySetResult(); }
        outputStopped.Cancel(); ready.Release(); await writer.ConfigureAwait(false);
        await Connection.DisposeAsync().ConfigureAwait(false);
    }
}
