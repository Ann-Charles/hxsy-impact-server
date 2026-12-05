using System.Collections.Concurrent;
using Impact.Server.Hosting;

internal static class SceneTickSchedulerTests
{
    // Pending concentrated validation: pure scheduler, no database fixtures.
    internal static async Task Run()
    {
        var slow = new object(); var healthy = new object();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var healthyTwice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = new ConcurrentQueue<Exception>();
        int slowCalls = 0, healthyCalls = 0;
        await using var scheduler = new SceneTickScheduler<object>(_ => TimeSpan.FromMilliseconds(10), scene =>
        {
            if (ReferenceEquals(scene, slow))
            {
                Interlocked.Increment(ref slowCalls); entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new Exception("Slow scene release timed out.");
            }
            else if (Interlocked.Increment(ref healthyCalls) >= 2) healthyTwice.TrySetResult();
        }, (_, error) => errors.Enqueue(error), CancellationToken.None);
        Task? draining = null;
        try
        {
            Require(scheduler.EnsureStarted(slow) && scheduler.EnsureStarted(healthy) && !scheduler.EnsureStarted(slow)
                && scheduler.WorkerCount == 2, "Duplicate scene registration created another worker.");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            await healthyTwice.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Require(Volatile.Read(ref slowCalls) == 1 && healthyCalls >= 2,
                "Slow scene overlapped itself or stopped the healthy scene's next round.");
            draining = scheduler.DisposeAsync().AsTask();
            Require(!draining.IsCompleted, "Shutdown abandoned an in-progress scene callback.");
        }
        finally { release.Set(); }
        await draining!.WaitAsync(TimeSpan.FromSeconds(2));
        var finalHealthy = Volatile.Read(ref healthyCalls);
        await Task.Delay(40);
        Require(scheduler.WorkerCount == 0 && slowCalls == 1 && healthyCalls == finalHealthy && errors.IsEmpty,
            "Cancelled scene timers continued dispatching or retained workers.");

        var broken = new object(); var survivor = new object();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var survived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int failures = 0, survivingCalls = 0;
        await using var faults = new SceneTickScheduler<object>(_ => TimeSpan.FromMilliseconds(10), scene =>
        {
            if (ReferenceEquals(scene, broken)) throw new InvalidDataException("synthetic uncertain cut");
            if (Interlocked.Increment(ref survivingCalls) >= 2) survived.TrySetResult();
        }, (_, _) => { Interlocked.Increment(ref failures); failed.TrySetResult(); }, CancellationToken.None);
        faults.EnsureStarted(broken); faults.EnsureStarted(survivor);
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await survived.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Require(failures == 1 && !faults.EnsureStarted(broken),
            "A failed scene was silently restarted or took down another scene.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new Exception(message); }
}
