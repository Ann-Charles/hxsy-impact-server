using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class MonsterRewardTests
{
    public static async Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var items = new ClientItemCatalog(new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256, packages), resources);
        var catalog = new ClientMonsterRewardCatalog(resources, items.GetItem,
            new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256, packages));
        Require(catalog.Get(40323).BaseExperience == 46 && catalog.Get(45259).BaseExperience == 2555,
            "Low and level101 monsters did not use the same current original41 experience mapping.");
        var boss = catalog.Get(45318);
        Require(boss.BaseExperience == 988630 && boss.NormalDrops.Count > 0 && boss.ExtraDrops.Count > 0,
            "Level103 boss ordinary/extra groups were merged or lost.");
        Require(catalog.Get(41071).NormalDrops.Select(v => v.TemplateId).Contains(10067u),
            "Current boss candidates used surrogate IDs or old server data.");

        Require(catalog.Get(40732).BaseExperience == 675 && catalog.Get(40845).BaseExperience == 2430
            && catalog.Get(40727).BaseExperience == 11250 && catalog.Get(40840).BaseExperience == 112500,
            "Dungeon difficulty did not preserve its original biology source.");
        Require(catalog.Get(45325).BaseExperience == 42708 && catalog.Get(45791).BaseExperience == 21750000,
            "High-level dungeon ordinary/boss experience did not use canonical sources.");

        Require(catalog.Get(55621).BaseExperience == 13798 && catalog.Get(55638).BaseExperience == 229964,
            "Exactly level101 dungeon sources were flattened to the ordinary monster experience.");

        using var directory = new SqliteTestDirectory("monster-reward-tests");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("monster-rewards");
        var character = characters.Create(account, 0, "奖励测试", 4, [1, 2, 3]);
        var other = characters.Create(account, 1, "掉落隔离", 4, [1, 2, 3]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character); progress.GetOrCreate(other);
        var inventory = new InventoryStore(path, id => id == 1234 ? new(id, 10, 0, null, false, "Synthetic stack") : items.GetItem(id));
        inventory.EnsureInitial(account, character.Id, "rewards", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)],
            [new(0, 0, 1234, 8, Field58: 1)]);
        inventory.EnsureInitial(account, other.Id, "rewards", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)], []);
        var experience = new CharacterExperienceStore(new(resources), new(resources, items.GetItem, new(resources)));
        var store = new MonsterRewardStore(path, inventory, experience);
        var prototype = new InventoryItem(0, 0, 0, 0, 1234, 1, Field58: 1);
        var definition = new MonsterRewardDefinition(40323, 46, [new(1234, 5, 100_000_000, prototype)], []);
        var clock = new Clock();
        var scene = new SharedSceneInstance(new("reward-fixture"),
            [new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 100, DeathCleanupProfile: new(false))], clock);
        var owner = scene.RegisterPlayer((uint)character.Id, character.Id, new(0, 0), 100, 100);
        var stranger = scene.RegisterPlayer((uint)other.Id, other.Id, new(0, 0), 100, 100);
        var target = scene.Snapshot().Actors.Single(v => v.Kind == SceneActorKind.Biology);
        scene.TryDamage(owner, target.ActorId, 1, 1);
        scene.TryDamage(stranger, target.ActorId, 99, 1);
        clock.Advance(TimeSpan.FromMilliseconds(500));
        var death = scene.ReadBiologyDeathNotifications().Single();
        Require(death.RewardOwnerCharacterId == character.Id && death.Death.KillerActorId == stranger.ActorId,
            "Reward ownership was replaced by the last hit.");
        const long now = 10000;
        var first = store.Settle(account, character.Id, scene.Key, death, definition, now, randomBelow: _ => 0);
        Require(!first.Duplicate && first.Profile.Experience == 46 && first.Ground.Count == 1
            && inventory.Get(account, character.Id).Items.Single().Quantity == 8 && first.Ground[0].Item.Quantity == 5,
            "Full bag lost XP/drop or retained a partial merge before ground fallback.");
        var simultaneous = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            store.Settle(account, character.Id, scene.Key, death, definition, now, randomBelow: _ => throw new Exception("Duplicate rolled again")))));
        Require(simultaneous.All(v => v.Duplicate) && progress.GetOrCreate(character).Experience == 46
            && store.ReadGround(scene.Key, now).Count == 1, "Duplicate death credited experience/items again.");
        var treasure = first.Ground.Single();
        Require(store.PickUp(account, other.Id, scene.Key, new(0, 0), treasure.ActorId, now) == null
            && store.PickUp(account, character.Id, new("wrong"), new(0, 0), treasure.ActorId, now) == null
            && store.PickUp(account, character.Id, scene.Key, new(10, 0), treasure.ActorId, now) == null,
            "Ground pickup ignored owner, scene or authoritative distance.");
        Expect<InventoryOperationException>(() => store.PickUp(account, character.Id, scene.Key, new(0, 0), treasure.ActorId, now));
        Require(inventory.Get(account, character.Id).Items.Single().Quantity == 8 && store.ReadGround(scene.Key, now).Count == 1,
            "Failed pickup committed a partial merge or removed the treasure.");
        inventory.Discard(account, character.Id, new(0, 0), 3);
        var picked = store.PickUp(account, character.Id, scene.Key, new(0, 0), treasure.ActorId, now);
        Require(picked is not null && picked.Value.After.Items.Single().Quantity == 10
            && store.PickUp(account, character.Id, scene.Key, new(0, 0), treasure.ActorId, now) == null,
            "Ground pickup was not atomic/exactly once.");
        var freshDeath = death with { Incarnation = Guid.NewGuid() };
        Expect<InvalidDataException>(() => store.Settle(account, character.Id, scene.Key, freshDeath, definition, now,
            validate: _ => throw new InvalidDataException("precommit rejection"), randomBelow: _ => 0));
        Require(progress.GetOrCreate(character).Experience == 46 && store.ReadGround(scene.Key, now).Count == 0,
            "Precommit failure leaked XP or ground state.");
        Require(CandidateMonsterRewards.Roll(definition, _ => 99_999_999).Count == 0,
            "Strict final upper_bound became an inclusive guaranteed drop.");
        var wire = GroundTreasurePackets.Spawn(treasure);
        Require(wire.Length == 38 && U16(wire, 0) == 40069 && U32(wire, 2) == treasure.ActorId
            && U16(wire, 22) == 1234 && U16(wire, 24) == 5 && U32(wire, 33) == character.Id,
            "Current native ground spawn field widths/offsets differ.");
        Require(GroundTreasurePackets.Remove(treasure.ActorId).Length == 6
            && GroundTreasurePackets.PickedUp((uint)character.Id, treasure.Item, 0, 0).Length == 20,
            "Ground disappear/pickup display framing differs.");
        // Actual current drop entries, not a synthetic "recipe allowed" whitelist.
        // Type67 crafting recipe and type62 unidentified recipe both bypass the
        // separate NPC equipment creation policy while preserving template quality.
        foreach (var sample in new[] { (Biology: 40736u, Item: 10966u, Type: 67), (Biology: 40727u, Item: 13648u, Type: 62) })
        {
            var drop = catalog.Get(sample.Biology).NormalDrops.Single(entry => entry.TemplateId == sample.Item);
            Require(items.GetItem(sample.Item)!.ItemType == sample.Type && drop.Prototype.QualityCode == 3,
                "Canonical recipe definition or quality was filtered during drop creation.");
            var recipe = new MonsterRewardDefinition(sample.Biology, 0, [drop], []);
            var recipeDeath = death with
            {
                Incarnation = Guid.NewGuid(),
                RewardOwnerCharacterId = other.Id,
                FinalActor = death.FinalActor with { BiologyId = sample.Biology }
            };
            var bagReceipt = store.Settle(account, other.Id, scene.Key, recipeDeath, recipe, now, randomBelow: _ => 0);
            Require(bagReceipt.Ground.Count == 0 && bagReceipt.After.Items.Single() is { QualityCode: 3 } item
                && item.TemplateId == sample.Item && item.Quantity == drop.Quantity,
                "Actual recipe drop was blocked from an available bag slot.");
            inventory.Discard(account, other.Id, new(0, 0), drop.Quantity);
            var fullDeath = recipeDeath with { Incarnation = Guid.NewGuid(), RewardOwnerCharacterId = character.Id };
            var fullReceipt = store.Settle(account, character.Id, scene.Key, fullDeath, recipe, now, randomBelow: _ => 0);
            var recipeTreasure = fullReceipt.Ground.Single();
            Require(recipeTreasure.Item.TemplateId == sample.Item && recipeTreasure.Item.QualityCode == 3,
                "Full-bag recipe was blocked rather than preserved on the ground.");
            Expect<InventoryOperationException>(() => store.PickUp(account, character.Id, scene.Key, new(0, 0), recipeTreasure.ActorId, now));
            var occupied = inventory.Get(account, character.Id).Items.Single();
            inventory.Discard(account, character.Id, new(0, 0), occupied.Quantity);
            Require(store.PickUp(account, character.Id, scene.Key, new(0, 0), recipeTreasure.ActorId, now) is { } pickup
                && pickup.After.Items.Single().TemplateId == sample.Item && pickup.After.Items.Single().QualityCode == 3,
                "Ground recipe could not be picked up after freeing a slot.");
        }
        Console.WriteLine("VERIFIED current type67 recipe10966/type62 recipe13648 creation, quality3, bag delivery, full-bag ground and pickup.");
        await using var configuration = new ServerRuntimeConfiguration(path, false);
        var configured = new MonsterRewardStore(path, inventory, experience, configuration);
        var prior = configuration.Current;
        configuration.Update(new(prior.Revision, prior.Runtime with { MonsterExperienceBasisPoints = 15000, DropLifetimeMilliseconds = 30000 }, "monster multiplier"));
        var captured = configuration.Current;
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "UPDATE server_runtime_settings SET policy_json=$json;";
            command.Parameters.AddWithValue("$json", System.Text.Json.JsonSerializer.Serialize(captured.Runtime with { MonsterExperienceBasisPoints = 20000, DropLifetimeMilliseconds = 60000 }));
            command.ExecuteNonQuery();
        }
        // The committed config is pending in memory. Publish it during the drop draw,
        // after this reward has already captured its transaction policy.
        var oldXp = progress.GetOrCreate(character).Experience;
        var policyDeath = death with { Incarnation = Guid.NewGuid() };
        var scaled = configured.Settle(account, character.Id, scene.Key, policyDeath, definition, now,
            randomBelow: _ => { configuration.Reload(); return 0; });
        Require(scaled.Experience!.BaseReward == 69 && scaled.Profile.Experience == oldXp + 69
            && scaled.Ground.Single().ExpiresUtcMs == now + 30000 && configuration.Current.Runtime.DropLifetimeMilliseconds == 60000,
            "One monster transaction mixed old/new XP and ground policies during reload.");
        var following = configured.Settle(account, character.Id, scene.Key, death with { Incarnation = Guid.NewGuid() }, definition, now, randomBelow: _ => 0);
        Require(following.Experience!.BaseReward == 92 && following.Ground.Single().ExpiresUtcMs == now + 60000
            && configured.ReadGround(scene.Key, now).Any(g => g.ActorId == scaled.Ground[0].ActorId && g.ExpiresUtcMs == now + 30000),
            "New policy failed to apply or rewrote existing treasure expiry.");
        Require(configured.Settle(account, character.Id, scene.Key, policyDeath, definition, now).Duplicate,
            "Reload bypassed the existing monster death receipt.");
        var current = configuration.Current;
        configuration.Update(new(current.Revision, current.Runtime with { MonsterExperienceBasisPoints = 0 }, "disable monster XP"));
        var zero = configured.Settle(account, character.Id, scene.Key, death with { Incarnation = Guid.NewGuid() }, definition, now, randomBelow: _ => 0);
        Require(zero.Experience is null && zero.Profile.Experience == following.Profile.Experience && zero.Ground.Count == 1,
            "Zero monster multiplier suppressed drops or awarded XP.");
        var beforeRollback = progress.GetOrCreate(character);
        Expect<InvalidDataException>(() => configured.Settle(account, character.Id, scene.Key, death with { Incarnation = Guid.NewGuid() }, definition, now,
            validate: _ => throw new InvalidDataException("configured rollback"), randomBelow: _ => 0));
        Require(progress.GetOrCreate(character).Experience == beforeRollback.Experience, "Configured reward leaked through rollback.");
        VerifyMall();
        BusinessDatabaseMigrationTests.Run();
        directory.Complete();

        void VerifyMall()
        {
            var templates = items.ListableMallItems.Take(2).ToArray();
            var mall = new ItemMallStore(path, inventory, templates, configuration);
            var original = mall.Catalog;
            var before = mall.GetBalance(account);
            var saved = configuration.Current;
            configuration.Update(new(saved.Revision, saved.Runtime with { MallUnitPrice = 75, MallNewArrivalCount = 1, MallInitialCredits = 777 }, "mall operations"));
            var next = mall.Catalog;
            Require(next.Version != original.Version && next.Products.All(p => p.Price == 75)
                && next.Products.Count(p => p.Category == 148) == 1 && mall.GetBalance(account) == before && mall.GetBalance(otherAccount()).Primary == 777,
                "Mall reload missed pricing/version/showcase or re-granted an existing wallet.");
            var product = original.Products.First();
            Require(mall.Purchase(account, character.Id, new(product.Category, product.Position, 1, original.Version)).Status == 99
                && mall.GetBalance(account) == before, "Stale catalog purchase debited a wallet.");
            var sale = next.Products.First();
            Require(mall.Purchase(account, character.Id, new(sale.Category, sale.Position, 1, next.Version)).Status == 0
                && mall.GetBalance(account).Primary == before.Primary - 75, "New catalog did not debit the configured price.");
            long otherAccount() => characters.GetOrCreateLocalAccount("fresh-operating-wallet");
        }
    }
    private sealed class Clock : TimeProvider
    {
        private long timestamp; public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp; public void Advance(TimeSpan value) => timestamp += value.Ticks;
    }
    private static ushort U16(byte[] b, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(offset));
    private static uint U32(byte[] b, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(offset));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
