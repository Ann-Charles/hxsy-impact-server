using System.Reflection;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class CurrentGameplayRepairTests
{
    // Pure proposals against the selected current Data. No fixture database,
    // account creation, live asset mutation or full-suite execution.
    internal static void Run()
    {
        SharedScenePlayerTargetSkillTests.VerifyTwoHitLifetime();
        var resources = ClientResourceIdentity.OpenData(Directory.GetCurrentDirectory());
        var items = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var inventory = new InventoryStore("work/tmp/unused-gameplay-repair.db", items.GetItem);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var quests = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var bag = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment), new(2, 30, InventoryContainerKind.Bag, 4)],
            [new(1, 1, 2, 7, 30298, 2), new(2, 1, 1, 0, 30298, 9)]);
        var state = new CharacterAssetSnapshot(bag, CharacterInitialProfile.Create(16384), 1, 0, 0)
        { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
            { [3238] = new(3238, QuestStatus.Active, 1) } } };
        var goals = quests.ReadMemorySnapshot(state.Profile, bag, state.Quests).InventoryGoals;
        Require(goals.Single(g => g.ItemId == 30298).Count == 2, "Task count included equipment or missed held quantity.");
        var readyMethod = typeof(GameQuestBusiness).Assembly.GetType("Impact.Server.Hosting.LocalServer")!
            .GetMethod("CompleteMapReadyFrames", BindingFlags.Static | BindingFlags.NonPublic)!;
        var frames = (byte[][])readyMethod.Invoke(null, [Array.Empty<byte[]>(), quests, state,
            (Func<uint, ItemDefinition?>)items.GetItem, 1u])!;
        var migration = Array.FindIndex(frames, f => f.AsSpan().SequenceEqual(ZonePackets.MigrationDone()));
        Require(frames[migration + 1].AsSpan().SequenceEqual(ActorStatePackets.RefreshOwnDisplay(1)),
            "Initial health display was refreshed before native HUD construction or changed real HP.");
        var quantity = Array.FindLastIndex(frames, f => BitConverter.ToUInt16(f) == InventoryPackets.QuantityUpdateMessage);
        Require(quantity > migration && BitConverter.ToUInt16(frames[quantity], 6) == 2,
            "Existing held items were not notified after task view construction.");
        Require(BitConverter.ToUInt16(frames[quantity], 4) == 7 && BitConverter.ToUInt16(frames[quantity], 10) == 4,
            "Task item notification exchanged bag group and slot.");
        Require(InventoryPackets.HeldItemQuantities(bag, items.GetItem, new HashSet<uint> { 30298 }).Count == 1,
            "Non-bag items acquired task quantity notifications.");

        var catalog = new ClientTreasureIndexCatalog(resources, items.GetItem);
        var exchanges = new TreasureIndexExchangeStore(inventory.DatabasePath, inventory, catalog);
        var supported = new List<TreasureIndexExchangeDefinition>();
        foreach (var row in resources.GetAll("C_TreasureIndex.ini"))
        {
            try
            {
                var entry = catalog.Get(row.ClientId!.Value);
                if (entry.ContextMask != 0 || entry.CapabilityThreshold > 120) continue;
                _ = catalog.Create(entry.ItemId, 1);
                supported.Add(entry);
            }
            catch (InvalidDataException) { }
        }
        var cases = new[] { supported.First(e => e.CurrencyKey == 11 && e.MaterialItemId == 0),
            supported.First(e => e.CurrencyKey == 18 && e.MaterialItemId == 0),
            supported.First(e => e.MaterialItemId != 0 && e.MaterialItemId != e.ItemId) };
        long nextItem = 100;
        foreach (var entry in cases)
        {
            var input = new InventorySnapshot([new(0, 30)], entry.MaterialItemId == 0 ? []
                : [new(3, 1, 0, 0, entry.MaterialItemId, entry.MaterialQuantity)]);
            var initial = state with { Inventory = input, Profile = state.Profile with
                { ExtendedProperties = new Dictionary<ushort, ulong> { [entry.CurrencyKey] = 10000000 } } };
            CharacterAssetMutationContext Context(CharacterAssetSnapshot value) => new(value, () => ++nextItem,
                () => throw new InvalidOperationException(), _ => false, _ => false);
            var request = new TreasureIndexExchangeRequest(entry.EntryId, 1);
            Require(MapGameBusinessMessages.Contains(new PacketWriter(TreasureIndexRequests.ExchangeMessage)
                .U32(entry.EntryId).U32(1).Build()), "Five-service exchange request is unhandled.");
            var planned = exchanges.PlanMemory(Context(initial), 1, request, 120, true, 1000);
            Require(planned.Inventory.Items.Where(i => i.TemplateId == entry.ItemId).Sum(i => i.Quantity) == entry.OutputQuantity
                && planned.Profile.ExtendedProperties[entry.CurrencyKey] == 10000000 - entry.UnitCost,
                "Exchange did not atomically plan source quantity and balance.");
            Require(initial.Inventory == input && initial.Profile.ExtendedProperties[entry.CurrencyKey] == 10000000,
                "Proposal mutated the original role state.");
            Reject(() => exchanges.PlanMemory(Context(initial with { Profile = initial.Profile with
                { ExtendedProperties = new Dictionary<ushort, ulong>() } }), 1, request, 120, true, 1000));
            Reject(() => exchanges.PlanMemory(Context(initial with { Inventory = new([new(0, 0)], []) }),
                1, request, 120, true, 1000));
            if (entry.MaterialItemId != 0)
                Require(!planned.Inventory.Items.Any(i => i.TemplateId == entry.MaterialItemId), "Exchange materials were not consumed.");
            if (entry.CurrencyKey == 18)
                Reject(() => exchanges.PlanMemory(Context(initial), 1, request, 120, false, 1000));
        }
        Console.WriteLine("PASS current-data task view ordering and bag counts; exchange routing, normal/golden currencies, materials, full bag and insufficient balance.");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidDataException or InventoryOperationException) { return; }
        throw new InvalidOperationException("Invalid exchange proposal succeeded.");
    }
}
