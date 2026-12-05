using System.Diagnostics;

namespace Impact.Server.Protocol;

public sealed record ConnectionInputOptions(int MaximumFrames = 64, long MaximumBytes = 1024 * 1024,
    int StopTimeoutMilliseconds = 5000)
{
    internal void Validate()
    {
        if (MaximumFrames is < 1 or > 4096 || MaximumBytes is < 65537 or > 64 * 1024 * 1024
            || StopTimeoutMilliseconds is < 1 or > 60000)
            throw new ArgumentOutOfRangeException(nameof(ConnectionInputOptions));
    }
}

public sealed record ConnectionInputSnapshot(int RetainedFrames, long RetainedBytes, long OldestAgeMilliseconds,
    long ReceivedSequence, long DeliveredSequence, bool Reading, bool EndOfStream, string? Failure);

// A single background read/decrypt pump owns the socket's receive RC4. The
// gameplay owner consumes its bounded FIFO without controlling partial reads.
internal sealed class ConnectionInputQueue : IAsyncDisposable
{
    private sealed record Frame(long Sequence, byte[] Payload, long Bytes, long ReceivedAt);

    private readonly object gate = new();
    private readonly Queue<Frame> pending = new();
    private readonly CancellationTokenSource stopping = new();
    private readonly ConnectionInputOptions options;
    private readonly Func<Action<int>, CancellationToken, Task<byte[]?>> read;
    private readonly Action<Exception> closeTransport;
    private readonly Task pump;
    private TaskCompletionSource changed = NewSignal();
    private Frame? delivered;
    private long readingBytes;
    private int retainedFrames;
    private long retainedBytes;
    private long receivedSequence;
    private long deliveredSequence;
    private bool consuming;
    private bool stopped;
    private bool endOfStream;
    private Exception? failure;

    internal ConnectionInputQueue(ConnectionInputOptions options,
        Func<Action<int>, CancellationToken, Task<byte[]?>> read, Action<Exception> closeTransport)
    {
        options.Validate();
        this.options = options;
        this.read = read;
        this.closeTransport = closeTransport;
        pump = PumpAsync();
    }

    internal ConnectionInputSnapshot Snapshot
    {
        get
        {
            lock (gate)
            {
                var oldest = delivered ?? (pending.TryPeek(out var first) ? first : null);
                return new(retainedFrames, retainedBytes, oldest is null ? 0
                    : (long)Stopwatch.GetElapsedTime(oldest.ReceivedAt).TotalMilliseconds,
                    receivedSequence, deliveredSequence, readingBytes != 0, endOfStream, failure?.Message);
            }
        }
    }

    internal async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (consuming) throw new InvalidOperationException("Only one consumer can receive game frames.");
            RequireHealthyUnderGate();
            consuming = true;
            // The host has finished the prior frame before asking for another.
            // Count its retained payload until this point, not just while queued.
            if (delivered is { } previous)
            {
                retainedFrames--;
                retainedBytes -= previous.Bytes;
                delivered = null;
            }
        }
        try
        {
            while (true)
            {
                Task wakeup;
                lock (gate)
                {
                    RequireHealthyUnderGate();
                    cancellationToken.ThrowIfCancellationRequested();
                    if (pending.TryDequeue(out var frame))
                    {
                        delivered = frame;
                        deliveredSequence = frame.Sequence;
                        return frame.Payload;
                    }
                    if (endOfStream) return null;
                    wakeup = changed.Task;
                }
                await wakeup.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally { lock (gate) consuming = false; }
    }

    private async Task PumpAsync()
    {
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                var payload = await read(ReserveFrame, stopping.Token).WaitAsync(stopping.Token).ConfigureAwait(false);
                lock (gate)
                {
                    if (stopped) return;
                    if (payload is null)
                    {
                        if (readingBytes != 0) throw new InvalidDataException("Game frame ended after reserving a payload.");
                        endOfStream = true;
                        SignalUnderGate();
                        return;
                    }
                    if (readingBytes != payload.Length + 2L + 64)
                        throw new InvalidDataException("Game receive frame does not match its reserved capacity.");
                    pending.Enqueue(new(checked(++receivedSequence), payload, readingBytes, Stopwatch.GetTimestamp()));
                    readingBytes = 0; // Reservation transfers to the immutable queued frame.
                    SignalUnderGate();
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        catch (Exception error) { Abort(error); }
        finally
        {
            lock (gate)
            {
                if (readingBytes != 0)
                {
                    retainedFrames--;
                    retainedBytes -= readingBytes;
                    readingBytes = 0;
                }
                SignalUnderGate();
            }
        }
    }

    // Called after the fixed two-byte wire header has been read and validated,
    // before allocating or decrypting the announced payload. A full FIFO never
    // drops or overwrites a reliable frame to make the next frame fit.
    private void ReserveFrame(int payloadLength)
    {
        var bytes = payloadLength + 2L + 64;
        lock (gate)
        {
            RequireHealthyUnderGate();
            if (readingBytes != 0) throw new InvalidOperationException("Concurrent game frame reservations are forbidden.");
            if (retainedFrames >= options.MaximumFrames || bytes > options.MaximumBytes - retainedBytes)
                throw new IOException("Game input exceeded this connection's bounded reliable FIFO.");
            retainedFrames++;
            retainedBytes += bytes;
            readingBytes = bytes;
        }
    }

    internal void Abort(Exception error)
    {
        lock (gate)
        {
            if (failure is not null || stopped) return;
            failure = error;
            stopped = true;
            ClearQueuedUnderGate();
            SignalUnderGate();
        }
        stopping.Cancel();
        closeTransport(error);
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            stopped = true;
            ClearQueuedUnderGate();
            SignalUnderGate();
        }
        stopping.Cancel();
        try { await pump.WaitAsync(TimeSpan.FromMilliseconds(options.StopTimeoutMilliseconds)).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            // Record the unresolved read without waiting forever or starting a
            // replacement reader. GameConnection closes its stream after drain.
            lock (gate)
            {
                failure ??= new IOException("Game input pump shutdown timed out.");
                SignalUnderGate();
            }
        }
    }

    private void ClearQueuedUnderGate()
    {
        while (pending.TryDequeue(out var frame))
        {
            retainedFrames--;
            retainedBytes -= frame.Bytes;
        }
        if (delivered is { } current)
        {
            retainedFrames--;
            retainedBytes -= current.Bytes;
            delivered = null;
        }
    }

    private void RequireHealthyUnderGate()
    {
        if (failure is not null) throw new IOException("The game receive transport has closed.", failure);
        if (stopped) throw new IOException("The game input is stopped.");
    }
    private void SignalUnderGate()
    {
        var previous = changed;
        changed = NewSignal();
        previous.TrySetResult();
    }
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
