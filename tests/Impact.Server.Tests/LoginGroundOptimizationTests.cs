using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class LoginGroundOptimizationTests
{
    internal static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("login-ground-tests");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("login-ground"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("登录投影"), 4, [1, 2, 3]);
        var rejected = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("初始回滚"), 4, [1, 2, 3]);
        var progress = new CharacterProgressStore(target);
        var inventory = new InventoryStore(target, id => new(id, 10, 0, null, false, "Synthetic stack"));
        await using var policy = new StrengtheningConfiguration(target, startPolling: false);
        var strengthening = new StrengtheningStore(target, inventory, _ => null, _ => null, policy);
        CharacterSessionInitialState Initialize(Character value, IReadOnlyList<InventoryContainer>? extras = null) =>
            CharacterSessionInitialization.Initialize(value, progress, inventory, strengthening, "login-ground",
                [new(0, 3), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 1234, 1, Field58: 1)],
                extras ?? [new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)]);
        var first = Initialize(character);
        var balance = new CharacterCurrencyStore(target).GetBalance(account, character.Id, 1);
        Require(balance == (ulong)policy.Current.InitialGold && first.Inventory.Containers.Count == 4, "Merged initialization lost grant or declared containers.");
        var starts = Enumerable.Range(0, 4).Select(_ => Task.Run(() => Initialize(character))).ToArray();
        await Task.WhenAll(starts);
        Require(starts.All(t => t.Result.Inventory.Items.Single().InstanceId == first.Inventory.Items.Single().InstanceId)
            && new CharacterCurrencyStore(target).GetBalance(account, character.Id, 1) == balance,
            "Concurrent reentry repeated starters or initial currency.");
        var separateMs = new List<double>(); var mergedMs = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            var started = Stopwatch.GetTimestamp();
            progress.GetOrCreate(character);
            strengthening.EnsureInitialGold(account, character.Id);
            inventory.EnsureInitial(account, character.Id, "login-ground", [new(0, 3), new(1, 32, InventoryContainerKind.Equipment)], []);
            inventory.EnsureContainer(account, character.Id, new(2, 32, InventoryContainerKind.Equipment, 1));
            inventory.EnsureContainer(account, character.Id, new(3, 32, InventoryContainerKind.Equipment, 2));
            separateMs.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            started = Stopwatch.GetTimestamp();
            Initialize(character);
            mergedMs.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        Console.WriteLine(FormattableString.Invariant($"login initialization sample {(target.IsPostgres ? "PG" : "SQLite")}: old separate Store shape with optimized transport median_ms={separateMs.Order().ElementAt(1):F3}; merged readonly median_ms={mergedMs.Order().ElementAt(1):F3}; repeats=3"));
        if (target.IsPostgres)
        {
            using var blocker = BusinessDatabase.Open(target);
            using var lockTransaction = blocker.BeginTransaction();
            BusinessDatabase.RequireOwner(blocker, lockTransaction, account, character.Id);
            var existingLogin = Task.Run(() => Initialize(character));
            Require(await Task.WhenAny(existingLogin, Task.Delay(3000)) == existingLogin,
                "Unchanged login still queued behind a character write lock.");
            Require((await existingLogin).Inventory.Items.Count == first.Inventory.Items.Count,
                "Read-only login snapshot changed inventory.");
        }
        try { Initialize(rejected, [new(0, 1)]); throw new Exception("Expected conflicting container rejection."); }
        catch (InvalidDataException) { }
        using (var connection = BusinessDatabase.Open(target, readOnly: true))
        {
            foreach (var table in new[] { "character_progress", "character_currency_balances", "inventory_items", "inventory_initialization", "character_strengthening_initialization" })
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT count(*) FROM {table} WHERE character_id=@id;";
                command.Parameters.AddWithValue("@id", rejected.Id);
                Require((long)command.ExecuteScalar()! == 0, "Partial initialization survived rollback: " + table);
            }
        }

        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var experience = new CharacterExperienceStore(new(resources), new(resources, inventory.GetDefinition, new(resources)));
        var store = new MonsterRewardStore(target, inventory, experience);
        var scene = new SceneInstanceKey("projection-fixture", 0);
        const long now = 10000;
        using var firstViewer = store.AcquireGround(scene, now);
        using var secondViewer = store.AcquireGround(scene, now);
        var item = new InventoryItem(0, character.Id, 0, 0, 1234, 1, Field58: 1);
        GroundTreasure Stage(bool commit, SceneInstanceKey? where = null, long at = now)
        {
            using var c = BusinessDatabase.Open(target);
            using var tx = c.BeginTransaction();
            BusinessDatabase.RequireOwner(c, tx, account, character.Id);
            var treasure = GroundTreasureTransaction.Stage(c, tx, character.Id, where ?? scene, new(0, 0), item, at);
            Require(!firstViewer.Snapshot(now).Any(t => t.ActorId == treasure.ActorId), "Uncommitted drop escaped visibility projection.");
            if (commit) tx.Commit();
            return treasure;
        }
        Stage(false);
        Require(firstViewer.Snapshot(now).Count == 0, "Rolled-back drop entered projection.");
        var drop = Stage(true);
        Require(firstViewer.Snapshot(now).Single().ActorId == drop.ActorId && secondViewer.Snapshot(now).Single().ActorId == drop.ActorId,
            "Committed drop did not reach all scene viewers.");
        for (var i = 0; i < 1000; i++) Require(firstViewer.Snapshot(now).Count == 1, "Memory visibility snapshot changed.");
        var other = new SceneInstanceKey(scene.MapId, 7);
        using var otherViewer = store.AcquireGround(other, now);
        var isolated = Stage(true, other);
        Require(firstViewer.Snapshot(now).Count == 1 && otherViewer.Snapshot(now).Single().ActorId == isolated.ActorId,
            "Instance projection leaked.");
        progress.GetOrCreate(rejected);
        Require(store.PickUp(account, rejected.Id, scene, new(0, 0), drop.ActorId, now) is null,
            "Uninitialized foreign owner obtained drop.");
        // Fill the only nonempty stack and all remaining slots, forcing pickup rollback.
        using (var c = BusinessDatabase.Open(target))
        using (var tx = c.BeginTransaction())
        {
            BusinessDatabase.RequireOwner(c, tx, account, character.Id);
            inventory.AddItems(c, tx, character.Id, 29, item);
            tx.Commit();
        }
        try { store.PickUp(account, character.Id, scene, new(0, 0), drop.ActorId, now); throw new Exception("Expected full-bag refusal."); }
        catch (InventoryOperationException) { }
        Require(firstViewer.Snapshot(now).Single().ActorId == drop.ActorId, "Failed pickup removed projection before commit.");
        var slot = inventory.Get(account, character.Id).Items.First();
        inventory.Discard(account, character.Id, new(slot.ContainerId, slot.Slot), slot.Quantity);
        Require(store.PickUp(account, character.Id, scene, new(0, 0), drop.ActorId, now) is not null
            && firstViewer.Snapshot(now).Count == 0 && secondViewer.Snapshot(now).Count == 0,
            "Committed pickup failed to remove drop for every viewer.");
        var simultaneous = Stage(true);
        var pickups = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            store.PickUp(account, character.Id, scene, new(0, 0), simultaneous.ActorId, now))));
        Require(pickups.Count(r => r is not null) == 1 && firstViewer.Snapshot(now).Count == 0,
            "Concurrent pickup duplicated inventory or left visibility stale.");
        var expired = Stage(true, at: 0);
        Require(firstViewer.Snapshot(expired.ExpiresUtcMs).Count == 0, "Expiry still required a database poll to hide the actor.");
        Require(store.MaintainExpiredGround(scene, expired.ExpiresUtcMs) == 1, "Bounded expiry cleanup failed.");
        firstViewer.Dispose(); secondViewer.Dispose();
        using var reentry = store.AcquireGround(scene, expired.ExpiresUtcMs);
        Require(reentry.Snapshot(expired.ExpiresUtcMs).Count == 0, "Retired scene reentry resurrected consumed/expired drops.");

        if (target.IsPostgres) VerifyPreparation(target);
        Console.WriteLine($"login-ground fixture: provider={(target.IsPostgres ? "PG" : "SQLite")}; projection reads=1000; initialization concurrency=4; rollback and reentry verified");
    }

    private static void VerifyPreparation(BusinessDatabaseTarget target)
    {
        Require(ReferenceEquals(target.GroundTreasures, target.WithSchema(target.Schema!).GroundTreasures),
            "Same-schema target view duplicated the scene projection.");
        // One rented physical connection must reapply settings after a rollback,
        // and read-only transaction flags must not contaminate later writers.
        using var c = BusinessDatabase.Open(target);
        using (var read = c.BeginTransaction(readOnly: true))
        {
            using var query = c.CreateCommand(); query.Transaction = read; query.CommandText = "SHOW transaction_read_only;";
            Require((string)query.ExecuteScalar()! == "on", "Read-only snapshot flag disappeared.");
        }
        using (var write = c.BeginTransaction())
        {
            using var query = c.CreateCommand(); query.Transaction = write; query.CommandText = "SHOW transaction_read_only;";
            Require((string)query.ExecuteScalar()! == "off", "Rolled-back read-only snapshot contaminated a writer.");
            query.CommandText = "SELECT current_schema();";
            Require((string)query.ExecuteScalar()! == target.Schema, "Rollback lost selected business schema.");
            write.Commit();
        }
        using var alternate = BusinessDatabase.Open(target.WithSchema("pg_catalog"), readOnly: true);
        using var check = alternate.CreateCommand(); check.CommandText = "SELECT to_regclass('characters')::text;";
        Require(check.ExecuteScalar() is DBNull or null, "Shared pool leaked business schema into alternate target.");
    }

    internal static async Task ProjectionIsolation()
    {
        var projection = new GroundTreasureProjection();
        var scene = new SceneInstanceKey("pure-projection");
        var loads = 0;
        using var first = projection.Acquire(scene, () => { loads++; return []; });
        using var second = projection.Acquire(scene, () => throw new Exception("Duplicate scene load."));
        var treasure = new GroundTreasure(0x80000001, 1, scene, new(0, 0), new(1, 1, 0, 0, 1234, 1), 1000);
        projection.Commit([treasure], [], () => { });
        for (var i = 0; i < 1000; i++) Require(first.Snapshot(1).Count == 1, "Projection reread failed.");
        Require(loads == 1 && second.Snapshot(1000).Count == 0, "Shared load or in-memory expiry failed.");
        try { projection.Commit([], [(scene, treasure.ActorId)], () => throw new InvalidOperationException("Synthetic failed commit.")); }
        catch (InvalidOperationException) { }
        Require(first.Snapshot(1).Count == 1, "Failed database commit removed projection.");
        projection.Commit([], [(scene, treasure.ActorId)], () => { });
        Require(first.Snapshot(1).Count == 0 && second.Snapshot(1).Count == 0, "Shared removal failed.");
        first.Dispose(); second.Dispose();
        using var reopened = projection.Acquire(scene, () => { loads++; return []; });
        Require(loads == 2 && reopened.Snapshot(1).Count == 0, "Lease retirement was not reclaimed.");
        var coldScene = new SceneInstanceKey("cold-projection");
        using var loadEntered = new ManualResetEventSlim();
        using var finishLoad = new ManualResetEventSlim();
        var loading = Task.Run(() => projection.Acquire(coldScene, () =>
        {
            loadEntered.Set();
            if (!finishLoad.Wait(TimeSpan.FromSeconds(5))) throw new Exception("Cold projection test timed out.");
            return [];
        }));
        Require(loadEntered.Wait(TimeSpan.FromSeconds(5)), "Cold projection did not enter its loader.");
        var publishing = Task.Run(() => projection.Commit([treasure with { Scene = coldScene }], [], () => { }));
        finishLoad.Set();
        using var cold = await loading;
        await publishing;
        Require(cold.Snapshot(1).Count == 1, "Concurrent cold load lost a committed drop.");
    }

    internal static Task PickupExpirationClaims()
    {
        var projection = new GroundTreasureProjection();
        var scene = new SceneInstanceKey("pickup-expiry-claims");
        var first = new GroundTreasure(0x80000001, 1, scene, new(0, 0), new(1, 1, 0, 0, 1234, 1), 1000);
        var second = first with { ActorId = 0x80000002, OwnerCharacterId = 2 };
        var third = first with { ActorId = 0x80000003, OwnerCharacterId = 2 };
        using var lease = projection.Acquire(scene, () => [first, second, third]);
        using var pickup = projection.TryClaimPickup(scene, first.ActorId, 1, 999)
            ?? throw new Exception("Valid pickup was not reserved.");
        Require(projection.TryClaimPickup(scene, first.ActorId, 1, 999) is null, "Duplicate pickup reserved.");
        using (var expiry = projection.ClaimExpiration(scene, [first.ActorId, second.ActorId]))
        {
            Require(expiry.Actors.SequenceEqual(new[] { second.ActorId }), "A pickup blocked unrelated B expiry.");
            Require(projection.TryClaimPickup(scene, second.ActorId, 2, 999) is null, "Cleanup and pickup both reserved B.");
        }
        Require(projection.TryClaimPickup(scene, second.ActorId, 2, 999) is null,
            "Expired eligibility revived after cleanup release/unknown commit with an older request time.");
        using var secondPickup = projection.TryClaimPickup(scene, third.ActorId, 2, 999)
            ?? throw new Exception("Unrelated pickup did not retain eligibility.");
        secondPickup.Dispose();
        secondPickup.Dispose();
        using (var retryPickup = projection.TryClaimPickup(scene, third.ActorId, 2, 999))
            Require(retryPickup is not null, "Aborted pickup kept its reservation.");
        projection.Commit([], [(scene, first.ActorId)], () => { }, pending: true);
        pickup.Dispose();
        using (var expiry = projection.ClaimExpiration(scene, [first.ActorId, second.ActorId]))
            Require(expiry.Actors.SequenceEqual(new[] { second.ActorId }), "Accepted pending removal lost protection.");
        Require(projection.TryClaimPickup(scene, first.ActorId, 1, 999) is null, "Accepted pickup was restored.");
        Require(projection.TryClaimPickup(scene, third.ActorId, 1, 999) is null, "Owner check lost.");
        Require(projection.TryClaimPickup(scene, third.ActorId, 2, 1000) is null, "Expiry check lost.");
        return Task.CompletedTask;
    }

    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
