using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Pure delivery/draw checks for the concentrated phase; no PG setup or runtime
// mutation is performed on feature delivery.
internal static class GiftBundleDeliveryTests
{
    public static Task Run()
    {
        var material = new ItemDefinition(920301, 10, 0, null, true, "bundle material") { ItemType = 57 };
        var other = new ItemDefinition(920302, 99, 0, null, true, "second reward") { ItemType = 57 };
        var bag = new InventoryContainer(0, 2);
        var stack = InventoryItemFactory.CreateBase(material, 3) with { InstanceId = 1, Quantity = 7, BindFlags = 4 };
        ItemDefinition? Resolve(uint id) => id == material.Id ? material : id == other.Id ? other : null;
        long next = 10;
        var before = new InventorySnapshot([bag], [stack]);
        var prototype = InventoryItemFactory.CreateBase(material, 3) with { BindFlags = 4 };
        var split = InventoryDeliveryPlanner.Plan(before, material, 5, prototype, Resolve, () => ++next);
        Require(split.After.Items.Count == 2 && split.After.Items.Single(i => i.InstanceId == 1).Quantity == 10
            && split.After.Items.Single(i => i.InstanceId != 1).Quantity == 2,
            "Bundle quantities must fill the existing stack and split at the template limit.");
        Require(before.Items.Single().Quantity == 7, "Pure bundle planning mutated the authoritative source.");
        var full = split.After;
        var merged = InventoryDeliveryPlanner.Plan(full, material, 3, prototype, Resolve);
        Require(merged.After.Items.Count == 2 && merged.After.Items.Sum(i => i.Quantity) == 15,
            "Full bag with compatible stack room was rejected.");
        var rejected = false;
        try { InventoryDeliveryPlanner.Plan(full, other, 1, InventoryItemFactory.CreateBase(other, 3), Resolve); }
        catch (InventoryOperationException e) when (e.Error == InventoryError.StackFull) { rejected = true; }
        Require(rejected && full.Items.Sum(i => i.Quantity) == 12,
            "A later bundle reward either fit incorrectly or changed the earlier snapshot.");
        rejected = false;
        try { InventoryDeliveryPlanner.Plan(full, material, 1,
            InventoryItemFactory.CreateBase(material, 3), Resolve); }
        catch (InventoryOperationException e) when (e.Error == InventoryError.StackFull) { rejected = true; }
        Require(rejected, "Unbound rewards merged into the source's bound stack.");

        var fixedGroups = ClientFortuneBagDrawPlan.Create(new(1, 920310, 0,
            [new(1, material.Id, 5, 0, 0, 0, 1, 0, 100), new(2, other.Id, 7, 0, 0, 0, 2, 0, 100)]));
        Require(fixedGroups.Draw(_ => 0).Select(r => r.ItemId).SequenceEqual(new[] { material.Id, other.Id }),
            "A fixed multi-group gift bundle was reduced to one reward.");
        var lottery = ClientFortuneBagDrawPlan.Create(new(1, 920311, 0,
            [new(1, material.Id, 2, 0, 0, 0, 1, 0, 1), new(2, other.Id, 3, 0, 0, 0, 1, 0, 1)]));
        Require(lottery.Draw(_ => 1).Single().ItemId == other.Id,
            "Random gift candidates were incorrectly granted together.");
        var optionalTail = ClientFortuneBagDrawPlan.Create(new(1, 920312, 0,
            [new(1, material.Id, 1, 0, 0, 0, 98, 0, 1)]));
        Require(optionalTail.Draw(range => range - 1).Count == 0, "Group98 empty tail was turned into a guaranteed item.");
        var resources = new ClientResourceCatalog(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index);
        var items = new ClientItemCatalog(new(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index), resources);
        var bundles = new ClientItemUseCatalog(resources, itemCatalog: items);
        var gift = bundles.Plan(63322, ItemUseRequestKind.Normal).RewardContainer;
        Require(gift is { RequiresSelection: false, Source: "S46230", Rewards.Count: 3 }
            && gift.Rewards.All(r => r.Equipment is null && r.StaticTemplate is not null)
            && gift.Draw!(_ => 0).Count == 3,
            "Canonical fixed gift's three plain rewards still require equipment or became a single random item.");
        Require(!bundles.Plan(64225, ItemUseRequestKind.Normal).Supported,
            "A mixed gift dropped its unqualified seven-day reward and granted the remainder.");
        return Task.CompletedTask;
    }

    private static void Require(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
