using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;

internal static class CharacterAssetCoordinatorTests
{
    internal static async Task Memory()
    {
        var persistence = new MemoryPersistence();
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        for (var role = 1; role <= 100; role++) await assets.PrepareAsync(1, role);
        Require(assets.ActiveCharacters == 100 && Enumerable.Range(1, 100).Select(i => assets.ShardFor(i)).Distinct().Count() == 4,
            "Hundred roles were not distributed across the logical partitions.");
        var loads = persistence.Loads;
        persistence.BlockCharacter = 1;
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) Buy(assets, 1);
        var flush = assets.FlushAsync(1);
        Require(persistence.Entered.Wait(TimeSpan.FromSeconds(3)), "Blocked save did not enter.");
        try
        {
            // Same role continues in memory while its prior frozen batch waits.
            Buy(assets, 1);
            await Task.WhenAll(Enumerable.Range(2, 99).Select(role => Task.Run(() => Buy(assets, role))));
            Require(!flush.IsCompleted && assets.TryRead(1, 1, out var state)
                && state!.Inventory.Items.Single().Quantity == 21 && state.Profile.ExtendedProperties[1] == 79
                && state.LocalSequence == 21 && state.PersistedSequence == 0 && persistence.Loads == loads,
                "Memory purchasing waited for storage, reread state or lost sequential coin/item changes.");
            Require(assets.TryRead(1, 5, out var sameShard) && sameShard!.LocalSequence == 1,
                "A blocked role monopolized its partition.");
            // Strict mutation captures the prefix and blocks only this role.
            var strictEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var strict = Task.Run(() =>
            {
                using var ownership = assets.EnterTransaction(1);
                strictEntered.SetResult();
                persistence.StrictCredit(1, 5);
            });
            await Task.Delay(30);
            Require(!strictEntered.Task.IsCompleted, "Strict mutation bypassed unsaved purchases.");
            persistence.AllowSave.Set(); await strict.WaitAsync(TimeSpan.FromSeconds(5)); await flush;
            await assets.PrepareAsync(1, 1);
            Require(assets.TryRead(1, 1, out var current) && current!.Profile.ExtendedProperties[1] == 84
                && current.Inventory.Items.Single().Quantity == 21, "Strict refresh overwrote preceding purchases.");
        }
        finally { persistence.AllowSave.Set(); }
        for (var role = 2; role <= 100; role++) await assets.FlushAsync(role);
        Require(persistence.Applied == 101, "Frozen batch merging did not preserve the hundred-role result.");
        Console.WriteLine($"VERIFIED memory: 100 roles/4 partitions; slow save isolated; initial 20 purchases plus 99 concurrent roles, elapsed_ms={watch.Elapsed.TotalMilliseconds:F3}; no repeat loads.");
    }

    internal static async Task Recovery()
    {
        await CharacterPersistenceWorkPoolTests.Run();
        await HealthQueueIsolation();
        var persistence = new MemoryPersistence { ThrowAfterCommit = true };
        await using var assets = new CharacterAssetCoordinator(persistence, new(SaveIntervalMs: 20, MaximumUnsavedAgeMs: 1000));
        await assets.PrepareAsync(1, 1);
        Buy(assets, 1); await assets.FlushAsync(1);
        Require(persistence.Applied == 1 && persistence.SaveCalls >= 2 && persistence.BatchIds.Distinct().Count() == 1,
            "Unknown commit retried with a new identity or duplicated goods.");
        var before = assets.TryRead(1, 1, out var observed) ? observed : throw new Exception("Missing assets.");
        try
        {
            assets.Purchase(1, 1, (state, allocate) =>
            {
                var item = InventoryItemFactory.CreateBase(Define(1001)!, 1);
                _ = InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 999, item, Define, allocate);
                throw new Exception("Expected capacity rejection.");
            });
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.StackFull) { }
        Require(assets.TryRead(1, 1, out var after) && after!.LocalSequence == before!.LocalSequence
            && after.Inventory.Items.SequenceEqual(before.Inventory.Items), "Rejected delivery advanced the asset sequence.");
        Dictionary<ushort, ulong>? mutable = null;
        assets.Purchase(1, 1, (state, allocate) =>
        {
            mutable = new(state.Profile.ExtendedProperties) { [1] = 98 };
            var next = InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 1,
                InventoryItemFactory.CreateBase(Define(1001)!, 1), Define, allocate);
            return new(state.Inventory, next.After, state.Profile with { ExtendedProperties = mutable }, 1001, 1, 1);
        });
        mutable![1] = 999;
        Require(assets.TryRead(1, 1, out var immutable) && immutable!.Profile.ExtendedProperties[1] == 98,
            "External receipt mutation rewrote the memory wallet.");
        var token = Guid.NewGuid(); await assets.AttachAsync(1, 1, token); await assets.DetachAsync(1, token);
        Require(assets.ActiveCharacters == 0 && persistence.State(1).Inventory.Items.Single().Quantity == 2,
            "Normal detach discarded dirty assets or leaked a role.");
        await BudgetAndConflict();
        await CoalescingDuringSave();
        await CombinedModuleWatermarks();
        await LeaseHandoff();
        await CancelledLoadHandoff();
    }

    private static async Task HealthQueueIsolation()
    {
        var persistence = new MemoryPersistence();
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(PersistenceWorkers: 2, SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        await assets.PrepareAsync(1, 1); await assets.PrepareAsync(1, 2);
        var reservation = await assets.ReserveTransactionAsync(1, invalidateAssets: false);
        var waiting = assets.QueueHealth(1, () => true);
        try
        {
            Require(await assets.QueueHealth(2, () => true).WaitAsync(TimeSpan.FromSeconds(2)) && !waiting.IsCompleted,
                "An HP reservation waiting for role A's Strict gate occupied the shared worker for B.");
        }
        finally { reservation?.Dispose(); }
        await waiting.WaitAsync(TimeSpan.FromSeconds(2));
        Require(assets.TryRead(1, 1, out _) && persistence.Loads == 2,
            "A health-only reservation invalidated the asset snapshot.");

        Interlocked.Exchange(ref persistence.BusyCharacter, 1);
        Buy(assets, 1);
        var afterPrefix = assets.QueueHealth(1, () =>
        {
            Require(!assets.InternalOperation && CharacterPersistenceWorkPool.CurrentAttempt?.WorkClass == PostgresWorkClass.Health,
                "HP bypassed strict authorization or lost its Health scheduling lane.");
            return true;
        });
        try
        {
            Require(await Task.Run(() => persistence.Entered.Wait(TimeSpan.FromSeconds(2))), "Busy asset prefix did not enter.");
            Require(await assets.QueueHealth(2, () => true).WaitAsync(TimeSpan.FromSeconds(2)) && !afterPrefix.IsCompleted,
                "HP prefix drain occupied a worker or overtook its unsaved assets.");
        }
        finally { Interlocked.Exchange(ref persistence.BusyCharacter, 0); }
        await afterPrefix.WaitAsync(TimeSpan.FromSeconds(2));
        Require(persistence.BatchIds.Distinct().Count() == 1 && persistence.Applied == 1
            && assets.TryRead(1, 1, out var saved) && saved!.PersistedSequence == 1 && saved.Profile.ExtendedProperties[1] == 99,
            "Busy retries changed the frozen batch identity, duplicated it, or invalidated HP's saved asset prefix.");
    }

    private static async Task CancelledLoadHandoff()
    {
        var persistence = new MemoryPersistence { BlockLoad = true };
        await using var assets = new CharacterAssetCoordinator(persistence);
        using var cancelled = new CancellationTokenSource();
        var load = assets.PrepareAsync(1, 1, cancelled.Token);
        Require(await Task.Run(() => persistence.LoadEntered.Wait(TimeSpan.FromSeconds(2))), "Cancelled load did not enter.");
        cancelled.Cancel();
        try { await load; throw new Exception("Cancelled load wait was accepted."); }
        catch (OperationCanceledException) { }
        var detach = assets.DetachAsync(1, Guid.NewGuid());
        try
        {
            await Task.Delay(30);
            Require(!detach.IsCompleted, "Owner was released while its earlier load could still claim the PG lease.");
        }
        finally { persistence.AllowLoad.Set(); }
        await detach;
        var reentry = Guid.NewGuid(); await assets.AttachAsync(1, 1, reentry);
        Buy(assets, 1); await assets.DetachAsync(1, reentry);
        Require(assets.ActiveCharacters == 0 && persistence.State(1).Inventory.Items.Single().Quantity == 1,
            "Cancelled load leaked an owner or broke the replacement session.");
    }

    private static async Task LeaseHandoff()
    {
        var persistence = new MemoryPersistence { BlockLeaseRenewal = true };
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 10000, LeaseRenewalIntervalMs: 20));
        var old = Guid.NewGuid(); await assets.AttachAsync(1, 1, old);
        Require(await Task.Run(() => persistence.LeaseEntered.Wait(TimeSpan.FromSeconds(2))), "Lease renewal did not enter.");
        Task? detaching = null;
        try
        {
            detaching = assets.DetachAsync(1, old); await Task.Delay(30);
            Require(!detaching.IsCompleted, "Final detach did not join its actual synchronous renewal before handing ownership off.");
        }
        finally { persistence.AllowLease.Set(); }
        await detaching!.WaitAsync(TimeSpan.FromSeconds(5));
        await assets.AttachAsync(1, 1, Guid.NewGuid());
        await Task.Delay(100);
        Buy(assets, 1); await assets.FlushAsync(1);
        Require(assets.TryRead(1, 1, out var current) && current!.LocalSequence == 1,
            "An old heartbeat result quarantined the reconnected owner.");
    }

    private static async Task BudgetAndConflict()
    {
        var persistence = new MemoryPersistence();
        var assets = new CharacterAssetCoordinator(persistence,
            new(MaximumPendingOperations: 2, SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 1,
                MaximumRetainedAssetRecords: 1024));
        await assets.PrepareAsync(1, 1); await assets.PrepareAsync(1, 5);
        await Task.Delay(30);
        for (var i = 0; i < 12; i++) Buy(assets, 1);
        for (var rejection = 0; rejection < 300; rejection++)
        {
            try
            {
                assets.Mutate(1, 1, context =>
                {
                    _ = context.AllocateItem();
                    return new CharacterAssetMutation<bool>(context.State.Inventory,
                        context.State.Profile with { ExtendedProperties = Enumerable.Range(0, 1024)
                            .ToDictionary(i => (ushort)i, i => (ulong)i) }, true);
                });
                throw new Exception("Retained data budget was not enforced.");
            }
            catch (CharacterAssetUnavailableException error)
            {
                Require(error.Message.Contains("retained asset capacity", StringComparison.Ordinal),
                    "Rejected proposals burned stable IDs or stopped at the wrong admission boundary.");
            }
        }
        Require(assets.TryRead(1, 1, out var state) && state!.LocalSequence == 12 && state.Inventory.Items.Single().Quantity == 12
            && state.Profile.ExtendedProperties.Count == 1 && state.Profile.ExtendedProperties[1] == 88,
            "Backpressure rejected after changing memory or sequence.");
        persistence.StrictCredit(1, 1); // Simulate a changed durable version before the frozen save.
        try { await assets.FlushAsync(1); throw new Exception("Stale batch overwrote the new version."); }
        catch (CharacterAssetVersionConflictException) { }
        try { Buy(assets, 1); throw new Exception("Version-conflicted owner kept accepting purchases."); }
        catch (CharacterAssetUnavailableException) { }
        Buy(assets, 5); await assets.FlushAsync(5);
        Require(persistence.State(1).Inventory.Items.Count == 0 && persistence.State(5).Inventory.Items.Single().Quantity == 1,
            "Conflict rewrote assets or quarantined an unrelated role.");
        try { await assets.DisposeAsync(); throw new Exception("Failed shutdown was reported as success."); }
        catch (AggregateException) { }
    }

    private static async Task CoalescingDuringSave()
    {
        var persistence = new MemoryPersistence { BlockCharacter = 1 };
        await using var assets = new CharacterAssetCoordinator(persistence,
            new(SaveIntervalMs: 30000, MaximumPendingOperations: 1, MaximumUnsavedAgeMs: 1));
        await assets.PrepareAsync(1, 1); await assets.PrepareAsync(1, 2);
        Buy(assets, 1);
        var prefix = assets.FlushAsync(1);
        try
        {
            Require(await Task.Run(() => persistence.Entered.Wait(TimeSpan.FromSeconds(2))), "Frozen save did not enter.");
            await Task.Delay(30);
            for (var i = 0; i < 9; i++) Buy(assets, 1);
            Buy(assets, 2); await assets.FlushAsync(2).WaitAsync(TimeSpan.FromSeconds(2));
            Require(assets.TryRead(1, 1, out var waiting) && waiting!.LocalSequence == 10
                && waiting.PersistedSequence == 0 && waiting.Inventory.Items.Single().Quantity == 10,
                "Coalescible memory work waited for age/operation count or overwritten assets.");
        }
        finally { Interlocked.Exchange(ref persistence.BlockCharacter, 0); persistence.AllowSave.Set(); }
        await prefix;
        // The newer batch can already finish, or its dirty age can still be
        // zero within the same clock millisecond. Inspect one coherent status.
        await Task.Delay(40);
        var savedStatus = assets.BufferStatus(1)!;
        Require(assets.TryRead(1, 1, out var later) && later!.LocalSequence == 10
            && later.PersistedSequence is >= 1 and <= 10 && later.Inventory.Items.Single().Quantity == 10
            && savedStatus.LocalSequence == 10 && savedStatus.PersistedSequence is >= 1 and <= 10
            && (savedStatus.PersistedSequence == 10 ? savedStatus.OldestUnsavedMilliseconds == 0
                : savedStatus.OldestUnsavedMilliseconds > 0),
            $"An old saved prefix discarded a newer memory value or its dirty watermark: status={savedStatus}.");
        await assets.FlushAsync(1);
        Require(persistence.State(1).Inventory.Items.Single().Quantity == 10 && assets.BufferStatus(1)!.OldestUnsavedMilliseconds == 0,
            "The later coalesced batch did not preserve the final assets.");
    }

    private static async Task CombinedModuleWatermarks()
    {
        var persistence = new MemoryPersistence { BlockCharacter = 1, ThrowAfterCommit = true };
        await using var assets = new CharacterAssetCoordinator(persistence, new(SaveIntervalMs: 30000));
        await assets.PrepareAsync(1, 1);
        var audit = new QuestExperienceAudit(Guid.NewGuid(), 10, 10, 1);
        var strengthening = new StrengtheningAssetReceipt(1, 1001, 1, 0, 1, 0, 1, 1, 5);
        assets.Mutate(1, 1, context => new CharacterAssetMutation<bool>(context.State.Inventory,
            context.State.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 95, [12] = 4 } }, true)
        {
            Quests = context.State.Quests with
            {
                Progress = new Dictionary<uint, QuestProgress> { [1] = new(1, QuestStatus.Completed, 2) },
                PendingExperienceAudits = [audit]
            },
            StrengtheningOperations = [strengthening]
        });
        var prefix = assets.FlushAsync(1);
        try
        {
            Require(await Task.Run(() => persistence.Entered.Wait(TimeSpan.FromSeconds(2))), "Combined module batch did not enter.");
            assets.Mutate(1, 1, context => new CharacterAssetMutation<bool>(context.State.Inventory,
                context.State.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 90, [12] = 8 } }, true)
            {
                Quests = (context.State.Quests with
                { Progress = new Dictionary<uint, QuestProgress>(context.State.Quests.Progress) { [2] = new(2, QuestStatus.Active, 1) } })
                    .WithHotbar(new(1, 2, 123))
            });
        }
        finally { Interlocked.Exchange(ref persistence.BlockCharacter, 0); persistence.AllowSave.Set(); }
        await prefix;
        Require(assets.TryRead(1, 1, out var current) && current!.Quests.Progress.ContainsKey(2)
            && current.Quests.Hotbars[1][2] == 123 && current.Profile.ExtendedProperties[12] == 8
            && current.Quests.PendingExperienceAudits.Count == 0 && current.PersistedSequence == 1,
            "An older combined module ACK replaced later currency/task/hotbar changes or retained saved audits.");
        await assets.FlushAsync(1);
        var durable = persistence.State(1);
        Require(durable.Profile.ExtendedProperties[1] == 90 && durable.Profile.ExtendedProperties[12] == 8
            && durable.Quests.Progress.ContainsKey(2) && durable.Quests.Hotbars[1][2] == 123
            && persistence.StrengtheningAudits.Count == 1 && persistence.QuestAudits.Count == 1,
            "Combined module save/replay lost its state or duplicated an audit.");
        var sequence = assets.BufferStatus(1)!.LocalSequence;
        try
        {
            assets.Mutate(1, 1, context => new CharacterAssetMutation<bool>(context.State.Inventory,
                context.State.Profile with { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 0 } }, true),
                commitMemory: _ => throw new InvalidDataException("Synthetic profile preflight failed."));
            throw new Exception("Rejected scene preflight was accepted.");
        }
        catch (InvalidDataException) { }
        Require(assets.BufferStatus(1)!.LocalSequence == sequence && assets.TryRead(1, 1, out var rejected)
            && rejected!.Profile.ExtendedProperties[1] == 90, "Profile preflight rejection changed the asset sequence or wallet.");
    }

    internal static async Task Versions(BusinessDatabaseTarget target)
    {
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("asset-versions"));
        var role = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("资产版本"), 4, new byte[32]);
        new CharacterProgressStore(target).GetOrCreate(role);
        var inventory = new InventoryStore(target, Define);
        inventory.EnsureInitial(account, role.Id, "asset-version", [new(0, 8)], []);
        new CharacterCurrencyStore(target).SetBalance(account, role.Id, 1, 100);
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        await assets.PrepareAsync(account, role.Id);
        var old = assets.TryRead(account, role.Id, out var first) ? first! : throw new Exception("Missing PG assets.");
        var item = InventoryItemFactory.CreateBase(Define(1001)!, role.Id);
        assets.Purchase(account, role.Id, (state, allocate) => new(state.Inventory,
            InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 1, item, Define, allocate).After,
            state.Profile with { ExtendedProperties = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties) { [1] = 99 } }, 1001, 1, 1));
        await assets.FlushAsync(role.Id);
        Require(assets.TryRead(account, role.Id, out var saved) && saved!.Version > old.Version && saved.PersistedSequence == 1,
            "PG asset triggers/version watermarks were not atomic.");
        var options = target.Pool!.Options;
        await using var external = BusinessDatabaseTarget.Postgres(options, target.Schema!);
        var native = new PostgresCharacterAssetPersistence(external);
        using (var db = BusinessDatabase.Open(external, readOnly: true))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT b.batch_id,b.owner_epoch,s.owner_token FROM character_asset_batches b JOIN character_asset_state s USING(character_id) WHERE character_id=@character;";
            command.Parameters.AddWithValue("@character", role.Id);
            using var reader = command.ExecuteReader(); Require(reader.Read(), "PG batch receipt is missing.");
            var id = reader.GetString(0); var epoch = reader.GetInt64(1); var token = reader.GetString(2);
            var replay = new CharacterAssetBatch(id, account, role.Id, token, epoch, old.Version, 1,
                old.Inventory, saved!.Inventory, 100, 99);
            Require(native.Save(replay) == saved.Version, "Duplicate PG batch did not resolve its prior receipt.");
            try { native.Save(replay with { Id = Guid.NewGuid().ToString("N") }); throw new Exception("Expected version conflict."); }
            catch (CharacterAssetVersionConflictException) { }
        }
        try { new CharacterCurrencyStore(external).SetBalance(account, role.Id, 1, 777); throw new Exception("Unowned writer was accepted."); }
        catch (PostgresDatabaseException) { }
        new CharacterCurrencyStore(target).SetBalance(account, role.Id, 1, 88);
        await assets.PrepareAsync(account, role.Id);
        Require(assets.TryRead(account, role.Id, out var latest) && latest!.Profile.ExtendedProperties[1] == 88
            && latest.Version > saved!.Version && latest.Inventory.Items.Single().InstanceId == saved.Inventory.Items.Single().InstanceId,
            "Legacy writer bypassed versioning, changed stable IDs or lost the asset refresh.");
        assets.Purchase(account, role.Id, (state, allocate) => new(state.Inventory,
            InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 1, item, Define, allocate).After,
            state.Profile with { ExtendedProperties = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties) { [1] = 87 } }, 1001, 1, 1));
        var mall = new ItemMallStore(target, inventory, new ItemMallCatalog(2, [new(101, 1, 1001, 1, 5)]), 100);
        Require(mall.Purchase(account, role.Id, new(101, 1, 1, 2)).Status == 0, "Strict mall order failed after ordinary purchase.");
        var delivery = mall.Pending(account).Single();
        Require(mall.Claim(account, role.Id, delivery.Id).Status == 0, "Strict mall claim failed after ordinary purchase.");
        await assets.PrepareAsync(account, role.Id);
        Require(assets.TryRead(account, role.Id, out var claimed) && claimed!.Inventory.Items.Single().Quantity == 3
            && claimed.Profile.ExtendedProperties[1] == 87 && mall.GetBalance(account).Primary == 95 && mall.Pending(account).Count == 0,
            "Strict mall transaction bypassed the prefix, lost memory goods or changed the wrong wallet.");
        for (var i = 0; i < 3; i++)
        {
            assets.Purchase(account, role.Id, (state, allocate) => new(state.Inventory,
                InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 1, item, Define, allocate).After,
                state.Profile with { ExtendedProperties = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties)
                    { [1] = state.Profile.ExtendedProperties[1] - 1 } }, 1001, 1, 1));
            await assets.FlushAsync(role.Id);
        }
        using var check = BusinessDatabase.Open(external, readOnly: true);
        using var count = check.CreateCommand();
        count.CommandText = "SELECT count(*) FROM character_asset_batches WHERE character_id=@character;";
        count.Parameters.AddWithValue("@character", role.Id);
        Require(Convert.ToInt64(count.ExecuteScalar()) == 2, "Confirmed ordinary batch receipts grew without a bound.");
    }

    private static void Buy(CharacterAssetCoordinator assets, long role) => assets.Purchase(1, role, (state, allocate) =>
    {
        var gold = CharacterCurrencyStore.PreviewDebit(state.Profile.ExtendedProperties[1], 1);
        var plan = InventoryDeliveryPlanner.Plan(state.Inventory, Define(1001)!, 1,
            InventoryItemFactory.CreateBase(Define(1001)!, role), Define, allocate);
        return new(state.Inventory, plan.After, state.Profile with
            { ExtendedProperties = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties) { [1] = gold } }, 1001, 1, 1);
    });
    private static ItemDefinition? Define(uint id) => id == 1001 ? new(id, 100, 0, null, null, "Synthetic common material") : null;
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private sealed class MemoryPersistence : ICharacterAssetPersistence
    {
        private readonly ConcurrentDictionary<long, CharacterAssetLoad> roles = new();
        private readonly ConcurrentDictionary<string, long> receipts = new();
        private long id;
        internal int Loads, Applied, SaveCalls;
        internal long BlockCharacter;
        internal long BusyCharacter;
        internal bool ThrowAfterCommit;
        internal bool BlockLeaseRenewal;
        internal bool BlockLoad;
        internal readonly ManualResetEventSlim Entered = new(), AllowSave = new();
        internal readonly ManualResetEventSlim LeaseEntered = new(), AllowLease = new();
        internal readonly ManualResetEventSlim LoadEntered = new(), AllowLoad = new();
        internal readonly ConcurrentBag<string> BatchIds = [];
        internal readonly ConcurrentBag<StrengtheningAssetReceipt> StrengtheningAudits = [];
        internal readonly ConcurrentBag<QuestExperienceAudit> QuestAudits = [];
        internal CharacterAssetLoad State(long role) => roles[role];
        public CharacterAssetLoad Load(long account, long character, string token, int reserve)
        {
            if (BlockLoad)
            {
                BlockLoad = false; LoadEntered.Set();
                Require(AllowLoad.Wait(TimeSpan.FromSeconds(5)), "Cancelled load release timed out.");
            }
            Interlocked.Increment(ref Loads);
            var state = roles.GetOrAdd(character, _ => new(new([new(0, 1)], []), CharacterInitialProfile.Create(4) with
                { ExtendedProperties = new Dictionary<ushort, ulong> { [1] = 100 } }, 0, 1, []));
            return state with { InstanceIds = ReserveInstances(reserve) };
        }
        public long Save(CharacterAssetBatch batch)
        {
            Interlocked.Increment(ref SaveCalls); BatchIds.Add(batch.Id);
            if (receipts.TryGetValue(batch.Id, out var saved)) return saved;
            if (batch.CharacterId == Interlocked.Read(ref BusyCharacter))
            { Entered.Set(); throw new CharacterPersistenceBusyException("Synthetic busy role row."); }
            if (batch.CharacterId == BlockCharacter)
            { Entered.Set(); Require(AllowSave.Wait(TimeSpan.FromSeconds(10)), "Memory save release timed out."); }
            var state = roles[batch.CharacterId];
            if (state.Version != batch.ExpectedVersion) throw new CharacterAssetVersionConflictException("Synthetic stale version.");
            var profile = batch.AfterProfile ?? state.Profile with
                { ExtendedProperties = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties) { [1] = batch.AfterGold } };
            var next = state with { Inventory = batch.After, Profile = profile, Quests = batch.AfterQuests.WithoutPendingAudits(), Version = state.Version + 1 };
            foreach (var receipt in batch.StrengtheningOperations) StrengtheningAudits.Add(receipt);
            foreach (var receipt in batch.AfterQuests.PendingExperienceAudits) QuestAudits.Add(receipt);
            roles[batch.CharacterId] = next; receipts[batch.Id] = next.Version; Interlocked.Increment(ref Applied);
            if (ThrowAfterCommit) { ThrowAfterCommit = false; throw new TimeoutException("Synthetic lost commit confirmation."); }
            return next.Version;
        }
        internal void StrictCredit(long role, ulong amount)
        {
            var state = roles[role]; var balances = new Dictionary<ushort, ulong>(state.Profile.ExtendedProperties) { [1] = state.Profile.ExtendedProperties[1] + amount };
            roles[role] = state with { Profile = state.Profile with { ExtendedProperties = balances }, Version = state.Version + 1 };
        }
        public IReadOnlyList<long> ReserveInstances(int count) => Enumerable.Range(0, count).Select(_ => Interlocked.Increment(ref id)).ToArray();
        public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases)
        {
            if (BlockLeaseRenewal)
            {
                BlockLeaseRenewal = false; LeaseEntered.Set();
                Require(AllowLease.Wait(TimeSpan.FromSeconds(5)), "Old heartbeat release timed out."); return [];
            }
            return leases.Select(l => l.Character).ToArray();
        }
        public void Release(long character, string token)
        { Require(roles.ContainsKey(character), "Released an owner before its load finished."); }
    }
}
