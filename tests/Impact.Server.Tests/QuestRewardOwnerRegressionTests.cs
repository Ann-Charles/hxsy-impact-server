using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestRewardOwnerRegressionTests
{
    internal static Task Run()
    {
        const long owner = 7201;
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var absent = Path.Combine("work", "tmp", "quest-reward-owner-repro", "absent.db");
        var inventory = new InventoryStore(absent, items.GetItem);
        var catalog = new QuestStarterEffects(resources, inventory).ItemFactory;
        foreach (var itemId in new uint[] { 110193, 30297 })
        {
            // Freeze the actual canonical generation once, preserving random quality.
            var prototype = catalog.Create(itemId);
            Require(prototype.CharacterId == 0, "Canonical factory no longer returns an unowned prototype; update this reproducer.");
            var effects = QuestTransactionalEffects.ForInventoryRewards(inventory, new(catalog.Validate, _ => prototype));
            var definition = Mission(49950, itemId);
            var store = new NativeQuestStore(absent, id => id == definition.Id ? definition : null, effects);
            var before = new CharacterAssetSnapshot(new([new(0, 2)], []), CharacterInitialProfile.Create(4), 1, 0, 0)
            {
                Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
                    { [definition.Id] = new(definition.Id, QuestStatus.Ready, 1) } }
            };
            var allocations = 0;
            var source = new CharacterAssetMutationContext(before, () => ++allocations, () => throw new InvalidOperationException(), _ => false, _ => false);
            var result = store.PlanOperationMemory(source, 1, owner, definition.Id, QuestOperation.TurnIn);
            Require(result.Result.Commit.Planning.Success && result.Quests!.Progress[definition.Id].Status == QuestStatus.Completed,
                "Reward delivery did not produce Completed.");
            var received = result.Inventory.Items.Single();
            var frames = InventoryStatePublisher.Prepare(before.Inventory, result.Inventory, inventory.GetDefinition);
            Require(received == (prototype with { InstanceId = 1, CharacterId = owner, ContainerId = 0, Slot = 0, Quantity = 1 }),
                "Memory reward lost ownership or changed frozen instance generation.");
            var pickup = frames.Single(frame => BinaryPrimitives.ReadUInt16LittleEndian(frame) == GroundTreasurePackets.PickUpOkMessage);
            Require(BinaryPrimitives.ReadUInt32LittleEndian(pickup.AsSpan(2)) == owner
                && BinaryPrimitives.ReadUInt32LittleEndian(pickup.AsSpan(6)) == itemId,
                "Pickup UI did not use the reward recipient and original client item ID.");
            var replayState = before with { Inventory = result.Inventory, Profile = result.Profile, Quests = result.Quests! };
            var replay = store.PlanOperationMemory(source with { State = replayState }, 1, owner, definition.Id, QuestOperation.TurnIn);
            Require(!replay.Changed && !replay.Result.Commit.Planning.Success && allocations == 1,
                "Completed task replay allocated or granted another reward.");
            var foreign = QuestTransactionalEffects.ForInventoryRewards(inventory,
                new(catalog.Validate, _ => prototype with { CharacterId = owner + 1 }));
            var denied = false;
            try { foreign.CreateItemPrototype(itemId, owner); }
            catch (InvalidDataException) { denied = true; }
            Require(denied, "Reward binding silently reassigned an already-owned prototype.");
        }
        Require(!File.Exists(absent), "Pure reward planning opened a business database.");
        return Task.CompletedTask;
    }

    private static QuestDefinition Mission(uint id, uint item)
    {
        var fields = Enumerable.Repeat("", 30).ToArray();
        fields[0] = id.ToString(); fields[2] = "Reward owner reproducer"; fields[11] = "#:If_CharLevel 1 1";
        fields[14] = "#:"; fields[15] = "#:PlayerLevel 1 1"; fields[19] = $"#:RewardItem {item} 1";
        return QuestDefinition.Parse(fields);
    }
    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
