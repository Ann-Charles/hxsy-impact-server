using System.Buffers.Binary;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Protocol;

internal static class QuestMemoryProjectionTests
{
    private static QuestDefinition Mission(uint id, string goals, string reward = "#:RewardGold 1 1")
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = id.ToString(); fields[2] = "Memory projection fixture"; fields[3] = fields[4] = "1";
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:"; fields[15] = goals; fields[19] = reward;
        return QuestDefinition.Parse(fields);
    }

    internal static Task Pure()
    {
        var definitions = new[] { Mission(49980, "#:ItemCollect 1001 2 0 0 0"),
            Mission(49981, "#:MonsterTreasureGot 40323 100 1001 2"), Mission(49982, "#:PlayerLevel 1 2"),
            Mission(49983, "#:EquipItem 1002 1 1"), Mission(49984, "#:CheckBuff 1 2001 1 0 0 0 0 0"),
            Mission(49985, "#:MonsterKilled 40323 2 0") }.ToDictionary(d => d.Id);
        var missing = Path.Combine("work", "tmp", "quest-pure-" + Guid.NewGuid().ToString("N"), "absent.db");
        var inventory = new InventoryStore(missing, id => new(id, 99, 0, null, false, "Pure fixture"));
        var store = new NativeQuestStore(missing, definitions.GetValueOrDefault,
            QuestTransactionalEffects.ForInventoryRewards(inventory), validateObservedBuff: _ => null);
        var baseline = new QuestClientSnapshot(definitions.Keys.Select(id => new QuestProgress(id, QuestStatus.Active, 1)).ToArray(), [],
            [new(49985, 40323, 1)]) { ObjectiveCounts = new Dictionary<uint, IReadOnlyDictionary<int, long>>
                { [49985] = new Dictionary<int, long> { [0] = 1 } } };
        var profile = CharacterInitialProfile.Create(4) with { Level = 2 };
        var held = new InventorySnapshot([new(0, 4), new(1, 4, InventoryContainerKind.Equipment), new(2, 4, InventoryContainerKind.Bag, 1)],
            [new(1, 1, 0, 0, 1001, 2), new(2, 1, 1, 0, 1002, 1), new(3, 1, 2, 0, 1001, 50)]);
        var projected = store.ProjectLive(1, 1, baseline, profile, held, new(true, new Dictionary<uint, ushort> { [2001] = 1 }));
        Require(projected.Progress.Count(p => p.Status == QuestStatus.Ready) == 5
            && projected.Progress.Single(p => p.MissionId == 49985).Status == QuestStatus.Active,
            "Live item/treasure/level/equipment/Buff projection changed counter semantics.");
        Require(projected.InventoryGoals.All(g => g.Count == 2), "Auxiliary bag counted toward current main-bag task goals.");
        var removed = held with { Items = held.Items.Where(i => i.ContainerId != 0).ToArray() };
        Require(store.ProjectLive(1, 1, baseline, profile with { Level = 1 }, removed, SceneKnownEnchantState.KnownEmpty)
            .Progress.Count(p => p.Status == QuestStatus.Ready) == 1, "Live goal removal/level/Buff expiry did not demote display.");
        Require(!File.Exists(missing), "Pure projection opened a database.");
        var newer = baseline with { Progress = [new(49985, QuestStatus.Completed, 3)], MonsterGoals = [], ObjectiveCounts = new Dictionary<uint, IReadOnlyDictionary<int, long>>() };
        var merged = QuestSnapshotMerge.Durable(QuestSnapshotMerge.Durable(baseline, newer), baseline);
        Require(merged.Progress.Single(p => p.MissionId == 49985) is { Status: QuestStatus.Completed, Revision: 3 }
            && !merged.ObjectiveCounts.ContainsKey(49985), "Late task receipt reopened completion or restored deleted counters.");
        return Task.CompletedTask;
    }

    internal static Task AtomicTurnIn()
    {
        using var directory = new SqliteTestDirectory("quest-atomic-live-turnin");
        var characters = new CharacterStore(Path.Combine(directory.Path, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("live-turnin"));
        var normal = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("实时交付"), 4, []);
        var full = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("实时交付回滚"), 4, []);
        var inventory = new InventoryStore(characters.DatabasePath, id => new(id, 99, 0, null, false, "Turn-in fixture"));
        var definition = Mission(49980, "#:ItemCollect 1001 2 0 0 0", "#:RewardGold 1 1:RewardItem 1002 1");
        var store = new NativeQuestStore(characters.DatabasePath, id => id == definition.Id ? definition : null,
            QuestTransactionalEffects.ForInventoryRewards(inventory));
        foreach (var role in new[] { normal, full })
        {
            new CharacterProgressStore(characters.DatabasePath).GetOrCreate(role);
            inventory.EnsureInitial(account, role.Id, "turn-in", [new(0, (ushort)(role == full ? 1 : 3))], [new(0, 0, 1001, 1, Field58: 1)]);
            Require(store.Execute(account, role.Id, definition.Id, QuestOperation.Accept).Progress?.Status == QuestStatus.Active, "Fixture must begin Active.");
            Require(!store.ExecuteWithReceipt(account, role.Id, definition.Id, QuestOperation.TurnIn, refreshBeforeTurnIn: true).Commit.Planning.Success,
                "Live turn-in trusted display instead of insufficient durable items.");
            using var db = BusinessDatabase.Open(characters.DatabasePath); using var tx = db.BeginTransaction();
            BusinessDatabase.RequireOwner(db, tx, account, role.Id);
            inventory.AddItems(db, tx, role.Id, 1, InventoryItemFactory.CreateBase(inventory.GetDefinition(1001)!, role.Id));
            tx.Commit();
        }
        Require(!store.Execute(account, normal.Id, definition.Id, QuestOperation.TurnIn).Planning.Success, "Default strict Ready contract changed.");
        var first = store.ExecuteWithReceipt(account, normal.Id, definition.Id, QuestOperation.TurnIn, refreshBeforeTurnIn: true);
        Require(first.Commit.Planning.Success && inventory.Get(account, normal.Id).Items.Single().TemplateId == 1002
            && new CharacterCurrencyStore(characters.DatabasePath).GetBalance(account, normal.Id, 1) == 1, "Atomic refreshed delivery lost reward/consumption.");
        Require(!store.ExecuteWithReceipt(account, normal.Id, definition.Id, QuestOperation.TurnIn, refreshBeforeTurnIn: true).Commit.Planning.Success,
            "Atomic refresh replay rewarded twice.");
        var rejected = false;
        try { store.ExecuteWithReceipt(account, full.Id, definition.Id, QuestOperation.TurnIn, refreshBeforeTurnIn: true); }
        catch (InventoryOperationException) { rejected = true; }
        Require(rejected && store.Get(account, full.Id, definition.Id) is { Status: QuestStatus.Active, Revision: 1 }
            && inventory.Get(account, full.Id).Items.Single().Quantity == 2
            && new CharacterCurrencyStore(characters.DatabasePath).GetBalance(account, full.Id, 1) == 0,
            "Failed reward committed a Ready row, currency or partial collection consumption.");
        directory.Complete();
        return Task.CompletedTask;
    }

    internal static async Task Pg(BusinessDatabaseTarget target)
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("quest-live-assets"));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("内存任务目标"), 4, new byte[32]);
        var progress = new CharacterProgressStore(target);
        var inventory = new InventoryStore(target, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "Impact58ObservedClass4-v1",
            [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 10534, 1)]);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var profile = equipment.Rebuild(progress.GetOrCreate(character), inventory.Get(account, character.Id)).Profile;
        using (var db = BusinessDatabase.Open(target)) using (var save = db.CreateCommand())
        {
            CharacterProfileTestSupport.WriteJson(db, character.Id, CharacterCurrencyStore.SerializeProfile(profile));
        }
        var definitions = new[] { Mission(49980, "#:ItemCollect 10534 2 0 0 0"), Mission(49981, "#:MonsterTreasureGot 40323 100 10534 2") }
            .ToDictionary(d => d.Id);
        var store = new NativeQuestStore(target, definitions.GetValueOrDefault, QuestTransactionalEffects.ForInventoryRewards(inventory));
        foreach (var mission in definitions.Keys)
        {
            var accepted = store.Execute(account, character.Id, mission, QuestOperation.Accept);
            Require(accepted.Planning.Success, $"Fixture acceptance failed: mission={mission}, reason={accepted.Planning.Rejection}, gaps={string.Join(';', accepted.Planning.Diagnostics.Select(d => d.Name + ':' + d.Reason))}");
        }
        Require(PostgresCharacterAssetSchema.IsInstalled(target), "PG asset schema is not installed.");
        var assets = target.EnableAssets(new(SaveIntervalMs: 5000, MaximumUnsavedAgeMs: 20000));
        var map = new SceneMapData(2, "Live quest projection", "S002", [], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using var wire = await NativeQuestSessionTests.Transport.Open(character, progress, inventory, map, world,
            new(resources), new(new(resources), store, _ => store));
        await wire.Enter();
        var wait = Stopwatch.StartNew();
        while (!wire.HasObservedQuestInventory && wait.Elapsed < TimeSpan.FromSeconds(8)) await Task.Delay(10);
        Require(wire.HasObservedQuestInventory, "Cold automatic observation never became idle.");
        await wire.Drain();
        var idle = wire.AutomaticQuestObservations;
        await Task.Delay(1100);
        Require(wire.AutomaticQuestObservations == idle, "Idle snapshot replacement restarted database observation.");
        var oldSnapshot = store.ReadClientSnapshot(account, character.Id);
        var options = target.Pool!.Options;
        await using var external = BusinessDatabaseTarget.Postgres(options, target.Schema!);
        Task? saving = null;
        Task<NativeQuestCommit>? delivery = null;
        using (var db = BusinessDatabase.Open(external)) using (var held = db.BeginTransaction())
        {
            held.LockCharacter(character.Id);
            var publicationBaseline = wire.InventoryPublicationBaseline;
            assets.Mutate<bool>(account, character.Id, context => new(context.State.Inventory with
                { Items = context.State.Inventory.Items.Select(i => i.TemplateId == 10534 ? i with { Quantity = 2 } : i).ToArray() }, context.State.Profile, true));
            saving = assets.FlushAsync(character.Id);
            var packets = await wire.ReadUntil(p => Goal(p, 49981, 2, 40323, 2)).WaitAsync(TimeSpan.FromSeconds(3));
            Require(packets.Any(p => Goal(p, 49980, 10, 10534, 2)) && packets.Any(p => Ready(p, 49980)) && packets.Any(p => Ready(p, 49981))
                && !saving.IsCompleted, "Goals/Ready waited for saving or missed one resource family.");
            Require(ReferenceEquals(wire.InventoryPublicationBaseline, publicationBaseline),
                "Read-only task projection swallowed pending inventory/channel/pickup UI publication.");
            using (var readDb = BusinessDatabase.Open(external)) using (var tx = readDb.BeginTransaction(readOnly: true)) using (var query = readDb.CreateCommand())
            {
                query.Transaction = tx; query.CommandText = "SELECT quantity FROM inventory_items WHERE character_id=@character AND template_id=10534;";
                query.Parameters.AddWithValue("@character", character.Id);
                Require((long)query.ExecuteScalar()! == 1, "Held save fixture unexpectedly reached PG.");
            }
            await wire.DeliverQuestView(oldSnapshot, account, character.Id);
            var late = await wire.Drain();
            Require(!late.Any(p => Goal(p, 49980, 10, 10534, 1) || Goal(p, 49981, 2, 40323, 1)), "Late worker view regressed live inventory goals.");
            delivery = Task.Run(() => store.ExecuteWithReceipt(account, character.Id, 49980, QuestOperation.TurnIn, refreshBeforeTurnIn: true));
            await Task.Delay(100);
            Require(!delivery.IsCompleted, "Strict delivery bypassed unsaved collection items.");
            await wire.Handle(TargetSelectionRequests.SelectionMessage, new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(0).Build()[2..])
                .WaitAsync(TimeSpan.FromSeconds(2));
            held.Rollback();
        }
        await saving!.WaitAsync(TimeSpan.FromSeconds(10));
        var result = await delivery!.WaitAsync(TimeSpan.FromSeconds(10));
        Require(result.Commit.Planning.Success && store.Get(account, character.Id, 49980)?.Status == QuestStatus.Completed
            && inventory.Get(account, character.Id).Items.All(i => i.TemplateId != 10534), "Strict collection did not consume/reward atomically.");
        Require(!store.ExecuteWithReceipt(account, character.Id, 49980, QuestOperation.TurnIn, refreshBeforeTurnIn: true).Commit.Planning.Success,
            "Repeated delivery rewarded twice.");
        Require(!store.ExecuteWithReceipt(account, character.Id, 49981, QuestOperation.TurnIn, refreshBeforeTurnIn: true).Commit.Planning.Success,
            "Another task trusted old Ready after collection items were consumed.");
        Console.WriteLine("VERIFIED PG: both collection families displayed 2/Ready with durable quantity1, late view stayed current, strict delivery waited outside input gate.");
    }

    private static bool Goal(byte[] p, uint mission, byte kind, uint target, ushort count) => p.Length >= 13 && BinaryPrimitives.ReadUInt16LittleEndian(p) == 13039
        && p[2] == 1 && BinaryPrimitives.ReadUInt64LittleEndian(p.AsSpan(3)) == ((ulong)mission << 48 | (ulong)kind << 32 | target)
        && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == count;
    private static bool Ready(byte[] p, uint mission) => p.Length >= 13 && BinaryPrimitives.ReadUInt16LittleEndian(p) == 13039 && p[2] == 0
        && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(3)) == mission && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(11)) == (ushort)QuestStatus.Ready;
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
