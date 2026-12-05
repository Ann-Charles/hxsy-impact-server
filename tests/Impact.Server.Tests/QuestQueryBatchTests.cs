using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestQueryBatchTests
{
    internal static async Task ToolPublication()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!;
        await NativeQuestSessionTests.VerifyTargetTool(resources, items, equipment, map, new(resources));
        await NativeQuestSessionTests.VerifyTargetTool(resources, items, equipment, map, new(resources), 49);
    }

    internal static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("quest-query-batch");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }

    internal static Task Verify(BusinessDatabaseTarget target)
    {
        var absent = Path.Combine("work", "tmp", "quest-empty-preview", Guid.NewGuid().ToString("N"), "absent.db");
        var empty = new NativeQuestStore(absent, _ => null, new());
        Require(empty.PreviewAcceptances(1, 1, []).Count == 0 && !File.Exists(absent), "Empty NPC candidates opened a database.");
        var characters = new CharacterStore(target); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("quest-query-batch"));
        var one = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("批量任务一"), 4, []);
        var many = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("批量任务十"), 4, []);
        var inventory = new InventoryStore(target, id => new(id, 99, 0, null, false, "Batch fixture"));
        var definitions = Enumerable.Range(0, 10).Select(i => Mission((uint)(48000 + i))).ToDictionary(d => d.Id);
        var store = new NativeQuestStore(target, definitions.GetValueOrDefault, QuestTransactionalEffects.ForInventoryRewards(inventory));
        foreach (var role in new[] { one, many })
        {
            new CharacterProgressStore(target).GetOrCreate(role);
            inventory.EnsureInitial(account, role.Id, "query-batch", [new(0, 4)], [new(0, 0, 1001, 1, Field58: 1)]);
            foreach (var id in definitions.Keys.Take(role == one ? 1 : 10))
            {
                var accepted = store.ExecuteWithReceipt(account, role.Id, id, QuestOperation.Accept);
                Require(accepted.Commit.Planning.Success && accepted.ClientSnapshot!.Progress.Any(p => p.MissionId == id),
                    "Acceptance receipt must contain the state written in the original transaction.");
            }
        }
        var singleSnapshot = Measure(one.Id, (db, tx) => store.ReadClientSnapshot(db, tx, one.Id));
        var batchSnapshot = Measure(many.Id, (db, tx) => store.ReadClientSnapshot(db, tx, many.Id));
        Require(singleSnapshot.Commands == batchSnapshot.Commands && batchSnapshot.Result.ObjectiveCounts.Count == 10
            && batchSnapshot.Result.InventoryGoals.All(g => g.Count == 1), "Snapshot SELECTs grew per task or lost held-item facts.");
        var singleRefresh = Measure(one.Id, (db, tx) => store.RefreshActive(db, tx, account, one.Id));
        var batchRefresh = Measure(many.Id, (db, tx) => store.RefreshActive(db, tx, account, many.Id));
        Require(singleRefresh.Commands == batchRefresh.Commands && batchRefresh.Result.Count == 0,
            "Unchanged refresh rebuilt facts per mission.");
        var singlePreview = Measure(one.Id, (db, tx) => store.PreviewAcceptances(db, tx, account, one.Id, definitions.Keys.Take(1)));
        var batchPreview = Measure(many.Id, (db, tx) => store.PreviewAcceptances(db, tx, account, many.Id, definitions.Keys));
        Require(singlePreview.Commands == batchPreview.Commands && batchPreview.Result.Values.All(p => !p.Success),
            "NPC preview repeated shared reads or reopened existing tasks.");
        var weaponReads = 0;
        var weaponStore = new NativeQuestStore(target, definitions.GetValueOrDefault, QuestTransactionalEffects.ForInventoryRewards(inventory),
            mainWeaponMask: (db, tx, id) =>
            {
                weaponReads++;
                using var command = db.CreateCommand(); command.Transaction = tx;
                command.CommandText = "SELECT class_id FROM characters WHERE id=@character;";
                command.Parameters.AddWithValue("@character", id);
                return Convert.ToUInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            });
        var weaponPreview = Measure(many.Id, (db, tx) => weaponStore.PreviewAcceptances(db, tx, account, many.Id, definitions.Keys));
        Require(weaponReads == 1 && weaponPreview.Commands == batchPreview.Commands + 1,
            "Custom weapon identity provider was called per candidate instead of once per character transaction.");
        var source = new QuestObjectiveCredit(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40323);
        var singleEvent = Measure(one.Id, (db, tx) => store.RecordEvent(db, tx, account, one.Id, source));
        var batchEvent = Measure(many.Id, (db, tx) => store.RecordEvent(db, tx, account, many.Id, source));
        Require(batchEvent.Result.Progress.Count == 10 && batchEvent.Commands - singleEvent.Commands == 18,
            "Matched tasks added SELECTs beyond the two required objective/state writes per task.");
        Require(store.RecordEvent(account, many.Id, source).Duplicate, "Batched event receipt was not durable.");
        var unrelated = new QuestObjectiveCredit(QuestObjectiveEventKind.NpcTalk, Guid.NewGuid(), 10219);
        var ignored = Measure(many.Id, (db, tx) => store.RecordEvent(db, tx, account, many.Id, unrelated));
        Require(ignored.Result.Progress.Count == 0 && ignored.Commands == 3,
            "Nonmatching event read counts, profile or inventory instead of only owner, receipt and task history.");
        // Disposal without commit must undo every matching objective and revision.
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        {
            var rolled = store.RecordEvent(db, tx, account, many.Id, source with { SourceId = Guid.NewGuid() });
            Require(rolled.Progress.All(p => p.Revision == 3), "Rollback fixture did not mutate all tasks.");
        }
        Require(store.GetAll(account, many.Id).All(p => p.Revision == 2), "Shared facts leaked rolled-back state.");
        foreach (var role in new[] { one, many })
        {
            for (var i = 0; i < 2; i++)
            {
                var receipt = store.RecordEvent(account, role.Id, source with { SourceId = Guid.NewGuid() });
                Require(receipt.ClientSnapshot!.MonsterGoals.All(g => g.Count == i + 2), "Event snapshot reread stale counters.");
            }
            using (var db = BusinessDatabase.Open(target))
            using (var tx = db.BeginTransaction())
            {
                BusinessDatabase.RequireOwner(db, tx, account, role.Id);
                inventory.AddItems(db, tx, role.Id, 1, InventoryItemFactory.CreateBase(inventory.GetDefinition(1001)!, role.Id));
                tx.Commit();
            }
            var refreshed = store.RefreshActiveWithSnapshot(account, role.Id);
            Require(refreshed.Changed.Count == (role == one ? 1 : 10)
                && refreshed.Snapshot.Progress.All(p => p.Status == QuestStatus.Ready)
                && refreshed.Snapshot.InventoryGoals.All(g => g.Count == 2), "Combined refresh snapshot lost readiness or new inventory.");
        }
        var delivered = store.ExecuteWithReceipt(account, many.Id, definitions.Keys.First(), QuestOperation.TurnIn);
        Require(delivered.ClientSnapshot!.Progress.First().Status == QuestStatus.Completed
            && delivered.ClientSnapshot.ObjectiveCounts.Count == 9
            && delivered.ClientSnapshot.InventoryGoals.All(g => g.Count == 0), "Delivery receipt retained deleted counters or old inventory.");
        Require(!store.Execute(account, many.Id, definitions.Keys.First(), QuestOperation.TurnIn).Planning.Success,
            "Publication receipt changed exactly-once reward protection.");
        var killOnly = characters.Create(account, 2, DevelopmentDatabaseTestFixture.Qualify("批量击杀"), 4, []);
        new CharacterProgressStore(target).GetOrCreate(killOnly);
        definitions.Add(49010, Mission(49010, counterOnly: true));
        Require(store.Execute(account, killOnly.Id, 49010, QuestOperation.Accept).Planning.Success, "Kill-only acceptance failed.");
        var lean = Measure(killOnly.Id, (db, tx) => store.ReadClientSnapshot(db, tx, killOnly.Id));
        Require(lean.Commands < singleSnapshot.Commands && lean.Result.InventoryGoals.Count == 0,
            "A counter-only snapshot loaded an unused inventory.");
        var actor = new SharedSceneActor(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true);
        var deaths = Enumerable.Range(1, 4).Select(i => new SceneBiologyDeathRecord(new(i, actor.ActorId, 11), Guid.NewGuid(),
            actor, TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled)).ToArray();
        var deathCredits = store.RecordOwnedDeaths(account, killOnly.Id, 11, deaths);
        Require(deathCredits.All(r => r is { BeforeInventory: null, Inventory: null })
            && deathCredits.Take(3).All(r => r!.Progress.Count == 1) && deathCredits[3]!.Progress.Count == 0
            && store.Get(account, killOnly.Id, 49010)?.Status == QuestStatus.Ready,
            "Death batch reread empty inventory, lost shared counters or overcredited a completed goal.");
        Console.WriteLine($"Quest SQL {(target.IsPostgres ? "PG" : "SQLite")}: snapshot {singleSnapshot.Commands}/{batchSnapshot.Commands}; refresh {singleRefresh.Commands}/{batchRefresh.Commands}; preview {singlePreview.Commands}/{batchPreview.Commands}; event {singleEvent.Commands}/{batchEvent.Commands}; unrelated {ignored.Commands} (1/10 tasks, transaction setup excluded)");
        return Task.CompletedTask;

        (T Result, int Commands) Measure<T>(long character, Func<BusinessConnection, BusinessTransaction, T> action)
        {
            using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
            // Event verifies ownership as part of its public transaction contract.
            var baseline = db.ExecutedCommands;
            var result = action(db, tx); var commands = db.ExecutedCommands - baseline;
            tx.Commit(); return (result, commands);
        }
    }

    private static QuestDefinition Mission(uint id, bool counterOnly = false)
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = id.ToString(); fields[2] = "Batch fixture"; fields[3] = fields[4] = "1";
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:";
        fields[15] = "#:MonsterKilled 40323 3 0" + (counterOnly ? "" : ":ItemCollect 1001 2 0 0 0");
        fields[19] = "#:RewardGold 1 1";
        return QuestDefinition.Parse(fields);
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
