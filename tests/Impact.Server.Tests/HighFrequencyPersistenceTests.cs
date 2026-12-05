using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class HighFrequencyPersistenceTests
{
    public static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("frequency-tests");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    public static async Task Verify(BusinessDatabaseTarget target)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages), resources);
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new ClientMainWeaponCatalog(resources, adapter);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var experience = new CharacterExperienceStore(new(resources), equipment, adapter);
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("frequency-fixture"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("频率验证"), 4, new byte[32]);
        var progress = new CharacterProgressStore(target); progress.GetOrCreate(character);
        var inventory = new InventoryStore(target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "frequency-fixture",
            [new(0, 8), new(1, 18, InventoryContainerKind.Equipment)],
            [new(1, 5, 10002, 1, Field58: 100), new(0, 0, 10534, 2)]);
        var store = new PlayerWeaponResourceStore(target, weapons);
        var initial = store.Recalculate(account, character.Id);
        if (!target.IsPostgres)
        {
            Execute(target, "CREATE TABLE test_write_counts(kind TEXT PRIMARY KEY, amount BIGINT NOT NULL); INSERT INTO test_write_counts VALUES('profile',0),('ground',0),('inventory',0);");
            Execute(target, """
                CREATE TRIGGER test_profile AFTER UPDATE ON character_progress BEGIN UPDATE test_write_counts SET amount=amount+1 WHERE kind='profile'; END;
                CREATE TRIGGER test_ground AFTER DELETE ON ground_treasures BEGIN UPDATE test_write_counts SET amount=amount+1 WHERE kind='ground'; END;
                CREATE TRIGGER test_inventory AFTER UPDATE ON inventory_items BEGIN UPDATE test_write_counts SET amount=amount+1 WHERE kind='inventory'; END;
                """);
        }
        // PG observes only this role's MVCC row identities. No global triggers
        // or counter tables are installed in the selected development schema.
        var profileStamp = Stamp(target, character.Id, profile: true);
        var inventoryStamp = Stamp(target, character.Id, profile: false);
        var permanentJson = ProfileJson(target, character.Id);
        var active = new WeaponAttributePercentages(5, 0, 0, 0, 0, 0);
        for (var i = 0; i < 20; i++)
        {
            var percent = i % 2 == 0 ? active : new(10, 0, 0, 0, 0, 0);
            var projected = store.Project(account, character.Id, percent);
            Require(projected.Profile.DerivedField72 > initial.Profile.DerivedField72, "Temporary percentage did not affect live damage.");
            store.Recalculate(account, character.Id, percent);
        }
        Require((target.IsPostgres ? Stamp(target, character.Id, true) == profileStamp : Count(target, "profile") == 0) && ProfileJson(target, character.Id) == permanentJson,
            "Repeated Fury transitions rewrote the permanent profile.");
        var boosted = store.Project(account, character.Id, active).Capability!;
        store.CommitSkill(account, character.Id, boosted, active);
        store.CommitOrdinary(account, character.Id, boosted, new FixedRandom(99), active);
        Require(target.IsPostgres
            ? Stamp(target, character.Id, true) == profileStamp && Stamp(target, character.Id, false) == inventoryStamp
            : Count(target, "profile") == 0 && Count(target, "inventory") == 0,
            "No-wear combat generated a profile/inventory write.");
        var worn = store.CommitOrdinary(account, character.Id, boosted, new FixedRandom(0), active);
        Require(worn.DurabilityChanged && (target.IsPostgres
            ? Stamp(target, character.Id, false) != inventoryStamp && Stamp(target, character.Id, true) == profileStamp
            : Count(target, "inventory") == 1 && Count(target, "profile") == 0),
            "Actual wear lost its mutation or persisted temporary attributes.");
        store.CommitSkill(account, character.Id, worn.Capability!, active, consumeItemTemplate: 10534);
        Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 10534).Quantity == 1,
            "Real skill consumption was attempted in a read-only transaction.");

        if (target.IsPostgres)
        {
            using var writer = BusinessDatabase.Open(target);
            using var tx = writer.BeginTransaction();
            tx.LockCharacter(character.Id);
            await Task.Run(() =>
            {
                store.Project(account, character.Id, active);
                _ = new CharacterLocationStore(target).Get(account, character.Id);
            }).WaitAsync(TimeSpan.FromSeconds(3));
        }

        await using var configuration = new ServerRuntimeConfiguration(target, false);
        var previousPolicy = configuration.Current.Runtime;
        var configured = configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with
        { DeathSettlementBatchSize = 4, GroundCleanupBatchSize = 1, GroundCleanupMilliseconds = 1000,
            QuestExperienceBasisPoints = 10000, MonsterExperienceBasisPoints = 10000 }, "bounded settlement fixture"));
        using var restorePolicy = new PolicyRestore(configuration, previousPolicy, configured.Runtime);
        var rewards = new MonsterRewardStore(target, inventory, experience, configuration);
        var scene = new SceneInstanceKey(DevelopmentDatabaseTestFixture.Qualify("frequency-scene"));
        var definition = new MonsterRewardDefinition(40323, 46, [], []);
        MonsterRewardEntry Death(long sequence) => new(new(new(sequence, 0xC0000001, (uint)character.Id), Guid.NewGuid(),
            new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 100, true),
            TimeSpan.Zero, SceneBiologyDeathPhase.CorpseRetention, TimeSpan.Zero)
            { RewardOwnerCharacterId = character.Id }, definition);
        var deaths = Enumerable.Range(1, 3).Select(i => Death(i)).ToArray();
        var settled = rewards.SettleBatch(account, character.Id, scene, deaths, 100, active);
        Require(settled.Profile.Experience == 138 && settled.Settlements.All(s => !s.Receipt.Duplicate)
            && (target.IsPostgres || Count(target, "profile") == 1), "Batch failed per-death credit or did more than one profile merge.");
        Require(progress.GetOrCreate(character).DerivedField72 == initial.Profile.DerivedField72
            && settled.Profile.DerivedField72 > initial.Profile.DerivedField72,
            "Reward batch confused permanent and temporary attributes.");
        var duplicates = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            rewards.SettleBatch(account, character.Id, scene, deaths, 100, active,
                randomBelow: _ => throw new InvalidOperationException("Duplicate re-rolled loot.")))));
        Require(duplicates.All(b => b.Settlements.All(s => s.Receipt.Duplicate)) && (target.IsPostgres || Count(target, "profile") == 1),
            "Concurrent duplicate batches credited assets or rewrote the profile.");
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = "4000000000"; fields[2] = "Bounded death quest fixture";
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
        fields[15] = "#:MonsterKilled 40323 3 0"; fields[19] = "#:RewardGold 1 1";
        var questDefinition = QuestDefinition.Parse(fields);
        var quests = new NativeQuestStore(target, id => id == questDefinition.Id ? questDefinition : null,
            QuestTransactionalEffects.ForInventoryRewards(inventory), configuration: configuration);
        Require(quests.Execute(account, character.Id, questDefinition.Id, QuestOperation.Accept).Planning.Success,
            "Synthetic batch quest did not accept.");
        var questBatch = quests.RecordOwnedDeaths(account, character.Id, (uint)character.Id, deaths.Select(d => d.Death).ToArray(), scene, 100);
        Require(questBatch.All(c => c is { Duplicate: false }) && quests.ReadObjectives(account, character.Id, questDefinition.Id)[1] == 3,
            "Bounded quest death batch lost objective counts.");
        Require(quests.RecordOwnedDeaths(account, character.Id, (uint)character.Id, deaths.Select(d => d.Death).ToArray(), scene, 100)
            .All(c => c is { Duplicate: true }), "Quest batch replay was not idempotent.");
        var innocent = Death(8).Death;
        var conflicting = deaths[0].Death with { FinalActor = deaths[0].Death.FinalActor with { BiologyId = 40324 } };
        Expect<InvalidDataException>(() => quests.RecordOwnedDeaths(account, character.Id, (uint)character.Id,
            [innocent, conflicting], scene, 100));
        Require(Scalar(target, $"SELECT COUNT(*) FROM character_quest_event_receipts WHERE character_id={character.Id};") == 3,
            "Conflicting quest batch leaked its preceding new receipt.");
        var saved = ProfileJson(target, character.Id);
        var inventoryBefore = inventory.Get(account, character.Id);
        var rejected = new[] { Death(4), Death(5) };
        var drop = new InventoryItem(0, 0, 0, 0, 10534, 1);
        rejected[0] = rejected[0] with { Definition = new(40323, 46, [new(10534, 1, 100_000_000, drop)], []) };
        Expect<InvalidDataException>(() => rewards.SettleBatch(account, character.Id, scene, rejected, 100, active,
            validate: _ => throw new InvalidDataException("rejected final scene preflight"), randomBelow: _ => 0));
        Require(ProfileJson(target, character.Id) == saved && (target.IsPostgres || Count(target, "profile") == 1)
            && inventory.Get(account, character.Id).Items.SequenceEqual(inventoryBefore.Items)
            && Scalar(target, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == 3,
            "Rejected batch leaked XP, inventory, receipt or audit writes.");
        Expect<ArgumentOutOfRangeException>(() => rewards.SettleBatch(account, character.Id, scene,
            Enumerable.Range(0, 5).Select(_ => Death(6)).ToArray(), 100));

        foreach (var pair in new[] { (scene.MapId, 1L), (scene.MapId, 2L), (scene.MapId, 99999L), ("other-scene", 1L) })
        {
            using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand();
            cmd.CommandText = target.IsPostgres
                ? "INSERT INTO ground_treasures(owner_character_id,map_key,instance_id,x,y,item_json,expires_utc_ms) VALUES(@owner,@scene,0,0,0,@item::jsonb,@expiry);"
                : "INSERT INTO ground_treasures(owner_character_id,map_key,instance_id,x,y,item_json,expires_utc_ms) VALUES(@owner,@scene,0,0,0,@item,@expiry);";
            cmd.Parameters.AddWithValue("@owner", character.Id); cmd.Parameters.AddWithValue("@scene", pair.Item1);
            cmd.Parameters.AddWithValue("@item", JsonSerializer.Serialize(drop)); cmd.Parameters.AddWithValue("@expiry", pair.Item2);
            cmd.ExecuteNonQuery();
        }
        rewards.Settle(account, character.Id, scene, Death(7).Death, definition, 100, active);
        Require(target.IsPostgres
            ? Scalar(target, $"SELECT COUNT(*) FROM ground_treasures WHERE owner_character_id={character.Id};") == 4
            : Count(target, "ground") == 0, "A death settlement still performed global expired-ground cleanup.");
        Require(rewards.MaintainExpiredGround(scene, 100) == 1 && rewards.MaintainExpiredGround(scene, 100) == 0
            && rewards.MaintainExpiredGround(scene, 1100) == 1 && rewards.MaintainExpiredGround(scene, 2100) == 0,
            "Ground maintenance lost its row bound, shared throttle or no-op behavior.");
        Require(Scalar(target, $"SELECT COUNT(*) FROM ground_treasures WHERE owner_character_id={character.Id};") == 2
            && rewards.ReadGround(scene, 2100).Single().ExpiresUtcMs == 99999,
            "Cleanup deleted a live treasure or another scene's rows.");
        Console.WriteLine($"VERIFIED {(target.IsPostgres ? "PG" : "SQLite")}: temporary projections/recalculations leave profile row identity unchanged; actual wear/skill consume commit; 3 deaths preserve batched XP; concurrent replay/rollback and bounded expiry pass.");
    }

    private sealed class FixedRandom(int value) : ICandidateOrdinaryMeleeRandom { public int Next(int upperExclusive) => value; }
    private sealed class PolicyRestore(ServerRuntimeConfiguration configuration, ServerRuntimePolicy previous,
        ServerRuntimePolicy applied) : IDisposable
    {
        public void Dispose()
        {
            configuration.Reload();
            var current = configuration.Current;
            // Preserve an independent configuration edit made during the test.
            if (current.Runtime == applied)
                configuration.Update(new(current.Revision, previous, "restore concentrated regression policy"));
            else Console.WriteLine("Runtime policy changed independently; regression restoration did not overwrite it.");
        }
    }
    private static string ProfileJson(BusinessDatabaseTarget target, long character)
    {
        using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@character;";
        cmd.Parameters.AddWithValue("@character", character); return cmd.ExecuteScalar()!.ToString()!;
    }
    private static string Stamp(BusinessDatabaseTarget target, long character, bool profile)
    {
        if (!target.IsPostgres) return "sqlite-trigger-counted";
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = profile
            ? "SELECT xmin::text FROM character_progress WHERE character_id=@id;"
            : "SELECT COALESCE(string_agg(instance_id::text || ':' || xmin::text,',' ORDER BY instance_id),'') FROM inventory_items WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", character); return (string)command.ExecuteScalar()!;
    }
    private static long Count(BusinessDatabaseTarget target, string kind)
    {
        using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT amount FROM test_write_counts WHERE kind=@kind;";
        cmd.Parameters.AddWithValue("@kind", kind); return Convert.ToInt64(cmd.ExecuteScalar());
    }
    private static long Scalar(BusinessDatabaseTarget target, string sql)
    { using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand(); cmd.CommandText = sql; return Convert.ToInt64(cmd.ExecuteScalar()); }
    private static void Execute(BusinessDatabaseTarget target, string sql)
    { using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
