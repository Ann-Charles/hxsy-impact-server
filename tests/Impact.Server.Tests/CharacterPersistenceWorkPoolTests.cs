using System.Collections.Concurrent;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;

internal static class CharacterPersistenceWorkPoolTests
{
    internal static async Task Run()
    {
        await BusyRoleDoesNotOccupyWorker();
        await BackgroundQueueAgeDoesNotConsumeAttemptBudget();
        await ExpiredOrCancelledFollowersNeverExecute();
        await ShutdownBoundsRetryWithoutInterruptingRunningCommit();
        await CallerShutdownDeadlineDoesNotRestartDrainBudget();
        await RetryClassifierDoesNotHoldSchedulerGate();
    }

    private static async Task BusyRoleDoesNotOccupyWorker()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 1, foregroundWorkers: 0,
            timeoutMilliseconds: 150, attemptTimeoutMilliseconds: 500);
        var firstAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allow = 0;
        var order = new ConcurrentQueue<string>();
        long firstDeadline = 0, latestDeadline = 0;
        var asset = pool.Queue(1, false, () =>
        {
            var attempt = CharacterPersistenceWorkPool.CurrentAttempt!;
            Require(attempt.CharacterId == 1 && attempt.WorkClass == PostgresWorkClass.Background,
                "A retry lost its original role or database lane.");
            Interlocked.CompareExchange(ref firstDeadline, attempt.DeadlineTick, 0);
            Interlocked.Exchange(ref latestDeadline, attempt.DeadlineTick);
            firstAttempt.TrySetResult();
            if (Volatile.Read(ref allow) == 0) throw new CharacterPersistenceBusyException("held role row");
            order.Enqueue("asset"); return 1;
        }, "frozen-asset");
        await firstAttempt.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var health = pool.Queue(1, false, () => { order.Enqueue("health"); return 2; },
            "same-role-health", PostgresWorkClass.Health);
        var other = pool.Queue(2, false, () => 3, "other-role-health", PostgresWorkClass.Health);
        Require(await other.WaitAsync(TimeSpan.FromSeconds(2)) == 3 && !asset.IsCompleted && !health.IsCompleted,
            "A busy role occupied the sole worker, or its HP overtook its frozen asset save.");
        await Task.Delay(300);
        Require(!asset.IsCompleted && !health.IsCompleted && pool.Snapshot().RetryCount > 0
            && Interlocked.Read(ref latestDeadline) > Interlocked.Read(ref firstDeadline),
            "A background retry inherited its old queue deadline or lost accepted work at the foreground cutoff.");
        Volatile.Write(ref allow, 1);
        await Task.WhenAll(asset, health).WaitAsync(TimeSpan.FromSeconds(2));
        Require(order.SequenceEqual(["asset", "health"]), "Role FIFO changed across a busy retry.");
    }

    private static async Task BackgroundQueueAgeDoesNotConsumeAttemptBudget()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 1, foregroundWorkers: 0,
            timeoutMilliseconds: 100, attemptTimeoutMilliseconds: 1000);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocker = pool.Queue(1, false, () => { entered.TrySetResult(); release.Wait(); return 1; });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var order = new ConcurrentQueue<string>();
        long remainingBudget = 0;
        var saved = pool.Queue(2, false, () =>
        {
            remainingBudget = CharacterPersistenceWorkPool.CurrentAttempt!.DeadlineTick - Environment.TickCount64;
            order.Enqueue("asset"); return 2;
        }, "queued-asset");
        var health = pool.Queue(2, false, () => { order.Enqueue("health"); return 3; }, "queued-health", PostgresWorkClass.Health);
        try
        {
            await Task.Delay(250);
            var snapshot = pool.Snapshot();
            Require(!saved.IsCompleted && !health.IsCompleted && !blocker.IsCompleted
                && snapshot.BackgroundQueued == 2 && snapshot.Running == 1 && snapshot.OldestQueuedMilliseconds >= 100,
                "An admitted background save expired while waiting for a worker or its own role predecessor.");
        }
        finally { release.Set(); }
        await Task.WhenAll(blocker, saved, health).WaitAsync(TimeSpan.FromSeconds(2));
        Require(remainingBudget is > 0 and <= 1000 && order.SequenceEqual(["asset", "health"]),
            "The delayed background save received an expired database-attempt budget or violated role FIFO.");
        Require(pool.Snapshot() is { Admitted: 0, CompletedCount: 3, FailedCount: 0 },
            "Completed background work retained scheduler capacity.");
    }

    private static async Task ExpiredOrCancelledFollowersNeverExecute()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 1, foregroundWorkers: 1, timeoutMilliseconds: 150);
        using var release = new ManualResetEventSlim();
        using var cancelled = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var running = pool.Queue(1, false, () =>
        {
            entered.TrySetResult(); release.Wait(); return true;
        }, "already-running");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var expired = pool.Queue(1, true, () => Interlocked.Increment(ref calls), "expired-foreground-follower");
        var stopped = pool.Queue(2, false, () => Interlocked.Increment(ref calls), "cancelled-role",
            cancellationToken: cancelled.Token);
        cancelled.Cancel();
        try
        {
            try { await expired.WaitAsync(TimeSpan.FromSeconds(2)); throw new InvalidOperationException("Expired work succeeded."); }
            catch (TimeoutException error) when (error.Message.Contains("character=1", StringComparison.Ordinal)) { }
            try { await stopped.WaitAsync(TimeSpan.FromSeconds(2)); throw new InvalidOperationException("Cancelled work succeeded."); }
            catch (OperationCanceledException) { }
            Require(!running.IsCompleted && calls == 0,
                "Queue expiry interrupted an already-running transaction or ran an expired follower.");
        }
        finally { release.Set(); }
        Require(await running.WaitAsync(TimeSpan.FromSeconds(2)), "The already-running commit lost its result.");
        await pool.Queue(3, false, () => true, "drained-after-expiry").WaitAsync(TimeSpan.FromSeconds(2));
        Require(calls == 0, "An expired/cancelled request ran after the earlier transaction completed.");
    }

    private static async Task ShutdownBoundsRetryWithoutInterruptingRunningCommit()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 2, foregroundWorkers: 0,
            timeoutMilliseconds: 100, shutdownTimeoutMilliseconds: 100);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = pool.Queue(1, false, () => { entered.TrySetResult(); release.Wait(); return 7; }, "committing");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var busy = pool.Queue<int>(2, false, () => throw new CharacterPersistenceBusyException("held row"), "shutdown-busy");
        var shutdown = pool.DisposeAsync().AsTask();
        try
        {
            try { await busy.WaitAsync(TimeSpan.FromSeconds(2)); throw new InvalidOperationException("Busy shutdown work succeeded."); }
            catch (TimeoutException error) when (error.Message.Contains("shutdown drain", StringComparison.Ordinal)) { }
            Require(!running.IsCompleted && !shutdown.IsCompleted,
                "Shutdown declared an already-running commit failed before its actual outcome.");
        }
        finally { release.Set(); }
        Require(await running.WaitAsync(TimeSpan.FromSeconds(2)) == 7, "Shutdown discarded the actual running commit result.");
        await shutdown.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static async Task CallerShutdownDeadlineDoesNotRestartDrainBudget()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 1, foregroundWorkers: 0,
            shutdownTimeoutMilliseconds: 10000);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var running = pool.Queue(1, false, () => { entered.TrySetResult(); release.Wait(); return 7; }, "committing");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var queued = pool.Queue(2, false, () => Interlocked.Increment(ref calls), "shutdown-queued");
        var shutdown = pool.DisposeAsync(Environment.TickCount64 - 1).AsTask();
        try
        {
            try { await queued.WaitAsync(TimeSpan.FromSeconds(2)); throw new InvalidOperationException("Expired shutdown work succeeded."); }
            catch (TimeoutException error) when (error.Message.Contains("shutdown drain", StringComparison.Ordinal)) { }
            Require(calls == 0 && !running.IsCompleted && !shutdown.IsCompleted,
                "Shutdown restarted its drain budget or fabricated a running transaction outcome.");
        }
        finally { release.Set(); }
        Require(await running.WaitAsync(TimeSpan.FromSeconds(2)) == 7, "The shared shutdown deadline discarded a committed result.");
        await shutdown.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static async Task RetryClassifierDoesNotHoldSchedulerGate()
    {
        await using var pool = new CharacterPersistenceWorkPool(16, 2, foregroundWorkers: 0);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new IOException("nonretryable fixture");
        var rejected = pool.Queue<int>(1, false, () => throw failure, retryable: _ =>
        {
            entered.TrySetResult(); release.Wait(); return false;
        });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            // Queue itself is synchronous. Run the probe separately so the
            // deadline can expose a classifier holding the scheduler gate.
            var other = Task.Run(async () => await pool.Queue(2, false, () => 2));
            Require(await other.WaitAsync(TimeSpan.FromSeconds(2)) == 2,
                "One role's retry classifier blocked unrelated scheduler admission or work.");
        }
        finally { release.Set(); }
        try { await rejected; throw new InvalidOperationException("Nonretryable work succeeded."); }
        catch (IOException error) when (ReferenceEquals(error, failure)) { }
        Require(CharacterPersistenceWorkPool.CurrentAttempt is null, "A completed worker leaked its attempt scope.");
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
