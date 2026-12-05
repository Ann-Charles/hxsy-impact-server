using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.Postgres;

internal static class PostgresScheduledOpenIsolationTests
{
    internal static async Task PreOperationRetryAndFairness()
    {
        var archive = Assembly.LoadFrom(Path.Combine(Directory.GetCurrentDirectory(),
            "work/build/Impact.PersistenceHost/bin/Debug/net8.0/Impact.PersistenceHost.dll"));
        var dispatcher = archive.GetType("Impact.PersistenceHost.ArchivePersistenceDispatcher", true)!;
        foreach (var operation in new[] { ArchiveBusinessOperation.CharacterList, ArchiveBusinessOperation.LocalAccount })
        {
            var call = new ArchiveBusinessCall(operation, ArchiveStoreKind.Business, ArchiveJson.ToElement(new { }),
                Guid.NewGuid(), new string('a', 64), []) { ProducerGameInstanceId = Guid.NewGuid(), AccountId = 1 };
            var request = ArchiveEnvelope.Create(ArchiveMessageKind.TypedOperation, Guid.NewGuid(),
                call.ProducerGameInstanceId, Guid.NewGuid(), call);
            var admission = dispatcher.GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [request]);
            var failure = ArchiveEnvelope.Create(ArchiveMessageKind.Failure, request.CorrelationId,
                request.GameInstanceId, request.TransportSessionId, new ArchiveFailure(ArchiveFailureCode.NotReady, "test unavailable"));
            var observed = ((bool Unknown, bool Definitive))dispatcher.GetMethod("ObserveOutcome", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [admission, failure])!;
            Require(operation == ArchiveBusinessOperation.CharacterList ? !observed.Unknown && observed.Definitive
                : observed.Unknown && !observed.Definitive,
                "Pure read failure pinned an unknown writer, or actual write uncertainty was discarded.");
        }
        var maintenanceGame = Guid.NewGuid(); var maintenanceScopes = new HashSet<string>();
        foreach (var action in new[] { ArchiveOwnerAction.Renew, ArchiveOwnerAction.Resolve, ArchiveOwnerAction.Release })
        {
            var request = ArchiveEnvelope.Create(ArchiveMessageKind.OwnerRequest, Guid.NewGuid(), maintenanceGame, Guid.NewGuid(),
                new ArchiveOwnerRequest(action, new(1, 1, "maintenance-fixture", 1), 0, 0));
            var admission = dispatcher.GetMethod("Describe", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [request]);
            Require(maintenanceScopes.Add((string)admission!.GetType().GetProperty("RecoveryKey")!.GetValue(admission)!),
                "Lease maintenance can overwrite another ownership action's unresolved recovery scope.");
            var failure = ArchiveEnvelope.Create(ArchiveMessageKind.Failure, request.CorrelationId, request.GameInstanceId,
                request.TransportSessionId, new ArchiveFailure(ArchiveFailureCode.Busy, "controlled renewal lock timeout"));
            var observed = ((bool Unknown, bool Definitive))dispatcher.GetMethod("ObserveOutcome", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [admission, failure])!;
            Require(action == ArchiveOwnerAction.Release ? observed.Unknown && !observed.Definitive
                : !observed.Unknown && observed.Definitive,
                "Maintenance failure pinned an asset commit, or an actual owner-release uncertainty was discarded.");
        }
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        using var stop = new CancellationTokenSource();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reject = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peers = new ConcurrentBag<TcpClient>(); var handlers = new ConcurrentBag<Task>();
        var server = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var peer = await listener.AcceptTcpClientAsync(stop.Token); peers.Add(peer);
                    handlers.Add(Task.Run(async () =>
                    {
                        try
                        {
                            var bytes = new byte[4096];
                            if (await peer.GetStream().ReadAsync(bytes, stop.Token) > 0) accepted.TrySetResult();
                            // Deliberately never authenticate. There can be no
                            // business SQL, transaction or uncertain commit.
                            await reject.Task.WaitAsync(stop.Token);
                        }
                        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException) { }
                        finally { peer.Dispose(); }
                    }));
                }
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException or SocketException) { }
        });
        await using var target = BusinessDatabaseTarget.Postgres(new()
        {
            Host = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port,
            Database = "protocol_fixture", Username = "protocol_fixture", Password = "protocol_fixture",
            SslMode = "Disable", MaximumPoolSize = 2, BackgroundPoolSize = 0, LeasePoolSize = 0,
            ScheduledOpenTimeoutMilliseconds = 120, ConnectionTimeoutSeconds = 10
        }, "public");
        await using var work = new CharacterPersistenceWorkPool(16, 1, 1, timeoutMilliseconds: 8000);
        using var caller = new CancellationTokenSource();
        var failures = 0;
        var a = work.Queue(1, true, () =>
        {
            using var atomic = CharacterPersistenceWorkPool.EnterAttempt(CharacterPersistenceWorkPool.CurrentAttempt! with { AtomicDatabaseUnit = true });
            try { using var db = BusinessDatabase.Open(target); return true; }
            catch (PostgresDatabaseException error)
            {
                Require(error.BeforeOperation && CharacterPersistenceWorkPool.IsBusy(error),
                    "Connection authentication failure was mistaken for an executed business operation.");
                Interlocked.Increment(ref failures); throw;
            }
        }, "unavailable-pg-open", cancellationToken: caller.Token);
        try
        {
            await accepted.Task.WaitAsync(TimeSpan.FromSeconds(3));
            var b = work.Queue(2, true, () => 42, "independent-role");
            Require(await b.WaitAsync(TimeSpan.FromSeconds(1)) == 42 && !a.IsCompleted && work.Snapshot().RetryCount > 0,
                "A's connection handshake occupied the shared worker for its entire observation window.");
            reject.TrySetResult(); // A definite connection failure, before any authentication or SQL.
            var observedAt = Environment.TickCount64;
            while (failures == 0 && Environment.TickCount64 - observedAt < 5000) await Task.Delay(20);
            Require(failures > 0, "A failed asynchronous handshake lost its explicit pre-operation classification.");
            Require(!CharacterPersistenceWorkPool.IsBusy(new PostgresDatabaseException(PostgresFailureKind.Unavailable, new TimeoutException()))
                && !CharacterPersistenceWorkPool.IsBusy(new PostgresDatabaseException(PostgresFailureKind.CommitUnknown, new TimeoutException()) { BeforeOperation = true })
                && !CharacterPersistenceWorkPool.IsBusy(new PostgresDatabaseException(PostgresFailureKind.Rejected, new InvalidOperationException()) { BeforeOperation = true }),
                "Command/commit unknown or rejected configuration was promoted to safe Open retry.");
            caller.Cancel();
            try { await a.WaitAsync(TimeSpan.FromSeconds(3)); throw new InvalidOperationException("Fresh refused work ignored its caller cutoff."); }
            catch (OperationCanceledException) { }
            var releasedAt = Environment.TickCount64;
            while (target.Pool!.CapacityStatus.Any(lane => lane.InUse != 0 || lane.Queued != 0)
                && Environment.TickCount64 - releasedAt < 5000) await Task.Delay(20);
            Require(target.Pool.CapacityStatus.All(lane => lane.InUse == 0 && lane.Queued == 0),
                "Cancelled PG handshakes leaked physical/lane capacity.");
            Console.WriteLine("VERIFIED PG Open: unauthenticated handshake gets bounded attempts and fair retry, B uses the same worker, no SQL/commit uncertainty inferred, capacity fully released.");
        }
        finally
        {
            caller.Cancel(); stop.Cancel(); listener.Stop(); foreach (var peer in peers) peer.Dispose();
            await server; await Task.WhenAll(handlers);
            try { await a.WaitAsync(TimeSpan.FromSeconds(3)); } catch (Exception error) when (error is OperationCanceledException or TimeoutException) { }
        }
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
