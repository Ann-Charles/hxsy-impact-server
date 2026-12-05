using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class QuestRewardItemFamilyTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            PlayerCombatCacheSnapshot.ClientSha256, "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        using var directory = new SqliteTestDirectory("quest-reward-families");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("quest-reward-family");
        var character = characters.Create(account, 0, "任务奖励族", 1 << 20, []);
        new CharacterProgressStore(path).GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "quest-reward-families", [new(0, 128)], []);
        var factory = new QuestStarterEffects(resources, inventory).ItemFactory;
        var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, factory);
        var previous = new ClientItemQualityCatalog(resources);
        var missions = new ClientQuestCatalog(resources).GetAll();
        var rewardIds = missions.SelectMany(m => m.Scripts[QuestPhase.RewardAction].Instructions)
            .Where(i => i.Name == "RewardItem").Select(i => QuestNativeRules.U(i.Arguments[0])).Distinct()
            .Where(id => items.GetItem(id)?.ItemType is >= 1 and <= 27 or >= 31 and <= 39 or 119).ToArray();
        var supported = rewardIds.Where(id => factory.Validate(id) is null).ToArray();
        var expanded = supported.Count(id => !previous.TryCreateEquipmentPolicy(resources.GetByClientId("C_Item.ini", id).Single().Fields, out _, out _));
        Require(supported.Contains(130101u) && expanded > 1, "The reward change only covered the reported item.");
        foreach (var id in supported)
        {
            using (var db = BusinessDatabase.Open(path))
            using (var tx = db.BeginTransaction())
            {
                effects.Apply(db, tx, character.Id, [new(QuestNativeEffects.GrantItem, [id.ToString(), "1"])]);
                tx.Commit();
            }
            var item = inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == id);
            var template = items.GetItem(id)!;
            Require(item.Quantity == 1 && item.QualityCode == template.QualityCode && item.Durability == template.InitialDurability,
                $"Reward {id} lost native base state after persistence.");
            if (template.ItemType is >= 31 and <= 36 or 119)
                Require(item.AttributeQuality == default(ItemAttributeQuality) && item.QualityCombos is not null,
                    $"Static reward {id} received ordinary random quality axes or lost its combo state.");
            else
                Require(item.AttributeQuality is { Attack: >= 100 } && item.QualityCombos is not null,
                    $"Ordinary reward {id} was created without the common generation policy.");
        }
        Require(factory.Validate(14086) is { } orange && orange.Contains("crafting"), "Orange crafting was silently treated as ordinary generation.");
        // Other templates of the same static type use the same policy, without a
        // quest/item ID allowlist. Unknown creation inputs still return diagnostics.
        var staticRows = resources.GetAll("C_Item.ini").Where(r => r.Fields[8] == "119").ToArray();
        var staticSupported = 0;
        foreach (var row in staticRows)
        {
            var id = row.ClientId!.Value;
            if (factory.Validate(id) is not null) continue;
            var instance = factory.Create(id);
            Require(instance.AttributeQuality == default(ItemAttributeQuality) && instance.QualityCombos is not null,
                "Equivalent static templates did not preserve their generation family.");
            staticSupported++;
        }
        Require(staticSupported > 1, "Static generation was qualified only for the sample ID.");
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(path, resources, inventory, equipment);
        Require(store.Check(3242).Count == 0, "The complete current mission3242 still fails its public backend preflight.");
        foreach (var id in new uint[] { 3243, 3244, 3245, 3246, 3247, 3248 })
            Console.WriteLine($"SUCCESSOR {id}: {string.Join("; ", store.Check(id).Select(d => $"{d.Name}/{d.Reason}"))}");
        Console.WriteLine($"VERIFIED canonical reward family: {supported.Length}/{rewardIds.Length} item templates persisted, {expanded} beyond NPC shop policy; static119 {staticSupported}/{staticRows.Length} templates qualified.");
        directory.Complete();
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
