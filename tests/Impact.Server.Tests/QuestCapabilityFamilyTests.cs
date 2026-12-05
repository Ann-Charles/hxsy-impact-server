using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class QuestCapabilityFamilyTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var catalog = new ClientQuestCatalog(resources);
        using var directory = new SqliteTestDirectory("quest-families");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-family-owner");
        var character = characters.Create(account, 0, "任务公共能力", 4, new byte[32]);
        var full = characters.Create(account, 1, "任务公共回滚", 4, new byte[32]);
        var profiles = new CharacterProgressStore(path); profiles.GetOrCreate(character); profiles.GetOrCreate(full);
        var currentItems = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(path, id => id is 1234 or 1235 ? new(id, 10, 0, null, false, "Fixture") : currentItems.GetItem(id));
        inventory.EnsureInitial(account, character.Id, "family", [new(0, 20), new(1, 18, InventoryContainerKind.Equipment)], []);
        inventory.EnsureInitial(account, full.Id, "family-full", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)], [new(0, 0, 1235, 10)]);
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory);
        new QuestCurrencyRewards(resources).Register(effects);
        var definitions = new Dictionary<uint, QuestDefinition>
        {
            [100] = Mission(100, "#:NPCItem 1234", "#:RewardGold 6 7"),
            [101] = Mission(101, "#:PlayerLevel 1 2", "#:RewardGold 6 11"),
            [102] = Mission(102, "#:PlayerLevel 2 2", "#:RewardGold 6 13"),
            [103] = Mission(103, "#:NPCItem 1234", "#:RewardGold 6 17:RewardItem 1235 1"),
            [104] = Mission(104, "#:MonsterTreasureGot 40323 75 1234 2", "#:RewardGold 6 19"),
            [105] = Mission(105, "#:PlayerLevel 1 1", "#:RewardGold 5 1"),
            [106] = Mission(106, "#:PlayerLevel 1 1", "#:RewardGold 65535 1"),
            [107] = Mission(107, "#:MonsterTreasureGot 40323 100 1234 1:MonsterTreasureGot 40324 100 1234 1", "#:"),
            [108] = Mission(108, "#:MonsterTreasureGot 40323 100 1234 1:MonsterTreasureGot 40324 100 1234 2", "#:"),
            [109] = Mission(109, "#:PlayerLevel 1 1", "#:RewardGold 6 17:RewardItem 1234 1"),
            [110] = Mission(110, "#:ItemCollect 1234 2 0 0 0", "#:")
        };
        var native = new NativeQuestStore(path, id => definitions.GetValueOrDefault(id), effects);
        var currency = new CharacterCurrencyStore(path);
        Require(native.Check(105).Any(d => d.Name == "RewardGold") && native.Check(106).Any(d => d.Name == "RewardGold"),
            "Unknown/guild ownership silently became a personal quest reward.");
        Expect<InventoryOperationException>(() => native.Execute(account, full.Id, 100, QuestOperation.Accept));
        Require(native.Get(account, full.Id, 100) is null && native.ReadObjectives(account, full.Id, 100).Count == 0,
            "Failed acceptance retained its staged quest/objective row.");
        native.Execute(account, full.Id, 109, QuestOperation.Accept);
        Expect<InventoryOperationException>(() => native.Execute(account, full.Id, 109, QuestOperation.TurnIn));
        Require(currency.GetBalance(account, full.Id, 6) == 0 && native.Get(account, full.Id, 109)?.Status == QuestStatus.Ready,
            "A later full-bag award leaked an earlier adventure-currency credit.");
        Require(native.Execute(account, character.Id, 100, QuestOperation.Accept).Progress?.Status == QuestStatus.Ready
            && native.ReadObjectives(account, character.Id, 100).Values.Single() == 1 && Count(1234) == 1,
            "NPCItem did not derive grant + objective inside acceptance.");
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => native.Execute(account, character.Id, 100, QuestOperation.TurnIn))));
        Require(concurrent.Count(r => r.Planning.Success) == 1 && Count(1234) == 0
            && currency.GetBalance(account, character.Id, 6) == 7 && currency.GetBalance(account, character.Id, 1) == 0,
            "Delivery duplicated or routed adventure currency into gold.");
        Require(native.Execute(account, character.Id, 101, QuestOperation.Accept).Progress?.Status == QuestStatus.Active,
            "Level goal ignored current authoritative level.");
        SetLevel(2);
        Require(native.RefreshActive(account, character.Id).Single().Status == QuestStatus.Ready, "Level increase did not satisfy an active goal.");
        Require(native.Execute(account, character.Id, 102, QuestOperation.Accept).Progress?.Status == QuestStatus.Ready, "Maximum-level goal did not use <=.");
        SetLevel(3);
        Require(!native.Execute(account, character.Id, 102, QuestOperation.TurnIn).Planning.Success
            && native.RefreshActive(account, character.Id).Single().Status == QuestStatus.Active, "Stale maximum-level Ready was rewarded.");
        native.Execute(account, character.Id, 101, QuestOperation.TurnIn);
        native.Execute(account, character.Id, 103, QuestOperation.Accept);
        using (var db = Open()) using (var tx = db.BeginTransaction())
        { inventory.AddItems(db, tx, character.Id, 10, new(0, 0, 0, 0, 1235, 1)); tx.Commit(); }
        var cap = new ClientCurrencyCatalog(resources).GetByKey(6)!.UiMaximum;
        currency.SetBalance(account, character.Id, 6, cap);
        Expect<InvalidDataException>(() => native.Execute(account, character.Id, 103, QuestOperation.TurnIn));
        Require(Count(1234) == 1 && native.Get(account, character.Id, 103)?.Status == QuestStatus.Ready
            && native.ReadObjectives(account, character.Id, 103).Values.Single() == 1,
            "Currency overflow committed objective/item recycling.");
        currency.SetBalance(account, character.Id, 6, 18);
        native.Execute(account, character.Id, 103, QuestOperation.TurnIn);
        Require(Count(1234) == 0 && currency.GetBalance(account, character.Id, 6) == 35, "Retry after currency rollback failed.");

        var scene = new SceneInstanceKey("quest-family-scene");
        SceneBiologyDeathRecord Death() => new(new(1, 0xC0000001, 11), Guid.NewGuid(),
            new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true), TimeSpan.Zero, SceneBiologyDeathPhase.Unscheduled);
        var old = Death(); native.RecordOwnedDeath(account, character.Id, 11, old, scene, 1000);
        native.Execute(account, character.Id, 104, QuestOperation.Accept);
        Require(native.RecordOwnedDeath(account, character.Id, 11, old, scene, 1000)!.Duplicate, "Old death was rerolled after acceptance.");
        Require(native.RecordOwnedDeath(account, character.Id, 12, Death(), scene, 1000) is null, "Foreign killer got quest ground loot.");
        Require(native.RecordOwnedDeath(account, character.Id, 11, Death(), scene, 1000, () => 76)!.Ground.Count == 0, "Drop ratio comparison ignored > boundary.");
        var retryDeath = Death();
        Expect<InvalidDataException>(() => native.RecordOwnedDeath(account, character.Id, 11, retryDeath, scene, 1000, () => 100));
        var first = native.RecordOwnedDeath(account, character.Id, 11, retryDeath, scene, 1000, () => 75)!;
        Require(first.Ground.Count == 0 && Count(1234) == 1, "Failed draw receipt leaked, inclusive V15 boundary changed, or automatic inventory delivery failed.");
        var reopened = new NativeQuestStore(path, id => definitions.GetValueOrDefault(id), effects);
        Require(reopened.RecordOwnedDeath(account, character.Id, 11, retryDeath, scene, 1000, () => throw new Exception("Replay draw"))!.Duplicate,
            "Reentry duplicated quest drop.");
        var pickup = new MonsterRewardStore(path, inventory, new(new(resources), new(resources, currentItems.GetItem, new(resources))));
        Require(native.RefreshActive(account, character.Id).Count == 0 && Count(1234) == 1, "One item completed target two.");
        Require(native.ReadInventoryGoals(account, character.Id).Single(g => g.MissionId == 104) is { Kind: 2, TargetId: 40323, ItemId: 1234, Count: 1 },
            "Partial inventory count used an item/kill PMS key or remained zero.");
        var second = native.RecordOwnedDeath(account, character.Id, 11, Death(), scene, 1000, () => 0)!;
        Require(second.Ground.Count == 0 && Count(1234) == 2, "Second automatic delivery failed.");
        Require(native.RefreshActive(account, character.Id).Single().Status == QuestStatus.Ready, "Common pickup did not refresh inventory goal.");
        Require(native.RecordOwnedDeath(account, character.Id, 11, Death(), scene, 1000)!.Ground.Count == 0, "Ready quest continued dropping.");
        native.Execute(account, character.Id, 104, QuestOperation.TurnIn);
        Require(Count(1234) == 0 && currency.GetBalance(account, character.Id, 6) == 54, "Quest loot was not recycled with delivery.");
        Require(native.Check(108).Count == 0, "Confirmed first-registration drop quantity is still blocked.");
        native.Execute(account, character.Id, 107, QuestOperation.Accept);
        var shared = native.RecordOwnedDeath(account, character.Id, 11, Death(), scene, 1000)!;
        Require(shared.Ground.Count == 0 && Count(1234) == 1, "Shared quest item did not auto-deliver once.");
        native.RefreshActive(account, character.Id);
        Require(native.Execute(account, character.Id, 107, QuestOperation.TurnIn).Planning.Success && Count(1234) == 0,
            "Two monster sources recycled their shared quest item twice.");
        native.Execute(account, character.Id, 108, QuestOperation.Accept);
        var alternate = Death(); alternate = alternate with { FinalActor = alternate.FinalActor with { BiologyId = 40324 } };
        native.RecordOwnedDeath(account, character.Id, 11, alternate, scene, 1000);
        Require(Count(1234) == 1 && native.ReadInventoryGoals(account, character.Id).Single(g => g.MissionId == 108).TargetId == 40323,
            "Alternate monster source invented a second native PMS key or retained its later quantity.");
        native.RefreshActive(account, character.Id);
        Require(native.Get(account, character.Id, 108)?.Status == QuestStatus.Ready
            && native.RecordOwnedDeath(account, character.Id, 11, Death(), scene, 1000)!.DeliveredItems.Count == 0
            && native.Execute(account, character.Id, 108, QuestOperation.TurnIn).Planning.Success && Count(1234) == 0,
            "First registered shared-item goal failed readiness, drop cap or single recycling.");

        // Same drop family with a full main bag: only capacity failure falls back to floor.
        native.Execute(account, full.Id, 104, QuestOperation.Accept);
        var overflow = native.RecordOwnedDeath(account, full.Id, 11, Death(), scene, 1000, () => 0)!;
        Require(overflow.Ground.Count == 1 && overflow.Inventory!.Items.All(i => i.TemplateId != 1234), "Full bag lost or partially credited quest loot.");
        Expect<InventoryOperationException>(() => pickup.PickUp(account, full.Id, scene, new(0, 0), overflow.Ground.Single().ActorId, 1000));
        using (var db = Open()) using (var cmd = db.CreateCommand())
        { cmd.CommandText = "DELETE FROM inventory_items WHERE character_id=$c;"; cmd.Parameters.AddWithValue("$c", full.Id); cmd.ExecuteNonQuery(); }
        Require(pickup.PickUp(account, full.Id, scene, new(0, 0), overflow.Ground.Single().ActorId, 1000) is not null
            && native.ReadInventoryGoals(account, full.Id).Single().Count == 1, "Manual overflow pickup failed to change the same inventory PMS count.");
        native.Execute(account, character.Id, 110, QuestOperation.Accept);
        using (var db = Open()) using (var tx = db.BeginTransaction())
        { inventory.AddItems(db, tx, character.Id, 1, new(0, 0, 0, 0, 1234, 1)); tx.Commit(); }
        var itemGoal = native.ReadClientSnapshot(account, character.Id).InventoryGoals.Single(g => g.MissionId == 110);
        Require(itemGoal is { Kind: 10, TargetId: 1234, ItemId: 1234, Count: 1 }, "ItemCollect PMS uses wrong key/count or misses reentry.");
        var restoredGoals = NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(native.ReadClientSnapshot(account, full.Id))).Goals;
        Require(restoredGoals.GetValueOrDefault((104UL << 48) | (2UL << 32) | 40323) == 1,
            "Full native reentry snapshot lost partial MonsterTreasureGot count.");
        restoredGoals = NativeQuestSessionTests.ReadSnapshot(QuestPackets.Snapshot(native.ReadClientSnapshot(account, character.Id))).Goals;
        Require(restoredGoals.GetValueOrDefault((110UL << 48) | (10UL << 32) | 1234) == 1,
            "Full native reentry snapshot lost partial ItemCollect count.");

        var equipment = new ClientStrengtheningAttributeCatalog(resources, currentItems.GetItem, new(resources));
        var current = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        var sharedDropFamilies = catalog.GetAll().Where(d => d.Scripts[QuestPhase.Objective].Instructions
            .Where(i => i.Name == "MonsterTreasureGot" && i.Arguments.Count == 4)
            .GroupBy(i => i.Arguments[2]).Any(g => g.Count() > 1)).ToArray();
        foreach (var task in sharedDropFamilies)
        {
            var sourceDrops = task.Scripts[QuestPhase.Objective].Instructions.Where(i => i.Name == "MonsterTreasureGot").ToArray();
            var registered = QuestNativeRules.RegisteredObjectives(task).Where(i => i.Name == "MonsterTreasureGot").ToArray();
            Require(registered.Select(i => (i.Arguments[0], i.Arguments[2], i.Arguments[3]))
                .SequenceEqual(sourceDrops.GroupBy(i => i.Arguments[2]).Select(g => g.First()).Select(i => (i.Arguments[0], i.Arguments[2], i.Arguments[3]))),
                "Current shared-item family did not retain original first monster/item/quantity registration.");
        }
        Console.WriteLine($"VERIFIED current shared drop registration: {sharedDropFamilies.Length} task definitions; all monster producers retained, one native PMS/held-item/recycling goal per item. Alternate-source functional boundary uses the isolated108 fixture.");
        foreach (var family in new[] { "RewardGold", "PlayerLevel", "NPCItem", "MonsterTreasureGot" })
        {
            var tasks = catalog.GetAll().Where(d => d.Scripts.Values.Any(s => s.Instructions.Any(i => i.Name == family))).ToArray();
            var familyGaps = tasks.SelectMany(d => current.Check(d.Id).Where(e => e.Name == family)).ToArray();
            Require(familyGaps.All(g => g.Reason != "Unverified/unsupported macro."), $"Canonical {family} has no family handler.");
            Console.WriteLine($"VERIFIED {family}: {tasks.Length} canonical task references scanned; {familyGaps.Length} explicit parameter/item-backend gaps retained; other phases independently qualify.");
        }
        // Full current NPCItem mission, including original item/rewards/prerequisites.
        var actual = catalog.Get(3239)!;
        foreach (var prerequisite in actual.Scripts[QuestPhase.AcceptCondition].Instructions.Where(i => i.Name == "If_FMS"))
        { using var db = Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "INSERT INTO character_quests VALUES($c,$m,1,1);";
          cmd.Parameters.AddWithValue("$c", character.Id); cmd.Parameters.AddWithValue("$m", long.Parse(prerequisite.Arguments[0].Split(';')[0])); cmd.ExecuteNonQuery(); }
        SetLevel(1); // Restore the qualified normal initial profile for the real XP producer.
        Require(current.Execute(account, character.Id, 3239, QuestOperation.Accept).Progress?.Status == QuestStatus.Ready,
            "Current3239 full lifecycle did not become Ready from derived NPCItem.");
        Require(current.Execute(account, character.Id, 3239, QuestOperation.TurnIn).Planning.Success
            && Count(uint.Parse(actual.Scripts[QuestPhase.Objective].Instructions.Single().Arguments[0])) == 0,
            "Current3239 original item was not recycled during reward commit.");
        directory.Complete();

        long Count(uint id) => inventory.Get(account, character.Id).Items.Where(i => i.TemplateId == id).Sum(i => (long)i.Quantity);
        SqliteConnection Open() { var db = new SqliteConnection("Data Source=" + path); db.Open(); return db; }
        void SetLevel(ushort level)
        { using var db = Open(); using var cmd = db.CreateCommand(); cmd.CommandText = "UPDATE character_progress SET level=$l WHERE character_id=$c;";
          cmd.Parameters.AddWithValue("$c", character.Id); cmd.Parameters.AddWithValue("$l", level); cmd.ExecuteNonQuery(); }
    }
    private static QuestDefinition Mission(uint id, string goals, string reward)
    { var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = id.ToString(CultureInfo.InvariantCulture); fields[2] = "Family fixture";
      fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:"; fields[15] = goals; fields[19] = reward; return QuestDefinition.Parse(fields); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
}
