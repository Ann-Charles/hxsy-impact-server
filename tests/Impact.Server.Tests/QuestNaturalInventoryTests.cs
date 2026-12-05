using System.Buffers.Binary;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class QuestNaturalInventoryTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore("work/tmp/quest-natural-inventory-20261016/absent.db", items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var store = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        Require(store.Check(3238).Count == 0, "Canonical collection has gaps: " + string.Join(';', store.Check(3238)));
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var state = new CharacterAssetSnapshot(bag, CharacterInitialProfile.Create(4), 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress> { [3238] = new(3238, QuestStatus.Active, 1) } } };
        var world = new SharedSceneInstance(new("S002"), [new(1, 40325, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 1)]);
        var player = world.RegisterPlayer(191, 191, new(0, 0), 100, 100);
        long nextItem = 0;
        var framesMethod = typeof(GameQuestBusiness).Assembly.GetType("Impact.Game.GameMapBridge")!
            .GetMethod("QuestFrames", BindingFlags.Static | BindingFlags.NonPublic)!;
        for (var count = 1; count <= 2; count++)
        {
            var actor = world.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology);
            var death = new SceneBiologyDeathRecord(new(count, actor.ActorId, player.ActorId), Guid.NewGuid(),
                actor with { CurrentHp = 0 }, TimeSpan.Zero, SceneBiologyDeathPhase.CorpseRetention)
                { KillerLease = player, RewardOwnerCharacterId = 191 };
            var source = new CharacterAssetMutationContext(state, () => ++nextItem, () => throw new InvalidOperationException(), _ => false, _ => false);
            var result = store.PlanOwnedDeathsMemory(source, 161, 191, player.ActorId, [death], world.Key, 1000,
                _ => () => 0);
            var frames = (byte[][])framesMethod.Invoke(null, [result.Result])!;
            Require(result.Inventory.Items.Single().Quantity == count, "Canonical blood did not auto-deliver.");
            Require(frames.Any(frame => Goal(frame, 3238, 2, 40325, (ushort)count)), "Natural result lost partial held-item PMS.");
            state = state with { Inventory = result.Inventory, Quests = result.Quests! };
        }
        Console.WriteLine("VERIFIED canonical natural blood auto-delivery and emitted partial PMS counts 1,2; other goal remains incomplete.");
        VerifyItemBoundTrace(inventory);
        return Task.CompletedTask;
    }
    private static void VerifyItemBoundTrace(InventoryStore inventory)
    {
        // Current QuestTraceWnd item rows bind itemId at +40 and PMS=0 at +32.
        // S17962 changes the bag/UI only; S13039 kind1 matches PMS-bound rows.
        // S52719's item notification (event93) is the distinct refresh producer.
        var before = new InventorySnapshot([new(0, 30)], []);
        var slots = new Dictionary<ushort, (uint Item, ushort Quantity)>();
        var displayed = new Dictionary<uint, int> { [30298] = 0, [30299] = 0 };
        for (ushort count = 1; count <= 2; count++)
        {
            var after = before with { Items = [new(1, 191, 0, 3, 30298, count, Field58: 1)] };
            Feed(InventoryStatePublisher.Prepare(before, after, inventory.GetDefinition));
            Require(displayed[30298] == count, "Item-bound QuestTraceWnd remained 0 despite a correct bag and PMS; native item notification is missing.");
            before = after;
        }
        var replaced = before with { Items = [new(2, 191, 0, 3, 30299, 1, Field58: 1)] };
        Feed(InventoryStatePublisher.Prepare(before, replaced, inventory.GetDefinition));
        Require(displayed[30298] == 0 && displayed[30299] == 1, "Replacement failed to refresh removed and newly bound item rows.");
        Feed(InventoryStatePublisher.Prepare(replaced, replaced with { Items = [] }, inventory.GetDefinition));
        Require(displayed.Values.All(value => value == 0), "Full consumption left a completed item trace row behind.");
        Console.WriteLine("VERIFIED native item-bound trace notification contract: add, stack, replacement and consumption.");

        void Feed(IEnumerable<byte[]> frames)
        {
            foreach (var frame in frames)
            {
                var reader = new PacketReader(frame);
                var id = reader.U16();
                if (id == InventoryPackets.SlotUpdateMessage)
                {
                    Require(reader.U16() == 0 && reader.U16() == 0, "Fixture item is not in main bag.");
                    var slot = reader.U16(); var item = reader.U32();
                    if (item == 0) slots.Remove(slot); else slots[slot] = (item, reader.U16());
                }
                else if (id == InventoryPackets.QuantityUpdateMessage)
                {
                    Require(reader.U16() == 0, "Fixture quantity is not main bag.");
                    var slot = reader.U16(); var quantity = reader.U16(); reader.U16();
                    Require(reader.U16() == 0 && reader.Byte() == 1, "Quantity address/refresh differs."); reader.End();
                    var item = slots[slot].Item; slots[slot] = (item, quantity); Refresh(item);
                }
                else if (id == InventoryPackets.RemoveItemMessage)
                {
                    Require(reader.U16() == 0, "Fixture removal is not main bag.");
                    var slot = reader.U16(); Require(reader.U16() == 0 && reader.Byte() == 1, "Removal address/refresh differs."); reader.End();
                    if (slots.Remove(slot, out var removed)) Refresh(removed.Item);
                }
            }
        }
        void Refresh(uint item) => displayed[item] = slots.Values.Where(value => value.Item == item).Sum(value => value.Quantity);
    }
    internal static bool Goal(byte[] frame, uint mission, byte kind, uint target, ushort count)
        => frame.Length >= 13 && BinaryPrimitives.ReadUInt16LittleEndian(frame) == QuestPackets.ProgressMessage && frame[2] == 1
            && BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(3)) == ((ulong)mission << 48 | (ulong)kind << 32 | target)
            && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(11)) == count;
    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
}
