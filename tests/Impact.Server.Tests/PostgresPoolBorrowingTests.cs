using System.Text.Json;
using Impact.Server.Persistence.Postgres;

// Uses the selected development database only to open/close connections. No
// schema creation, game data mutation or server restart is required.
internal static class PostgresPoolBorrowingTests
{
    internal static async Task RunAsync()
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("pool-borrow");
        var settings = JsonSerializer.SerializeToNode(fixture.Options)!;
        settings[nameof(PostgresDatabaseOptions.MaximumPoolSize)] = 16;
        settings[nameof(PostgresDatabaseOptions.BackgroundPoolSize)] = 4;
        settings[nameof(PostgresDatabaseOptions.LeasePoolSize)] = 2;
        settings[nameof(PostgresDatabaseOptions.MinimumForegroundPoolSize)] = 4;
        settings[nameof(PostgresDatabaseOptions.MaximumQueuedOperations)] = 16;
        await using var pool = new PostgresConnectionPool(settings.Deserialize<PostgresDatabaseOptions>()!, fixture.Schema);
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var leases = new List<PostgresConnectionPool.Lease>();
        var admissions = new List<Task<PostgresConnectionPool.Lease>>();
        Task? closing = null;
        try
        {
            for (var i = 0; i < 10; i++)
                leases.Add(await pool.TryRentAsync(budget.Token, PostgresWorkClass.Background)
                    ?? throw new Exception("Background could not borrow its available shared capacity."));
            var status = pool.CapacityStatus.Single(s => s.WorkClass == "Background");
            Require(status.InUse == 10 && status.ReservedInUse == 4 && status.SharedInUse == 6,
                "Background reservation/borrowing accounting differs.");
            await ExpectFull(pool, PostgresWorkClass.Background, budget.Token,
                "Background borrowed the foreground minimum or lease reserve.");
            for (var i = 0; i < 4; i++)
                leases.Add(await pool.TryRentAsync(budget.Token, PostgresWorkClass.Foreground)
                    ?? throw new Exception("Background borrowers blocked the foreground minimum."));
            for (var i = 0; i < 2; i++)
                leases.Add(await pool.TryRentAsync(budget.Token, PostgresWorkClass.Lease)
                    ?? throw new Exception("Foreground/background work blocked the lease reserve."));
            Require(pool.CapacityStatus.Sum(s => s.InUse) == 16, "Physical pool budget accounting differs.");
            await ExpectFull(pool, PostgresWorkClass.Health, budget.Token,
                "Health bypassed the background/shared budget.");

            var foreground = pool.RentAsync(budget.Token, PostgresWorkClass.Foreground);
            admissions.Add(foreground);
            Require(pool.CapacityStatus.Single(s => s.WorkClass == "Foreground").Queued == 1,
                "A waiting foreground operation was not tracked.");
            await leases[4].DisposeAsync(); // A borrowed background lease, not its private minimum.
            await ExpectFull(pool, PostgresWorkClass.Background, budget.Token,
                "New background borrowing overtook already-waiting foreground work.");
            leases.Add(await foreground.WaitAsync(budget.Token));

            using (var cancel = new CancellationTokenSource())
            {
                var waiting = pool.RentAsync(cancel.Token, PostgresWorkClass.Background);
                admissions.Add(waiting);
                cancel.Cancel();
                await ExpectCancellation(waiting);
            }
            Require(pool.CapacityStatus.All(s => s.Queued == 0), "Cancelled admission leaked a queue slot.");

            var pending = pool.RentAsync(CancellationToken.None, PostgresWorkClass.Lease);
            admissions.Add(pending);
            closing = pool.DisposeAsync().AsTask();
            await ExpectCancellation(pending);
            Require(!closing.IsCompleted, "Disposal did not wait for live leases to drain.");
        }
        finally
        {
            budget.Cancel();
            foreach (var lease in leases) await lease.DisposeAsync();
            foreach (var admission in admissions)
            {
                try { await (await admission).DisposeAsync(); }
                catch { /* Preserve the original assertion/error; continue draining other admissions. */ }
            }
            if (closing is not null) await closing.WaitAsync(TimeSpan.FromSeconds(10));
        }
        Require(pool.CapacityStatus.All(s => s.InUse == 0 && s.Queued == 0),
            "Lease disposal left capacity or admission counters outstanding.");
    }

    private static async Task ExpectFull(PostgresConnectionPool pool, PostgresWorkClass kind,
        CancellationToken cancellation, string message)
    {
        await using var unexpected = await pool.TryRentAsync(cancellation, kind);
        Require(unexpected is null, message);
    }
    private static async Task ExpectCancellation(Task task)
    {
        try { await task.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (OperationCanceledException) { return; }
        catch (ObjectDisposedException) { return; }
        throw new Exception("Waiting admission was not cancelled or closed.");
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new Exception(message); }
}
