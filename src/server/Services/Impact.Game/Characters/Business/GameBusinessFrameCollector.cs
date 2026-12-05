using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// In-process planning output. It neither advances native cipher state nor owns a
// socket; the fixed frames become visible only through Map's common completion.
internal sealed class GameBusinessFrameCollector : IGameConnection
{
    private readonly List<byte[]> frames = [];
    public byte[][] Frames => frames.Select(frame => frame.ToArray()).ToArray();
    public bool IsClosed => false;
    public Guid Generation => Guid.Empty;
    public ConnectionOutputSnapshot? OutputSnapshot => null;
    public ConnectionInputSnapshot? InputSnapshot => null;
    public Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); frames.Add(payload.ToArray()); return Task.CompletedTask;
    }
    public Task SendBatchAsync(IReadOnlyList<byte[]> values, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested(); frames.AddRange(values.Select(frame => frame.ToArray())); return Task.CompletedTask;
    }
    public Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!eligible()) return Task.FromResult(false);
        frames.Add(payload.ToArray()); return Task.FromResult(true);
    }
    public Task FlushAsync(CancellationToken cancellationToken = default)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    public void Abort(Exception? reason = null) => throw new InvalidOperationException("A fixed frame collector cannot abort transport.", reason);
    public Task HandshakeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) => throw new NotSupportedException();
    public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
}
