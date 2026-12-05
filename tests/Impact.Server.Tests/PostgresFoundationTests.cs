using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Npgsql;

internal static class PostgresFoundationTests
{
    private const uint Template = uint.MaxValue; // Synthetic width boundary, never a gameplay exception.
    private static readonly HashSet<ushort> Eligible = [0];
    private sealed record Receipt(ulong Balance, int Consumed);

    internal static Task Pure()
    {
        var options = new PostgresDatabaseOptions { Host = "test", Database = "test", Username = "test", Password = "never-print-this" };
        Require(!options.ToString().Contains(options.Password, StringComparison.Ordinal), "PG configuration exposes credentials.");
        Require(options.Build("hxsy_test_valid").Pooling && options.Build().SearchPath == "pg_catalog", "Pool/search path differs.");
        Expect<InvalidDataException>(() => options.Build("schema;DROP SCHEMA public"));
        Expect<InvalidDataException>(() => Change(options, nameof(options.MaximumPoolSize), 0).Build());
        Expect<InvalidDataException>(() => Change(options, nameof(options.MaximumQueuedOperations), -1).Build());
        Require(PostgresDatabaseException.Classify(new PostgresException("conflict", "ERROR", "ERROR", "40001"), true) == PostgresFailureKind.Conflict,
            "Known server conflict became unknown commit.");
        Require(PostgresDatabaseException.Classify(new IOException("transport"), true) == PostgresFailureKind.CommitUnknown &&
            PostgresDatabaseException.Classify(new OperationCanceledException(), false) == PostgresFailureKind.Cancelled,
            "PG failure classification differs.");
        Require(PostgresDatabaseException.Classify(new PostgresException("shutdown", "FATAL", "FATAL", "57P01"), true) == PostgresFailureKind.CommitUnknown,
            "Shutdown during commit was classified as a safe rejection.");
        var stacks = new InventoryItem[] { new(2, 1, 0, 1, Template, 4), new(1, 1, 0, 0, Template, 3), new(3, 1, 2, 0, Template, 9) };
        var plans = InventoryConsumptionStore.PlanByTemplate(stacks, 1, Template, 5, Eligible);
        Require(plans.Count == 2 && plans[0].Before.InstanceId == 1 && plans[0].Remaining == 0 && plans[1].Remaining == 2,
            "Provider-independent consumption order differs.");
        Expect<InvalidDataException>(() => InventoryConsumptionStore.PlanByTemplate(stacks, 1, Template, 8, Eligible));
        Require(CharacterCurrencyStore.PreviewCredit(ulong.MaxValue - 1, 1, ulong.MaxValue) == ulong.MaxValue,
            "Currency maximum differs.");
        Expect<InvalidDataException>(() => CharacterCurrencyStore.PreviewCredit(ulong.MaxValue, 1, ulong.MaxValue));
        return Task.CompletedTask;
    }

    internal static async Task Integration()
    {
        await using var fixture = await Fixture.Create();
        var options = fixture.Options;
        if (options.MaximumPoolSize + options.MaximumQueuedOperations < 8 || options.MaximumPoolSize < 2)
            throw new InvalidOperationException("PG concurrency fixture requires at least 2 pool slots and 8 total admitted operations.");
        await using var database = new PostgresDatabase(options, fixture.Schema);
        var owner = fixture.Owners[0];
        var other = fixture.Owners[1]; // Same account: an account lock must not serialize these characters.
        var scope = new PostgresWriteScope([owner]);

        var initial = await database.ReadAsync([owner], tx => InventoryStore.ReadSnapshotAsync(tx, owner.CharacterId));
        var first = initial.Items.Single(i => i.ContainerId == 0 && i.Slot == 0);
        Require(first.TemplateId == Template && first.StrengthLevel == 3 && first.StrengthPotential == 32767 &&
            first.StrengthMultiplier == 1.25f && first.QualityCode == 65535 &&
            first.AttributeQuality?.Packed == 281474976710655 && first.QualityCombos?.Slot3.Packed == 1099511627775,
            "PG full-width inventory metadata roundtrip differs.");

        var successes = 0;
        var rejected = 0;
        var workers = Enumerable.Range(0, 8).Select(async _ =>
        {
            for (var iteration = 0; iteration < 10; iteration++)
            {
                try
                {
                    await database.WriteAsync(scope, async tx =>
                    {
                        await CharacterCurrencyStore.DebitAsync(tx, owner.CharacterId, 1, 10);
                        await InventoryConsumptionStore.ConsumeByTemplateAsync(tx, owner.CharacterId, Template, 1, Eligible);
                        return true;
                    });
                    Interlocked.Increment(ref successes);
                }
                catch (InvalidDataException) { Interlocked.Increment(ref rejected); }
            }
        });
        await Task.WhenAll(workers);
        var after = await State(database, owner);
        Require(successes == 40 && rejected == 40 && after.Balance == 0 && after.Items.Items.Count == 1 &&
            after.Items.Items.Single().ContainerId == 2 && after.Items.Items.Single().Quantity == 7,
            "Concurrent asset consumption overspent, lost a write or crossed eligibility.");

        // Missing ledger row creation under concurrent credits must not lose any increments.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            for (var i = 0; i < 10; i++)
                await database.WriteAsync(scope, tx => CharacterCurrencyStore.CreditAsync(tx, owner.CharacterId, 2, 1, 100));
        }));
        Require(await Balance(database, owner, 2) == 80, "Concurrent first-credit UPSERT lost an increment.");

        // Current runtime receipts use the common character asset batch/health
        // tables. Do not install the historical phase-1 receipt table for this test.
        await database.WriteAsync(scope, tx => CharacterCurrencyStore.CreditAsync(tx, owner.CharacterId, 1, 10, 100));
        var excluded = after.Items.Items.Single();
        await ExpectAsync<InvalidDataException>(() => database.WriteAsync<bool>(scope, async tx =>
        {
            await CharacterCurrencyStore.DebitAsync(tx, owner.CharacterId, 1, 5);
            await InventoryConsumptionStore.ConsumeInstanceAsync(tx, owner.CharacterId, excluded, 2);
            throw new InvalidDataException("Injected rejection after both writes.");
        }));
        var rolledBack = await State(database, owner);
        Require(rolledBack.Balance == 10 && rolledBack.Items.Items.Single().Quantity == 7, "Rollback split inventory and currency.");
        await ExpectAsync<InvalidDataException>(() => database.WriteAsync(scope,
            tx => InventoryConsumptionStore.ConsumeInstanceAsync(tx, owner.CharacterId, excluded with { Quantity = 6 }, 1)));
        await ExpectAsync<InvalidDataException>(() => database.WriteAsync(scope,
            tx => CharacterCurrencyStore.ReadAsync(tx, other.CharacterId, 1)));
        await ExpectAsync<InvalidDataException>(() => database.ReadAsync([owner with { AccountId = owner.AccountId + 1 }],
            tx => CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, 1)));
        await ExpectAsync<InvalidOperationException>(() => database.ReadAsync([owner],
            tx => CharacterCurrencyStore.CreditAsync(tx, owner.CharacterId, 1, 1, 100)));
        // Server READ ONLY also rejects raw mutation even if an internal caller omits the mutation flag.
        var readOnlyFault = await ExpectAsync<PostgresDatabaseException>(() => database.ReadAsync([owner], async tx =>
        {
            using var sql = tx.Command("UPDATE character_currency_balances SET balance=0 WHERE character_id=$1;");
            sql.Parameters.AddWithValue(owner.CharacterId);
            return await sql.ExecuteNonQueryAsync(tx.CancellationToken);
        }));
        Require(readOnlyFault.InnerException is PostgresException { SqlState: "25006" }, "PG READ ONLY was not enforced by the database.");

        await database.WriteAsync(scope, async tx => { await CharacterCurrencyStore.SetAsync(tx, owner.CharacterId, 3, ulong.MaxValue); return true; });
        Require(await Balance(database, owner, 3) == ulong.MaxValue, "Currency UInt64 high/low storage differs.");
        await ExpectAsync<InvalidDataException>(() => database.WriteAsync(scope,
            tx => CharacterCurrencyStore.CreditAsync(tx, owner.CharacterId, 3, 1, ulong.MaxValue)));

        PostgresTransaction? expired = null;
        await database.ReadAsync([owner], tx => { expired = tx; return Task.FromResult(true); });
        await ExpectAsync<InvalidOperationException>(() => CharacterCurrencyStore.ReadAsync(expired!, owner.CharacterId, 1));

        // Hold owner A's row lock while B and a reader of A complete. No timing-based sleeps.
        var entered = Signal(); var release = Signal();
        var held = database.WriteAsync(scope, async tx =>
        {
            await CharacterCurrencyStore.SetAsync(tx, owner.CharacterId, 1, 9);
            entered.TrySetResult();
            await release.Task.WaitAsync(tx.CancellationToken);
            return true;
        });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await database.WriteAsync(new([other]), tx => CharacterCurrencyStore.CreditAsync(tx, other.CharacterId, 1, 1, 100))
                .WaitAsync(TimeSpan.FromSeconds(10));
            Require(await Balance(database, owner, 1).WaitAsync(TimeSpan.FromSeconds(10)) == 10,
                "Reader blocked on an asset writer or observed uncommitted state.");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            var cancellation = await ExpectAsync<PostgresDatabaseException>(() => database.WriteAsync(scope,
                tx => CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, 1), cancelled.Token));
            Require(cancellation.Kind == PostgresFailureKind.Cancelled, "Cancellation classification differs.");
        }
        finally { release.TrySetResult(); await held; }

        // Repeatable-read snapshot remains coherent across multiple inventory/currency queries.
        var snapshotEntered = Signal(); var snapshotRelease = Signal();
        var snapshot = database.ReadAsync([owner], async tx =>
        {
            var before = await CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, 1);
            snapshotEntered.TrySetResult();
            await snapshotRelease.Task.WaitAsync(tx.CancellationToken);
            var later = await CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, 1);
            return before == later;
        });
        try
        {
            await snapshotEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await database.WriteAsync(scope, tx => CharacterCurrencyStore.CreditAsync(tx, owner.CharacterId, 1, 1, 100));
        }
        finally { snapshotRelease.TrySetResult(); }
        Require(await snapshot, "PG read entry did not preserve a multi-query snapshot.");

        // Opposite caller lock lists are normalized to the same account->character order.
        await Task.WhenAll(database.WriteAsync(new([owner, other], [owner.AccountId]), _ => Task.FromResult(true)),
            database.WriteAsync(new([other, owner], [owner.AccountId]), _ => Task.FromResult(true)));
        await VerifyBounds(options, fixture.Schema, owner);
        Console.WriteLine("PG asset integration: 80 contested debits (40 commits / 40 rejections), 80 first credits, rollback, UInt64, read isolation, lock scope, cancellation and pool bounds passed.");
    }

    private static async Task VerifyBounds(PostgresDatabaseOptions options, string schema, PostgresCharacterOwner owner)
    {
        var single = Change(Change(Change(Change(options, nameof(options.MaximumPoolSize), 1), nameof(options.MaximumQueuedOperations), 0), nameof(options.BackgroundPoolSize), 0), nameof(options.LeasePoolSize), 0);
        single = Change(single, nameof(options.MinimumForegroundPoolSize), 1);
        await using var bounded = new PostgresDatabase(single, schema);
        var entered = Signal(); var release = Signal();
        var held = bounded.WriteAsync(new([owner]), async tx =>
        {
            entered.TrySetResult(); await release.Task.WaitAsync(tx.CancellationToken); return true;
        });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var full = await ExpectAsync<PostgresDatabaseException>(() => bounded.ReadAsync([owner], _ => Task.FromResult(true)));
            Require(full.Kind == PostgresFailureKind.Unavailable, "PG admission queue is not bounded.");
            var lockOptions = Change(options, nameof(options.LockTimeoutMilliseconds), 100);
            await using var competing = new PostgresDatabase(lockOptions, schema);
            var timeout = await ExpectAsync<PostgresDatabaseException>(() => competing.WriteAsync(new([owner]), _ => Task.FromResult(true)));
            Require(timeout.Kind == PostgresFailureKind.LockTimeout, "PG lock timeout was not applied.");
            using var cancelWait = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await using var waiting = new PostgresDatabase(options, schema);
            var cancelled = await ExpectAsync<PostgresDatabaseException>(() => waiting.WriteAsync(new([owner]),
                _ => Task.FromResult(true), cancelWait.Token));
            Require(cancelled.Kind == PostgresFailureKind.Cancelled, "Cancellation of an actual owner-lock wait differs.");
        }
        finally { release.TrySetResult(); await held; }
        await bounded.ReadAsync([owner], _ => Task.FromResult(true)); // Released slot after commit and failures.
        await ExpectAsync<InvalidDataException>(() => bounded.WriteAsync<bool>(new([owner]), _ => throw new InvalidDataException("reject")));
        await bounded.ReadAsync([owner], _ => Task.FromResult(true));
    }

    private static Task<ulong> Balance(PostgresDatabase database, PostgresCharacterOwner owner, ushort key)
        => database.ReadAsync([owner], tx => CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, key));
    private static Task<(ulong Balance, InventorySnapshot Items)> State(PostgresDatabase database, PostgresCharacterOwner owner)
        => database.ReadAsync([owner], async tx => (await CharacterCurrencyStore.ReadAsync(tx, owner.CharacterId, 1),
            await InventoryStore.ReadSnapshotAsync(tx, owner.CharacterId)));
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static PostgresDatabaseOptions Change(PostgresDatabaseOptions options, string property, int value)
    {
        var node = JsonSerializer.SerializeToNode(options)!.AsObject(); node[property] = JsonValue.Create(value);
        return node.Deserialize<PostgresDatabaseOptions>()!;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
    private static async Task<T> ExpectAsync<T>(Func<Task> action) where T : Exception
    { try { await action(); } catch (T error) { return error; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly DevelopmentDatabaseTestFixture owned;
        public string Schema => owned.Schema;
        public PostgresDatabaseOptions Options => owned.Options;
        public PostgresCharacterOwner[] Owners { get; private set; } = [];
        private Fixture(DevelopmentDatabaseTestFixture owned) => this.owned = owned;
        internal static async Task<Fixture> Create()
        {
            var owned = await DevelopmentDatabaseTestFixture.CreateAsync("pg-foundation");
            var fixture = new Fixture(owned);
            try
            {
                var account = owned.CreateAccount("foundation");
                fixture.Owners = Enumerable.Range(0, 2).Select(i =>
                {
                    var role = owned.CreateCharacter(account, i, "foundation-role-" + i);
                    return new PostgresCharacterOwner(account, role.Id);
                }).ToArray();
                await using var source = NpgsqlDataSource.Create(owned.Options.Build(owned.Schema));
                await using var connection = await source.OpenConnectionAsync();
                await using var transaction = await connection.BeginTransactionAsync();
                using var seed = new NpgsqlCommand("", connection, transaction);
                seed.Parameters.AddWithValue(fixture.Owners[0].CharacterId);
                foreach (var statement in new[]
                {
                    "INSERT INTO inventory_containers(character_id,container_id,capacity,kind,group_id) VALUES($1,0,8,0,0),($1,2,8,0,1)",
                    "INSERT INTO inventory_items(character_id,container_id,slot,template_id,quantity,durability,bind_flags,field58,strength_level,strength_potential,strength_multiplier,quality_code,attribute_quality,quality_combo0,quality_combo1,quality_combo2,quality_combo3) VALUES($1,0,0,4294967295,15,0,0,0,3,32767,1.25,65535,281474976710655,0,1,4294967295,1099511627775)",
                    "INSERT INTO inventory_items(character_id,container_id,slot,template_id,quantity,durability,bind_flags,field58) VALUES($1,0,1,4294967295,25,0,0,0),($1,2,0,4294967295,7,0,0,0)",
                    "INSERT INTO character_currency_balances(character_id,ledger_kind,currency_key,balance,balance_high) VALUES($1,0,1,400,0)"
                })
                { seed.CommandText = statement; await seed.ExecuteNonQueryAsync(); }
                await transaction.CommitAsync();
                return fixture;
            }
            catch { await fixture.DisposeAsync(); throw; }
        }
        public ValueTask DisposeAsync() => owned.DisposeAsync();
    }
}
