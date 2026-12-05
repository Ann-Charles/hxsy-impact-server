using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class DeathRewardRoundTripTests
{
    internal static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("death-roundtrip-tests");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var experience = new CharacterExperienceStore(new(resources), equipment, adapter);
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("death-roundtrips"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("奖励往返验证"), 4, new byte[32]);
        var progress = new CharacterProgressStore(target); progress.GetOrCreate(character);
        var inventory = new InventoryStore(target, id => id == 1234
            ? new(id, 10, 0, null, false, "Synthetic stack") : items.GetItem(id));
        inventory.EnsureInitial(account, character.Id, "roundtrips", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)],
            [new(0, 0, 1234, 8, Field58: 1)]);
        await using var configuration = new ServerRuntimeConfiguration(target, false);
        using var restorePolicy = DevelopmentDatabaseTestFixture.ApplyPolicy(configuration,
            policy => policy with { QuestExperienceBasisPoints = 10000, MonsterExperienceBasisPoints = 10000 },
            "deterministic reward regression rates");
        var store = new MonsterRewardStore(target, inventory, experience, configuration);
        var scene = new SceneInstanceKey("roundtrip-scene");
        var active = new WeaponAttributePercentages(0, 0, 0, 0, 0, 0);
        var sequence = 0L;
        MonsterRewardEntry Death(ulong xp = 46, int quantity = 0) => new(new(new(++sequence, 0xC0000001, (uint)character.Id),
            Guid.NewGuid(), new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 100, true),
            TimeSpan.Zero, SceneBiologyDeathPhase.CorpseRetention, TimeSpan.Zero) { RewardOwnerCharacterId = character.Id },
            new(40323, xp, quantity == 0 ? [] : [new(1234, quantity, 100_000_000, new(0, 0, 0, 0, 1234, 1, Field58: 1))], []));

        var one = store.SettleBatch(account, character.Id, scene, [Death()], 100, active);
        var deaths = Enumerable.Range(0, 16).Select(_ => Death()).ToArray();
        var many = store.SettleBatch(account, character.Id, scene, deaths, 100, active);
        // Crossing a level boundary patches typed MaxHp and stat points once.
        // It does not add one query for every monster in the batch.
        Require(many.DatabaseCommands <= one.DatabaseCommands + 2 && many.DatabaseCommands <= 12,
            $"XP-only batch database work grew per death: one={one.DatabaseCommands}, sixteen={many.DatabaseCommands}.");
        Require(many.Settlements.Count == 16 && many.Profile is { Level: 2, Experience: 239 },
            "Snapshot reuse changed sequential XP/upgrade semantics.");
        var noGrowthOne = store.SettleBatch(account, character.Id, scene, [Death(0)], 100, active);
        var noGrowthMany = store.SettleBatch(account, character.Id, scene,
            Enumerable.Range(0, 16).Select(_ => Death(0)).ToArray(), 100, active);
        Require(noGrowthOne.DatabaseCommands == noGrowthMany.DatabaseCommands && noGrowthMany.DatabaseCommands <= 10,
            $"Same-level batch query count grew per death: one={noGrowthOne.DatabaseCommands}, sixteen={noGrowthMany.DatabaseCommands}.");
        var persisted = inventory.Get(account, character.Id);
        Require(many.After.Items.SequenceEqual(persisted.Items) && many.Before.Items.SequenceEqual(many.After.Items),
            "XP-only receipt inventory differs from persistence.");
        var audits = Scalar(target, $"SELECT COUNT(*) FROM experience_reward_audit WHERE character_id={character.Id};");
        var repeats = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            store.SettleBatch(account, character.Id, scene, deaths, 100, active,
                randomBelow: _ => throw new InvalidOperationException("Duplicate reward re-rolled loot.")))));
        Require(repeats.All(r => r.Settlements.All(s => s.Receipt.Duplicate))
            && Scalar(target, $"SELECT COUNT(*) FROM experience_reward_audit WHERE character_id={character.Id};") == audits,
            "Concurrent batch reservation replayed rewards/audits.");

        var repeated = Death(0);
        var sameBatch = store.SettleBatch(account, character.Id, scene, [repeated, repeated], 100);
        Require(!sameBatch.Settlements[0].Receipt.Duplicate && sameBatch.Settlements[1].Receipt.Duplicate,
            "Repeated incarnation within one input batch was rewarded twice.");
        using var lease = store.AcquireGround(scene, 100);
        var fallback = store.SettleBatch(account, character.Id, scene, [Death(0, 5), Death(0, 2)], 100, randomBelow: _ => 0);
        Require(fallback.Settlements[0].Receipt.Ground.Single().Item.Quantity == 5
            && fallback.Settlements[0].Receipt.After.Items.Single().Quantity == 8
            && fallback.Settlements[1].Receipt.Before.Items.Single().Quantity == 8
            && fallback.After.Items.Single().Quantity == 10
            && fallback.After.Items.SequenceEqual(inventory.Get(account, character.Id).Items)
            && lease.Snapshot(100).Single().Item.Quantity == 5,
            "A failed partial merge poisoned the next reward snapshot or committed ground projection.");
        var receipts = Scalar(target, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};");
        var pending = Death(46, 1);
        try
        {
            store.SettleBatch(account, character.Id, scene, [pending], 100, active,
                validate: _ => throw new InvalidDataException("final validation rejected"), randomBelow: _ => 0);
            throw new InvalidOperationException("Rejected reward succeeded.");
        }
        catch (InvalidDataException) { }
        Require(Scalar(target, $"SELECT COUNT(*) FROM monster_reward_receipts WHERE character_id={character.Id};") == receipts
            && Scalar(target, $"SELECT COUNT(*) FROM experience_reward_audit WHERE character_id={character.Id};") == audits + 3
            && lease.Snapshot(100).Count == 1 && progress.GetOrCreate(character).Experience == 239,
            "Final rejection leaked reserved receipt, XP, audit or ground projection.");
        var retried = store.SettleBatch(account, character.Id, scene, [pending], 100, active, randomBelow: _ => 0);
        Require(!retried.Settlements.Single().Receipt.Duplicate && lease.Snapshot(100).Count == 2,
            "Rolled-back reservation prevented a legitimate retry.");

        // New instance identities returned by the common insertion path must
        // match the complete persisted item, including optional quality fields.
        inventory.Discard(account, character.Id, new(0, 0), 10);
        var inserted = store.SettleBatch(account, character.Id, scene, [Death(0, 3)], 100, randomBelow: _ => 0);
        Require(inserted.After.Items.Single().InstanceId > 0
            && inserted.After.Items.SequenceEqual(inventory.Get(account, character.Id).Items),
            "RETURNING identity or projected inventory fields differ from persistence.");
        Console.WriteLine($"VERIFIED {(target.IsPostgres ? "PG" : "SQLite")}: one death commands={one.DatabaseCommands}, ms={one.PersistenceMilliseconds:F3}; sixteen commands={many.DatabaseCommands}, ms={many.PersistenceMilliseconds:F3}; sequential upgrade, replay, partial-merge fallback, identities and rollback pass.");
    }

    private static long Scalar(BusinessDatabaseTarget target, string sql)
    {
        using var c = BusinessDatabase.Open(target); using var cmd = c.CreateCommand(); cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
