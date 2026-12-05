using System.Diagnostics;
using System.Threading.Channels;

namespace Impact.Server.Hosting;

// Lossy, bounded per login peer. One slow socket cannot stall another recipient
// or the sender's Zone receive loop. No WAL, asset barrier or guaranteed drain.
internal sealed class ChatDeliveryQueue
{
    private sealed record Pending(ChatDelivery Delivery, long EnqueuedAt);
    private readonly Channel<Pending> pending;
    private readonly Func<ChatDelivery, CancellationToken, Task<bool>> deliver;
    private readonly CancellationTokenSource shutdown = new();
    private int stopped;
    private long dropped;
    internal long Dropped => Interlocked.Read(ref dropped);
    internal Task Completion { get; }

    internal ChatDeliveryQueue(Func<ChatDelivery, CancellationToken, Task<bool>> deliver, int capacity = 64)
    {
        this.deliver = deliver;
        pending = Channel.CreateBounded<Pending>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });
        Completion = Task.Run(RunAsync);
    }

    internal bool TryEnqueue(ChatDelivery delivery)
    {
        if (Volatile.Read(ref stopped) == 0 && pending.Writer.TryWrite(new(delivery, Stopwatch.GetTimestamp()))) return true;
        Interlocked.Increment(ref dropped);
        return false;
    }

    internal void Stop()
    {
        if (Interlocked.Exchange(ref stopped, 1) != 0) return;
        pending.Writer.TryComplete();
        shutdown.Cancel();
        _ = Completion.ContinueWith(_ => shutdown.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private async Task RunAsync()
    {
        try
        {
            await foreach (var delivery in pending.Reader.ReadAllAsync(shutdown.Token))
            {
                if (shutdown.IsCancellationRequested) break;
                if (Stopwatch.GetElapsedTime(delivery.EnqueuedAt) > TimeSpan.FromSeconds(10))
                {
                    Interlocked.Increment(ref dropped);
                    continue;
                }
                try
                {
                    if (!await deliver(delivery.Delivery, shutdown.Token)) Interlocked.Increment(ref dropped);
                }
                catch (IOException) { Interlocked.Increment(ref dropped); }
                catch (System.Net.Sockets.SocketException) { Interlocked.Increment(ref dropped); }
                catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { break; }
                catch (Exception error)
                {
                    Interlocked.Increment(ref dropped);
                    Console.WriteLine($"[{DateTimeOffset.Now:O}] chat delivery dropped: {error.GetType().Name}");
                }
            }
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        finally
        {
            Interlocked.Exchange(ref stopped, 1);
            pending.Writer.TryComplete();
            while (pending.Reader.TryRead(out _)) Interlocked.Increment(ref dropped);
        }
    }
}
