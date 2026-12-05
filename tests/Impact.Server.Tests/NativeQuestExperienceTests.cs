using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class NativeQuestExperienceTests
{
    internal static async Task Run()
    {
        const string reference = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(reference)) return;
        var resources = new ClientResourceCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var itemCatalog = new ClientItemCatalog(new ClientDataCatalog(reference, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"));
        var equipment = new ClientStrengtheningAttributeCatalog(resources, itemCatalog.GetItem, new ClientMainWeaponCatalog(resources));
        using var directory = new SqliteTestDirectory("quest-xp-tests");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("canonical-quest-xp");
        var progress = new CharacterProgressStore(path);
        var inventory = new InventoryStore(path, itemCatalog.GetItem);
        var store = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        Require(store.Check(3234).Count == 0, "Canonical rabbit mission still lacks a transactional reward backend.");
        var character = Create(0, "任务经验升级", fullBag: false);
        MakeReady(character);
        var delivery = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
            store.ExecuteWithReceipt(account, character.Id, 3234, QuestOperation.TurnIn))));
        Require(delivery.Count(r => r.Commit.Planning.Success) == 1, "Concurrent canonical delivery awarded XP twice.");
        var receipt = delivery.Single(r => r.Commit.Planning.Success);
        Require(receipt.Before is { Level: 1, Experience: 400, CurrentHp: 100 }
            && receipt.Profile is { Level: 2, Experience: 159 } profile && profile.CurrentHp == profile.MaxHp
            && profile.ExtendedProperties.GetValueOrDefault((ushort)1) == 11
            && PlayerCombatCacheSnapshot.TryCreate(profile, out _) && PlayerOffensiveCacheSnapshot.TryCreate(profile, out _),
            "Canonical 302 XP did not cross current 543 threshold, rebuild/heal or preserve later gold in the receipt.");
        Require(receipt.CreditedExperience == 302
            && receipt.BeforeInventory!.Items.Count == 0 && receipt.Inventory!.Items.Single() is { TemplateId: 10534, Quantity: 5 },
            "Canonical reward inventory snapshots are not the exact transaction transition.");
        Require(JsonSerializer.Serialize(progress.GetOrCreate(character)) == JsonSerializer.Serialize(receipt.Profile)
            && new QuestStore(path).Get(account, character.Id, 3234)?.Status == QuestStatus.Completed
            && store.ReadObjectives(account, character.Id, 3234).Count == 0,
            "XP/profile/inventory/completion did not commit together or objective cleanup was lost.");
        var reopened = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        Require(!reopened.Execute(account, character.Id, 3234, QuestOperation.TurnIn).Planning.Success
            && progress.GetOrCreate(character) is { Level: 2, Experience: 159 }, "Reentry replay changed XP or upgraded again.");
        Require(FutureField(character.Id) == 47, "XP plus gold replaced an unknown profile field.");

        var full = Create(1, "任务经验回滚", fullBag: true);
        MakeReady(full);
        var beforeFailure = JsonSerializer.Serialize(progress.GetOrCreate(full));
        Expect<InventoryOperationException>(() => store.ExecuteWithReceipt(account, full.Id, 3234, QuestOperation.TurnIn));
        Require(JsonSerializer.Serialize(progress.GetOrCreate(full)) == beforeFailure
            && new QuestStore(path).Get(account, full.Id, 3234)?.Status == QuestStatus.Ready
            && store.ReadObjectives(account, full.Id, 3234).Values.Sum() == 2,
            "Later item-capacity failure committed earlier XP/level/heal/gold or cleaned task objectives.");
        inventory.Discard(account, full.Id, new(0, 0), itemCatalog.GetItem(10534)!.MaxStack);
        var retry = store.ExecuteWithReceipt(account, full.Id, 3234, QuestOperation.TurnIn);
        Require(retry.Commit.Planning.Success && retry.Profile is { Level: 2, Experience: 159 }
            && retry.Profile.ExtendedProperties.GetValueOrDefault((ushort)1) == 11,
            "Retry after rollback did not apply one original XP reward.");

        var dead = Create(2, "任务经验死亡", fullBag: false);
        MakeReady(dead);
        WriteProfile(dead.Id, progress.GetOrCreate(dead) with { CurrentHp = 0 });
        Expect<InvalidDataException>(() => store.ExecuteWithReceipt(account, dead.Id, 3234, QuestOperation.TurnIn));
        Require(progress.GetOrCreate(dead) is { Level: 1, Experience: 400, CurrentHp: 0 }
            && new QuestStore(path).Get(account, dead.Id, 3234)?.Status == QuestStatus.Ready
            && inventory.Get(account, dead.Id).Items.Count == 0,
            "A refused dead-player reward changed XP, completed the quest or granted items.");
        var active = Create(3, "任务经验活动", fullBag: false);
        MakeReady(active);
        var sourceReads = 0;
        var activeStore = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment,
            activeEquipment: new ClientMainWeaponStrengtheningAdapter(resources, itemCatalog.GetItem),
            activeAttributeSource: id =>
            {
                Require(id == active.Id, "Active attributes were requested for a different recipient.");
                sourceReads++; return new(50, 0, 0, 0, 0, 0);
            });
        var activeResult = activeStore.ExecuteWithReceipt(account, active.Id, 3234, QuestOperation.TurnIn);
        Require(activeResult.Profile is { Level: 2, Experience: 159, AttributeBuildPlan: not null } activeProfile && sourceReads > 0
            && activeProfile.DerivedField72 > receipt.Profile!.DerivedField72
            && activeProfile.AttributeBuildPlan.Sources.SelectMany(s => s.Contributions)
                .Any(c => c.Definition.Id == "baseline.level" && c.Value == activeProfile.Level),
            "The production quest factory lost the active attack source or final runtime growth inputs.");
        var missing = Create(4, "任务经验缺契约", fullBag: false);
        MakeReady(missing);
        var missingAdapter = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment,
            activeAttributeSource: _ => new(50, 0, 0, 0, 0, 0));
        Expect<InvalidDataException>(() => missingAdapter.ExecuteWithReceipt(account, missing.Id, 3234, QuestOperation.TurnIn));
        Require(progress.GetOrCreate(missing) is { Level: 1, Experience: 400 }
            && new QuestStore(path).Get(account, missing.Id, 3234)?.Status == QuestStatus.Ready,
            "An active-source upgrade without its qualified adapter committed partial state.");
        var refused = Create(5, "任务经验发布校验", fullBag: false);
        MakeReady(refused);
        Expect<InvalidDataException>(() => store.ExecuteWithReceipt(account, refused.Id, 3234, QuestOperation.TurnIn,
            _ => throw new InvalidDataException("Live cache contract rejected")));
        Require(progress.GetOrCreate(refused) is { Level: 1, Experience: 400, CurrentHp: 100 }
            && new QuestStore(path).Get(account, refused.Id, 3234)?.Status == QuestStatus.Ready
            && store.ReadObjectives(account, refused.Id, 3234).Values.Sum() == 2
            && inventory.Get(account, refused.Id).Items.Count == 0,
            "A pre-commit scene/profile validation failure leaked rewards or objective cleanup.");
        await using var configuration = new ServerRuntimeConfiguration(path, false);
        configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with { QuestExperienceBasisPoints = 15000, MonsterExperienceBasisPoints = 30000 }, "quest multiplier"));
        var ratedStore = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment, configuration: configuration);
        var rated = Create(6, "倍率任务", fullBag: false); MakeReady(rated);
        var ratedReceipt = ratedStore.ExecuteWithReceipt(account, rated.Id, 3234, QuestOperation.TurnIn);
        Require(ratedReceipt.Profile is { Level: 2, Experience: 310 }
            && !ratedStore.Execute(account, rated.Id, 3234, QuestOperation.TurnIn).Planning.Success,
            "Quest 302*1.5 reward did not round/apply once independently of the monster rate.");
        var ratedFull = Create(7, "倍率任务回滚", fullBag: true); MakeReady(ratedFull);
        Expect<InventoryOperationException>(() => ratedStore.ExecuteWithReceipt(account, ratedFull.Id, 3234, QuestOperation.TurnIn));
        Require(progress.GetOrCreate(ratedFull) is { Level: 1, Experience: 400 }
            && new QuestStore(path).Get(account, ratedFull.Id, 3234)?.Status == QuestStatus.Ready, "Scaled XP bypassed full-bag rollback.");
        using (var db = Open()) using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT count(*) FROM experience_reward_audit WHERE character_id=$id;";
            command.Parameters.AddWithValue("$id", ratedFull.Id);
            Require((long)command.ExecuteScalar()! == 0, "Rolled-back scaled XP left a durable audit receipt.");
        }
        inventory.Discard(account, ratedFull.Id, new(0, 0), itemCatalog.GetItem(10534)!.MaxStack);
        configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with { QuestExperienceBasisPoints = 0 }, "disable quest XP"));
        var disabled = ratedStore.ExecuteWithReceipt(account, ratedFull.Id, 3234, QuestOperation.TurnIn);
        Require(disabled.Commit.Planning.Success && disabled.Profile is { Level: 1, Experience: 400 }
            && disabled.Inventory!.Items.Single().Quantity == 5, "Zero quest rate blocked non-XP quest rewards.");
        Console.WriteLine("VERIFIED canonical quest3234 RewardExp: atomic growth, separate operating multiplier, zero rate, exactly-once and post-XP full-bag rollback.");
        directory.Complete();

        Character Create(int slot, string name, bool fullBag)
        {
            var result = characters.Create(account, slot, name, 4, new byte[32]);
            var initial = progress.GetOrCreate(result);
            inventory.EnsureInitial(account, result.Id, "quest-xp-native",
                [new(0, fullBag ? (ushort)1 : (ushort)10), new(1, 18, InventoryContainerKind.Equipment)],
                fullBag ? [new(0, 0, 10534, itemCatalog.GetItem(10534)!.MaxStack)] : []);
            WriteProfile(result.Id, equipment.Rebuild(initial, inventory.Get(account, result.Id)).Profile with { Experience = 400, CurrentHp = 100 });
            using var db = Open(); using var prerequisite = db.CreateCommand();
            prerequisite.CommandText = "INSERT INTO character_quests VALUES($character,3261,1,1);";
            prerequisite.Parameters.AddWithValue("$character", result.Id); prerequisite.ExecuteNonQuery();
            return result;
        }
        void MakeReady(Character who)
        {
            Require(store.Execute(account, who.Id, 3234, QuestOperation.Accept).Progress?.Status == QuestStatus.Active,
                "Canonical prerequisite and acceptance failed.");
            store.RecordEvent(account, who.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40323));
            store.RecordEvent(account, who.Id, new(QuestObjectiveEventKind.MonsterKilled, Guid.NewGuid(), 40324));
            Require(new QuestStore(path).Get(account, who.Id, 3234)?.Status == QuestStatus.Ready, "Canonical kill targets did not become Ready.");
        }
        void WriteProfile(long id, CharacterInitialProfile value)
        {
            using var db = Open();
            CharacterProfileTestSupport.WriteWithField(db, id, value, "FutureQuestXP", 47);
        }
        long FutureField(long id)
        {
            using var db = Open(); using var command = db.CreateCommand();
            command.CommandText = "SELECT json_extract(profile_json,'$.FutureQuestXP') FROM character_progress WHERE character_id=$character;";
            command.Parameters.AddWithValue("$character", id); return (long)command.ExecuteScalar()!;
        }
        SqliteConnection Open()
        {
            var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString());
            db.Open(); return db;
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
