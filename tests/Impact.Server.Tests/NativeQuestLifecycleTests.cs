using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class NativeQuestLifecycleTests
{
    public static async Task Run()
    {
        using var artifacts = new SqliteTestDirectory("quest-native-tests");
        var path = Path.Combine(artifacts.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        using (var db = Open(path))
        using (var tx = db.BeginTransaction())
        using (var check = db.CreateCommand())
        {
            check.Transaction = tx; check.CommandText = "SELECT count(*) FROM sqlite_master WHERE name='character_quest_objectives';";
            if ((long)check.ExecuteScalar()! == 0) QuestPersistenceSchema.Create(db, tx);
            tx.Commit();
        }
        var account = characters.GetOrCreateLocalAccount("native-quest-fixture");
        var other = characters.GetOrCreateLocalAccount("native-quest-other");
        var character = characters.Create(account, 0, "任务生命周期", 4, []);
        var fullBagCharacter = characters.Create(account, 1, "任务满包回滚", 4, []);
        var profiles = new CharacterProgressStore(path); profiles.GetOrCreate(character); profiles.GetOrCreate(fullBagCharacter);
        var items = new InventoryStore(path, id => new ItemDefinition(id, 10, 0, null, false, "Fixture stackable"));
        items.EnsureInitial(account, character.Id, "native-quest", [new(0, 3)], []);
        items.EnsureInitial(account, fullBagCharacter.Id, "native-quest-full", [new(0, 1)], [new(0, 0, 700001, 2)]);
        var definitions = new Dictionary<uint, QuestDefinition>
        {
            [4_000_000_000] = Mission(4_000_000_000, "#:AcceptInventoryItem 700001 9 2", "#:ItemCollect 700001 2 0 0 0", "#:RewardGold 1 10:RewardItem 700002 1"),
            [100] = Mission(100, "#:", "#:MonsterKilled 40323 1 0::MonsterKilled 40324 2 0", "#:RewardGold 1 5"),
            [101] = Mission(101, "#:", "#:MonsterKilled 40325 1 0", "#:RewardGold 1 99:RewardItem 700003 2"),
            [102] = Mission(102, "#:", "#:MonsterKilled 40326 1 0", "#:RewardExp 302"),
            [103] = Mission(103, "#:", "#:MonsterKilled 40327 1 0", "#:RewardGold 1 1", "#:If_FMS 6;7 done:If_FMS 8;9 done"),
            [104] = Mission(104, "#:", "#:NPCTalk", "#:RewardGold 1 1") with { FinishNpcId = 10219 }
        };
        var effects = QuestTransactionalEffects.ForInventoryRewards(items);
        var native = new NativeQuestStore(path, id => definitions.GetValueOrDefault(id), effects);
        VerifyCurrentCatalog(path);
        var progress = new QuestStore(path);
        var accept = native.Execute(account, character.Id, 4_000_000_000, QuestOperation.Accept);
        Require(accept.Progress?.Status == QuestStatus.Ready && Count(character.Id, 700001) == 2,
            "Accept did not re-read its item grant or truncated current 32-bit IDs.");
        items.Discard(account, character.Id, new(0, 0), 1);
        Require(!native.Execute(account, character.Id, 4_000_000_000, QuestOperation.TurnIn).Planning.Success && Gold(character.Id) == 0,
            "Stale Ready state rewarded insufficient collection items.");
        Require(native.Execute(account, character.Id, 4_000_000_000, QuestOperation.Refresh).Progress?.Status == QuestStatus.Active,
            "Ready collection did not demote after inventory loss.");
        SetQuantity(character.Id, 700001, 2);
        Require(!native.Execute(account, character.Id, 4_000_000_000, QuestOperation.TurnIn).Planning.Success,
            "Delivery accepted Active before authoritative Ready transition.");
        native.Execute(account, character.Id, 4_000_000_000, QuestOperation.Refresh);
        var delivered = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            native.Execute(account, character.Id, 4_000_000_000, QuestOperation.TurnIn))));
        Require(delivered.Count(r => r.Planning.Success) == 1 && Gold(character.Id) == 10
            && Count(character.Id, 700001) == 0 && Count(character.Id, 700002) == 1,
            "Concurrent native delivery duplicated rewards or failed collection recycling.");

        Require(native.Execute(account, character.Id, 100, QuestOperation.Accept).Progress?.Status == QuestStatus.Active, "Kill quest acceptance failed.");
        var killed = new QuestObjectiveCredit(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40323);
        var deadActor = new SharedSceneActor(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true);
        var death = new SceneBiologyDeathRecord(new(1, deadActor.ActorId, 11), killed.SourceId, deadActor, TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled);
        Require(native.RecordOwnedDeath(account, character.Id, 12, death) is null && native.ReadObjectives(account, character.Id, 100).Count == 0,
            "A death owned by another player received direct-killer credit.");
        native.RecordOwnedDeath(account, character.Id, 11, death);
        Require(native.RecordEvent(account, character.Id, killed).Duplicate && native.ReadObjectives(account, character.Id, 100)[1] == 1,
            "Repeated incarnation counted twice or source slot changed.");
        Expect<InvalidDataException>(() => native.RecordEvent(account, character.Id, killed with { TemplateId = 40324 }));
        Expect<InvalidDataException>(() => native.RecordEvent(other, character.Id, killed));
        var reopened = new NativeQuestStore(path, id => definitions.GetValueOrDefault(id), effects);
        Require(reopened.RecordEvent(account, character.Id, killed).Duplicate, "Event receipt did not survive reopening.");
        reopened.RecordEvent(account, character.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40324));
        Require(progress.Get(account, character.Id, 100)?.Status == QuestStatus.Active, "One satisfied kill goal bypassed another.");
        reopened.RecordEvent(account, character.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40324));
        Require(progress.Get(account, character.Id, 100)?.Status == QuestStatus.Ready
            && reopened.ReadObjectives(account, character.Id, 100)[3] == 2, "Final kill did not persist its counter and Ready together.");
        reopened.Execute(account, character.Id, 100, QuestOperation.TurnIn);
        Require(Gold(character.Id) == 15 && reopened.ReadObjectives(account, character.Id, 100).Count == 0,
            "Completed kill quest retained objectives or missed reward.");

        // A later item failure must roll back gold applied earlier in the reward list.
        native.Execute(account, fullBagCharacter.Id, 101, QuestOperation.Accept);
        native.RecordEvent(account, fullBagCharacter.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40325));
        Expect<InventoryOperationException>(() => native.Execute(account, fullBagCharacter.Id, 101, QuestOperation.TurnIn));
        Require(Gold(fullBagCharacter.Id) == 0 && progress.Get(account, fullBagCharacter.Id, 101)?.Status == QuestStatus.Ready
            && native.ReadObjectives(account, fullBagCharacter.Id, 101)[1] == 1 && Count(fullBagCharacter.Id, 700001) == 2,
            "Full-bag failure committed earlier gold, counters or completion.");
        items.Discard(account, fullBagCharacter.Id, new(0, 0), 2);
        native.Execute(account, fullBagCharacter.Id, 101, QuestOperation.TurnIn);
        Require(Gold(fullBagCharacter.Id) == 99 && Count(fullBagCharacter.Id, 700003) == 2, "Full-bag retry did not commit once.");

        Require(native.Check(102).Any(d => d.Name == "RewardExp") && !native.Execute(account, character.Id, 102, QuestOperation.Accept).Planning.Success,
            "Unconfigured future XP silently allowed partial acceptance.");
        Require(!native.Execute(account, character.Id, 103, QuestOperation.Accept).Planning.Success, "Missing prerequisite groups passed.");
        CompletePrerequisite(character.Id, 7);
        Require(!native.Execute(account, character.Id, 103, QuestOperation.Accept).Planning.Success, "One OR group bypassed the other AND group.");
        CompletePrerequisite(character.Id, 9);
        var oldDeath = new QuestObjectiveCredit(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40327);
        native.RecordEvent(account, character.Id, oldDeath);
        native.Execute(account, character.Id, 103, QuestOperation.Accept);
        Require(native.RecordEvent(account, character.Id, oldDeath).Duplicate && native.ReadObjectives(account, character.Id, 103).Count == 0,
            "An event predating acceptance was replayed into a new quest.");
        native.RecordEvent(account, character.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40327));
        Require(progress.Get(account, character.Id, 103)?.Status == QuestStatus.Ready, "AND-of-OR prerequisites did not enable a normal lifecycle.");
        native.Execute(account, character.Id, 104, QuestOperation.Accept);
        native.RecordEvent(account, character.Id, new(QuestObjectiveEventKind.NpcTalk, Guid.NewGuid(), 10213));
        Require(progress.Get(account, character.Id, 104)?.Status == QuestStatus.Ready
            && native.ReadObjectives(account, character.Id, 104).Values.Single() == 1, "Report-to acceptance did not initialize its one-shot objective.");
        native.RecordEvent(account, character.Id, new(QuestObjectiveEventKind.NpcTalk, Guid.NewGuid(), 10219));
        Require(progress.Get(account, character.Id, 104)?.Status == QuestStatus.Ready
            && native.ReadObjectives(account, character.Id, 104).Values.Single() == 1, "NPC interaction repeated the derived acceptance count.");
        VerifyFactReadRollback(path, account, character.Id, progress);
        artifacts.Complete();
        await NativeQuestExperienceTests.Run();
        await NativeQuestSessionTests.Run();

        long Count(long id, uint template) => items.Get(account, id).Items.Where(i => i.TemplateId == template).Sum(i => (long)i.Quantity);
        ulong Gold(long id)
        {
            using var db = Open(path); using var tx = db.BeginTransaction();
            return CharacterCurrencyStore.Read(db, tx, id, 1);
        }
        void SetQuantity(long id, uint template, int quantity)
        {
            using var db = Open(path); using var command = db.CreateCommand();
            command.CommandText = "UPDATE inventory_items SET quantity=$quantity WHERE character_id=$character AND template_id=$template;";
            command.Parameters.AddWithValue("$character", id); command.Parameters.AddWithValue("$template", (long)template);
            command.Parameters.AddWithValue("$quantity", quantity); command.ExecuteNonQuery();
        }
        void CompletePrerequisite(long id, uint mission)
        {
            using var db = Open(path); using var command = db.CreateCommand();
            command.CommandText = "INSERT INTO character_quests VALUES($character,$mission,1,1);";
            command.Parameters.AddWithValue("$character", id); command.Parameters.AddWithValue("$mission", (long)mission); command.ExecuteNonQuery();
        }
    }

    private static void VerifyCurrentCatalog(string businessPath)
    {
        var reference = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(reference)) return; // CI fixtures do not require private client resources.
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(reference, game, index);
        Require(resources.GetSourceInfo("C_Mission.ini")?.Sha256 == "47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0",
            "Current mission source identity differs.");
        var catalog = new ClientQuestCatalog(resources);
        var itemCatalog = new ClientItemCatalog(new ClientDataCatalog(reference, game, index));
        var inventory = new InventoryStore(businessPath, itemCatalog.GetItem);
        var native = new NativeQuestStore(businessPath, catalog, QuestTransactionalEffects.ForInventoryRewards(inventory));
        var rabbit = catalog.Get(3234)!;
        Require(rabbit.FinishNpcId == 10213 && rabbit.Scripts[QuestPhase.Objective].Instructions.Select(i => i.Arguments[0]).SequenceEqual(new[] { "40323", "40324" }),
            "Current canonical quest IDs/fields changed.");
        Require(native.Check(3234).Select(d => d.Name).SequenceEqual(new[] { "RewardExp" }),
            "Current rabbit quest has an unexpected macro or item-definition gap beyond XP integration.");
        var starter = catalog.Get(3261)!;
        Require(starter.Scripts[QuestPhase.AcceptAction].Instructions.First().Arguments[0] == "110178"
            && native.Check(3261).Any(d => d.Name == "AcceptCloseMission") && native.Check(3261).Any(d => d.Name == "RewardBuff"),
            "Current >ushort item reference was truncated or unsupported starter effects bypassed preflight.");
        Console.WriteLine("VERIFIED current C_Mission and quests3234/3261; unconfigured XP and starter close/buff are diagnosed before acceptance.");
    }

    private static void VerifyFactReadRollback(string path, long account, long character, QuestStore store)
    {
        var definition = Mission(105, "#:AcceptInventoryItem 700004 9 1", "#:MonsterKilled 40328 1 0", "#:");
        var inventory = new InventoryStore(path, id => new(id, 10, 0, null, false, "Fixture"));
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory);
        var engine = new QuestEngine(QuestNativeRules.Create(effects.Validate));
        var reads = 0;
        Expect<InvalidOperationException>(() => store.Execute(account, character, definition, engine, QuestOperation.Accept,
            (_, _) => new Dictionary<string, long>(), (db, tx, planned) => effects.Apply(db, tx, character, planned),
            (_, _) => ++reads == 1 ? new(105, 1, null, new Dictionary<uint, QuestStatus>(), new Dictionary<uint, long>(),
                new HashSet<uint>(), new Dictionary<int, long>()) : throw new InvalidOperationException("Post-accept facts unavailable")));
        Require(store.Get(account, character, 105) is null && inventory.Get(account, character).Items.All(i => i.TemplateId != 700004),
            "Failed post-accept fact read did not roll back its item grant.");
    }

    private static QuestDefinition Mission(uint id, string accept, string goals, string rewards, string conditions = "#:If_CharLevel 1 1")
    {
        var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = id.ToString(CultureInfo.InvariantCulture); fields[2] = "Native macro fixture";
        fields[11] = conditions; fields[14] = accept; fields[15] = goals; fields[19] = rewards; return QuestDefinition.Parse(fields);
    }
    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString()); db.Open(); return db;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
