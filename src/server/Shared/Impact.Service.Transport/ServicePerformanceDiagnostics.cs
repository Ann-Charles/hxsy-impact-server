using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;

namespace Impact.Service.Transport;

// Explicit development sampling only. Keys are closed stage/operation names,
// never request IDs or payload values. No timer, job or business state is owned.
public static class ServicePerformanceDiagnostics
{
    public static bool Enabled { get; } = Environment.GetEnvironmentVariable("IMPACT_PERF_DIAGNOSTICS") == "1";
    private sealed class Bucket
    {
        internal readonly object Gate = new();
        internal long WindowStarted = Stopwatch.GetTimestamp();
        internal long NextEmission;
        internal long CompletedWorkItems = ThreadPool.CompletedWorkItemCount;
        internal long Count, Bytes, MaximumBytes;
        internal Guid SlowestRequest;
        internal double Slowest;
        internal readonly Dictionary<string, (double Sum, double Maximum)> Metrics = new(StringComparer.Ordinal);
    }
    private static readonly ConcurrentDictionary<(string Stage, string Operation, string? Scope), Bucket> buckets = new();
    public static long Timestamp() => Enabled ? Stopwatch.GetTimestamp() : 0;
    public static double ElapsedMilliseconds(long timestamp)
        => timestamp == 0 ? 0 : Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;

    // Values carry their unit in the name (normally Ms; counters retain Count).
    // One line per bucket/second, or the first >=100ms sample, then coalesced.
    public static void Record(string stage, string operation, Guid requestId, long bytes,
        (string Name, double Value)[] metrics, string? scope = null)
    {
        if (!Enabled) return;
        try
        {
            var bucket = buckets.GetOrAdd((stage, operation, scope), _ => new());
            object? sample = null;
            lock (bucket.Gate)
            {
                var now = Stopwatch.GetTimestamp();
                bucket.Count++; bucket.Bytes += bytes; bucket.MaximumBytes = Math.Max(bucket.MaximumBytes, bytes);
                var maximum = 0d;
                foreach (var (name, value) in metrics)
                {
                    var previous = bucket.Metrics.GetValueOrDefault(name);
                    bucket.Metrics[name] = (previous.Sum + value, Math.Max(previous.Maximum, value));
                    if (name.EndsWith("Ms", StringComparison.Ordinal) && name != "readWaitMs") maximum = Math.Max(maximum, value);
                }
                if (maximum >= bucket.Slowest) { bucket.Slowest = maximum; bucket.SlowestRequest = requestId; }
                var windowMs = Stopwatch.GetElapsedTime(bucket.WindowStarted, now).TotalMilliseconds;
                if (now < bucket.NextEmission || maximum < 100 && windowMs < 1000) return;
                var completed = ThreadPool.CompletedWorkItemCount;
                sample = new
                {
                    at = DateTimeOffset.UtcNow, stage, operation, scope, requestId = bucket.SlowestRequest,
                    count = bucket.Count, windowMs, averageBytes = bucket.Bytes / bucket.Count, maximumBytes = bucket.MaximumBytes,
                    metrics = bucket.Metrics.ToDictionary(value => value.Key,
                        value => new { average = value.Value.Sum / bucket.Count, maximum = value.Value.Maximum }),
                    threadPoolQueue = ThreadPool.PendingWorkItemCount, threadPoolThreads = ThreadPool.ThreadCount,
                    threadPoolCompleted = completed, threadPoolCompletedDelta = completed - bucket.CompletedWorkItems,
                    gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2),
                    allocatedBytes = GC.GetTotalAllocatedBytes(precise: false),
                    gcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds,
                    monitorContentions = Monitor.LockContentionCount
                };
                bucket.Count = bucket.Bytes = bucket.MaximumBytes = 0; bucket.Slowest = 0;
                bucket.SlowestRequest = Guid.Empty; bucket.Metrics.Clear(); bucket.CompletedWorkItems = completed;
                bucket.WindowStarted = now; bucket.NextEmission = now + Stopwatch.Frequency;
            }
            // Formatting and Console's own writer gate are outside the bucket.
            Console.WriteLine("perf_diag " + JsonSerializer.Serialize(sample));
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        { /* Diagnostics cannot change transport/business completion. */ }
    }
}

internal interface ITransportDiagnosticIdentity
{
    string DiagnosticOperation { get; }
    Guid DiagnosticRequestId { get; }
}
