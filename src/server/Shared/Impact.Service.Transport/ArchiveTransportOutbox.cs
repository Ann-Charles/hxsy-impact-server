using Impact.Service.Transport;

namespace Impact.Persistence.Contracts;

// Archive v2 adapter over the one shared bounded FIFO/fair writer. Its envelope,
// payload limits and control/data physical-channel selection stay unchanged.
public sealed class ArchiveTransportOutbox : IAsyncDisposable
{
    private sealed class Frames(ArchiveFrozenMessage message, ArchiveProtocolLimits limits) : IFrozenTransportMessage<ArchiveEnvelope>
    {
        public long PayloadBytes => message.PayloadBytes;
        public int FrameCount => message.FrameCount;
        public ArchiveEnvelope Frame(int index) => message.Frame(index, limits);
    }
    private readonly ArchiveProtocolLimits limits;
    private readonly FairTransportOutbox<ArchiveEnvelope> output;
    public ArchiveTransportOutbox(ArchiveProtocolLimits limits, Func<ArchiveEnvelope, CancellationToken, Task> write,
        Action<Exception> transportFailed, int maximumRequests = 512, long maximumBytes = 128L * 1024 * 1024,
        int writeTimeoutMilliseconds = 10000)
    {
        limits.Validate(); this.limits = limits;
        output = new(write, transportFailed, maximumRequests, maximumBytes, writeTimeoutMilliseconds);
    }
    public bool TryEnqueue(ArchiveFrozenMessage message, string routingOwner, Action? started = null, Action<Exception>? failed = null)
        => output.TryEnqueue(new Frames(message, limits), routingOwner, started, failed);
    public void Abort(Exception error) => output.Abort(error);
    public Task FlushAcceptedPrefixAsync(CancellationToken cancellationToken = default) => output.FlushAcceptedPrefixAsync(cancellationToken);
    public Task DrainAsync(int timeoutMilliseconds, CancellationToken cancellationToken = default) => output.DrainAsync(timeoutMilliseconds, cancellationToken);
    public ValueTask DisposeAsync() => output.DisposeAsync();
}
