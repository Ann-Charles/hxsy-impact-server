namespace Impact.Server.Protocol;

// Business code owns immutable plaintext frames. Only Gateway's concrete
// GameConnection owns an external socket and advances its RC4 state.
public interface IGameConnection : IAsyncDisposable
{
    bool IsClosed { get; }
    Guid Generation { get; }
    ConnectionOutputSnapshot? OutputSnapshot { get; }
    ConnectionInputSnapshot? InputSnapshot { get; }
    Task HandshakeAsync(CancellationToken cancellationToken);
    void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null);
    Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken);
    Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken);
    Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken);
    Task FlushAsync(CancellationToken cancellationToken = default);
    Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken);
    void Abort(Exception? reason = null);
}
