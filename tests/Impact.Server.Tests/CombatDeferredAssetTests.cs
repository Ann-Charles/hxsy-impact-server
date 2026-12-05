using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;

internal static class CombatDeferredAssetTests
{
    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, index), resources);
        ItemDefinition? Define(uint id) => id == 1234 ? new(id, 10, 0, null, false, "Synthetic overflow") : items.GetItem(id);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("combat-deferred"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("战斗内存资产"), 4, new byte[32]);
        new CharacterProgressStore(target).GetOrCreate(character);
        var inventory = new InventoryStore(target, Define);
        inventory.EnsureInitial(account, character.Id, "deferred-combat", [new(0, 1), new(1, 32, InventoryContainerKind.Equipment)],
            StarterInventory.ForClass(4).Select(e => new InitialInventoryItem(1, e.Slot, e.TemplateId, 1, e.BindFlags, e.Field58))
                .Append(new(1, 5, 10002, 1)).Append(new(0, 0, 10534, 2)).ToArray());
        var weapons = new PlayerWeaponResourceStore(target, new(resources, adapter), durabilityDecrementPercent: 100);
        var initial = weapons.Recalculate(account, character.Id);
        var xp = new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)), adapter);
        await using var configuration = new ServerRuntimeConfiguration(target, false);
        using var restorePolicy = DevelopmentDatabaseTestFixture.ApplyPolicy(configuration,
            policy => policy with { QuestExperienceBasisPoints = 10000, MonsterExperienceBasisPoints = 10000 },
            "deterministic deferred reward regression rates");
        var rewards = new MonsterRewardStore(target, inventory, xp, configuration);
        using (var db = BusinessDatabase.Open(target))
        {
            using var future = db.CreateCommand();
            future.CommandText = "UPDATE character_progress SET profile_json=profile_json || '{\"FutureFlag\":19}'::jsonb WHERE character_id=@character;";
            future.Parameters.AddWithValue("@character", character.Id); future.ExecuteNonQuery();
        }
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        var session = Guid.NewGuid(); await assets.AttachAsync(account, character.Id, session);
        uint HealthOutsidePartition(CharacterInitialProfile proposed)
        {
            Require(Task.Run(() => assets.TryRead(account, character.Id, out _)).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(),
                "Scene health projection ran while holding the character asset partition.");
            return 7;
        }
        var options = target.Pool!.Options;
        await using var external = BusinessDatabaseTarget.Postgres(options, target.Schema!);
        var scene = new SceneInstanceKey("deferred-combat");
        var entry = new MonsterRewardEntry(new(new(1, 0xC0000001, (uint)character.Id), Guid.NewGuid(),
            new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true), TimeSpan.Zero,
            SceneBiologyDeathPhase.CorpseRetention, TimeSpan.Zero) { RewardOwnerCharacterId = character.Id },
            new(40323, 46, [], [])) { PreparedDrops = [new(0, 0, 0, 0, 1234, 1, Field58: 1)] };
        using var directory = new SqliteTestDirectory("combat-deferred-journal");
        await using var dispatcher = new DeathRewardDispatcher(target, inventory, rewards, null, directory.Path);
        var job = dispatcher.Prepare(account, character.Id, (uint)character.Id, scene, [entry], []);
        // Prepare uses the common roller; retain this synthetic deterministic overflow.
        job = job with { Monsters = [entry] };
        Task<DeathRewardResult>? settlement = null; Task? firstFlush = null;
        Task<DeathRewardResult>? moreSettlement = null; DeathRewardWork? moreJob = null;
        MonsterRewardBatchReceipt? preview = null;
        using (var db = BusinessDatabase.Open(external)) using (var held = db.BeginTransaction())
        {
            held.LockCharacter(character.Id);
            try
            {
                await Task.Run(() =>
                {
                    var watch = Stopwatch.StartNew();
                    assets.Purchase(account, character.Id, (state, allocate) => new(state.Inventory,
                        InventoryDeliveryPlanner.Plan(state.Inventory, Define(10534)!, 1,
                            state.Inventory.Items.Single(i => i.TemplateId == 10534), Define, allocate).After,
                        state.Profile, 10534, 1, 0));
                    firstFlush = assets.FlushAsync(character.Id);
                    var cast = weapons.CommitSnapshotSkill(account, character.Id, initial, null, 4, HealthOutsidePartition, 10534);
                    Require(cast.After.Items.Single(i => i.TemplateId == 10534).Quantity == 2 && cast.Profile.CurrentHp == 7,
                        "Consumption did not apply to preceding memory purchase/live HP.");
                    var worn = weapons.CommitSnapshotWear(account, character.Id, weapons.ProjectSnapshot(cast.Profile, cast.After),
                        new FixedRandom(), null, true, 4, _ => 6);
                    Require(worn.Capability!.Weapon.Durability == initial.Capability!.Weapon.Durability - 1,
                        "Real wear did not advance the qualified memory instance.");
                    Expect(() => weapons.CommitSnapshotWear(account, character.Id, initial, new FixedRandom(), null, true, 4, _ => 6));
                    settlement = dispatcher.Submit(job);
                    Require(dispatcher.TryTakePreview(job.Id, out var accepted) && !settlement.IsCompleted,
                        "Reward publication waited for PG or durable completion falsely succeeded.");
                    preview = accepted!.Monsters;
                    Require(preview!.Profile.Experience == 46 && preview.Settlements.Single().Receipt.Ground.Count == 1,
                        "Memory XP/full-bag drop did not use the ordinary reward plan.");
                    // The drop was staged before any ground lease existed.
                    using var ground = rewards.AcquireGround(scene, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    var treasure = ground.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Single();
                    ExpectInventory(() => rewards.PickUp(account, character.Id, scene, new(0, 0), treasure.ActorId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                    var resource = weapons.ProjectSnapshot(accepted.Monsters!.Profile, worn.After);
                    resource = weapons.CommitSnapshotSkill(account, character.Id, resource, null, 4, _ => 5, 10534);
                    resource = weapons.CommitSnapshotSkill(account, character.Id, weapons.ProjectSnapshot(resource.Profile, resource.After), null, 4, _ => 4, 10534);
                    var pickup = rewards.PickUp(account, character.Id, scene, new(0, 0), treasure.ActorId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    Require(pickup is not null && pickup.Value.After.Items.Any(i => i.TemplateId == 1234)
                        && rewards.PickUp(account, character.Id, scene, new(0, 0), treasure.ActorId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) is null,
                        "Deferred pickup duplicated or waited for persistence.");
                    Require(rewards.TrySettleDeferred(account, character.Id, scene, [entry], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), null, out var duplicate)
                        && duplicate!.Settlements.Single().Receipt.Duplicate, "Pending incarnation replayed its reward.");
                    var more = Enumerable.Range(2, 16).Select(sequence => entry with
                    {
                        Death = entry.Death with { Incarnation = Guid.NewGuid(), Death = new(sequence, 0xC0000001, (uint)character.Id) },
                        PreparedDrops = []
                    }).ToArray();
                    moreJob = dispatcher.Prepare(account, character.Id, (uint)character.Id, scene, more, []) with { Monsters = more };
                    moreSettlement = dispatcher.Submit(moreJob);
                    Require(dispatcher.TryTakePreview(moreJob.Id, out var grown) && grown!.Monsters!.Profile is { Level: 2, Experience: 239 }
                        && !moreSettlement.IsCompleted, "Second reward/level growth queued behind the first PG save.");
                    Console.WriteLine($"VERIFIED blocked PG: memory purchase/three casts/real wear/XP/drop/pickup completed, ms={watch.Elapsed.TotalMilliseconds:F3}; durable save still pending.");
                }).WaitAsync(TimeSpan.FromSeconds(3));
                Require(!firstFlush!.IsCompleted && Scalar(external, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == 0,
                    "Blocked row was already durably mutated.");
                // Health-only checkpoint does not participate in the asset version;
                // later ordinary progress save must preserve it and unknown JSON.
                using var health = db.CreateCommand(); health.Transaction = held;
                health.CommandText = "UPDATE character_vitals SET current_hp=0 WHERE character_id=@character;";
                health.Parameters.AddWithValue("@character", character.Id); health.ExecuteNonQuery();
                held.Commit();
            }
            catch { held.Rollback(); throw; }
        }
        await firstFlush!; await assets.FlushAsync(character.Id); var saved = await settlement!.WaitAsync(TimeSpan.FromSeconds(10));
        await moreSettlement!.WaitAsync(TimeSpan.FromSeconds(10));
        Require(saved.Monsters!.Profile.Experience == 46 && Scalar(external, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == 17
            && Scalar(external, $"SELECT COUNT(*) FROM ground_treasures WHERE owner_character_id={character.Id};") == 0
            && Scalar(external, $"SELECT current_hp FROM character_vitals WHERE character_id={character.Id};") == 0
            && Scalar(external, $"SELECT (profile_json->>'FutureFlag')::bigint FROM character_progress WHERE character_id={character.Id};") == 19,
            "Reward receipt, pickup and XP were not atomic or overwrote current HP/unknown fields.");
        var savedInventory = inventory.Get(account, character.Id);
        try
        {
            using var db = BusinessDatabase.Open(external); using var stale = db.CreateCommand();
            stale.CommandText = "UPDATE character_progress SET experience_low=999,experience_high=0 WHERE character_id=@character;";
            stale.Parameters.AddWithValue("@character", character.Id); stale.ExecuteNonQuery();
            throw new Exception("Unowned permanent progress update was accepted.");
        }
        catch (PostgresDatabaseException) { }
        var replacement = Guid.NewGuid();
        await assets.DetachAsync(character.Id, session); await assets.AttachAsync(account, character.Id, replacement);
        Require(assets.TryRead(account, character.Id, out var reloaded) && reloaded!.Inventory.Items.SequenceEqual(savedInventory.Items)
            && reloaded.Profile is { Level: 2, Experience: 239 } && !reloaded.Inventory.Items.Any(i => i.TemplateId == 10534),
            "Reconnect lost memory consumption, stable instance identity or XP.");
        // Restart after commit but before intent removal uses original PG receipts.
        await assets.DetachAsync(character.Id, replacement);
        File.WriteAllBytes(Path.Combine(directory.Path, $"{job.Id:N}.json"), JsonSerializer.SerializeToUtf8Bytes(job));
        File.WriteAllBytes(Path.Combine(directory.Path, $"{moreJob!.Id:N}.json"), JsonSerializer.SerializeToUtf8Bytes(moreJob));
        await dispatcher.RecoverAsync();
        Require(Scalar(external, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == 17, "Journal replay duplicated a death receipt.");
        using (var db = BusinessDatabase.Open(external, readOnly: true))
        {
            using var wal = db.CreateCommand();
            wal.CommandText = "SELECT current_setting('wal_level'),current_setting('fsync'),current_setting('synchronous_commit'),current_setting('full_page_writes');";
            using var reader = wal.ExecuteReader(); reader.Read();
            Console.WriteLine($"PG durability settings: wal_level={reader.GetString(0)}, fsync={reader.GetString(1)}, synchronous_commit={reader.GetString(2)}, full_page_writes={reader.GetString(3)}.");
        }
        await VerifyRetiredRewardRetry(target, assets, character, inventory, rewards, entry, scene, directory.Path);
        directory.Complete();
    }
    private static async Task VerifyRetiredRewardRetry(BusinessDatabaseTarget target, CharacterAssetCoordinator assets,
        Character character, InventoryStore inventory, MonsterRewardStore rewards, MonsterRewardEntry original,
        SceneInstanceKey scene, string directory)
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = "49999"; fields[2] = "Retired reward retry fixture"; fields[3] = "1"; fields[4] = "1";
        fields[11] = "#:If_CharLevel 1 2"; fields[14] = "#:";
        fields[15] = "#:MonsterKilled 40323 1 0"; fields[19] = "#:RewardGold 1 1";
        var definition = QuestDefinition.Parse(fields);
        var failOnce = false;
        var quests = new NativeQuestStore(target, id =>
        {
            if (failOnce) { failOnce = false; throw new IOException("Injected quest failure after the asset save."); }
            return id == definition.Id ? definition : null;
        }, QuestTransactionalEffects.ForInventoryRewards(inventory));
        Require(quests.Execute(character.AccountId, character.Id, definition.Id, QuestOperation.Accept).Planning.Success,
            "Retired retry quest did not accept.");
        await using var dispatcher = new DeathRewardDispatcher(target, inventory, rewards, quests,
            Path.Combine(directory, "retired-retry"));
        var reloadingSession = Guid.NewGuid();
        await assets.AttachAsync(character.AccountId, character.Id, reloadingSession);
        using (var db = BusinessDatabase.Open(target)) using (var tx = db.BeginTransaction())
        { BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id); tx.Commit(); }
        Require(!assets.TryRead(character.AccountId, character.Id, out _), "Compatibility transaction did not invalidate the owner.");
        var delayedEntry = original with { Death = original.Death with { Incarnation = Guid.NewGuid() }, PreparedDrops = [] };
        var delayedJob = dispatcher.Prepare(character.AccountId, character.Id, (uint)character.Id, scene, [delayedEntry], []);
        var delayed = dispatcher.Submit(delayedJob);
        var previewWait = Stopwatch.StartNew();
        DeathRewardResult? delayedPreview = null;
        while (!dispatcher.TryTakePreview(delayedJob.Id, out delayedPreview) && previewWait.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(10);
        Require(delayedPreview?.Monsters is not null && delayedPreview.Monsters.Settlements.All(s => !s.Receipt.Duplicate),
            "Unloaded live owner fell back to the database instead of reloading and publishing a memory reward.");
        await delayed.WaitAsync(TimeSpan.FromSeconds(10));
        await assets.DetachAsync(character.Id, reloadingSession);
        Console.WriteLine("VERIFIED live snapshot invalidation: reward reloads owner outside scene/input gates, publishes memory preview and persists through the shared asset batch.");
        foreach (var replace in new[] { false, true })
        {
            var session = Guid.NewGuid();
            await assets.AttachAsync(character.AccountId, character.Id, session);
            var death = original.Death with { Incarnation = Guid.NewGuid(), Death = original.Death.Death with { Sequence = replace ? 20 : 19 } };
            var entry = original with { Death = death, PreparedDrops = [] };
            Require(assets.TryRead(character.AccountId, character.Id, out var initial), "Retry asset owner did not load.");
            var beforeXp = initial!.Profile.Experience;
            var beforeReceipts = Scalar(target, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};");
            var job = dispatcher.Prepare(character.AccountId, character.Id, (uint)character.Id, scene, [entry], [death]);
            failOnce = true;
            try
            {
                await dispatcher.Submit(job).WaitAsync(TimeSpan.FromSeconds(10));
                throw new InvalidOperationException("The post-save quest failure was not injected.");
            }
            catch (IOException) { }
            dispatcher.ForgetPreview(job.Id);
            Require(Scalar(target, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == beforeReceipts + 1,
                "Injected quest failure occurred before the death assets were saved.");
            await assets.DetachAsync(character.Id, session);
            var replacement = Guid.NewGuid();
            if (replace) await assets.AttachAsync(character.AccountId, character.Id, replacement);
            try
            {
                var retried = await dispatcher.Submit(job).WaitAsync(TimeSpan.FromSeconds(10));
                // Check before GetOrCreate's legacy transaction invalidates it.
                if (replace)
                    Require(assets.TryRead(character.AccountId, character.Id, out var ready)
                        && ready!.Profile.Experience == beforeXp + 46,
                        "Task completion left the replacement memory owner invalidated or stale.");
                Require(retried.Monsters!.Settlements.Single().Receipt.Duplicate
                    && new CharacterProgressStore(target).GetOrCreate(character).Experience == beforeXp + 46
                    && quests.ReadObjectives(character.AccountId, character.Id, definition.Id)[1] == 1,
                    "Retired reward retry waited on an obsolete owner, repeated XP or lost the quest event.");
            }
            finally { if (replace) await assets.DetachAsync(character.Id, replacement); }
        }
        Console.WriteLine("VERIFIED retired/replaced owners: saved death assets + failed quest resume from PG receipts without restarting the host or repeating XP.");
    }

    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom { public int Next(int limit) => 0; }
    private static long Scalar(BusinessDatabaseTarget target, string sql)
    { using var db = BusinessDatabase.Open(target, readOnly: true); using var cmd = db.CreateCommand(); cmd.CommandText = sql; return Convert.ToInt64(cmd.ExecuteScalar()); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Stale weapon accepted."); }
    private static void ExpectInventory(Action action) { try { action(); } catch (InventoryOperationException) { return; } throw new Exception("Full bag pickup accepted."); }
}
