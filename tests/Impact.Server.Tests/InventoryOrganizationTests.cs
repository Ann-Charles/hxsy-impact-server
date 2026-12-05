using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class InventoryOrganizationTests
{
    public static Task Run()
    {
        var definition = new ItemDefinition(990201, 10, 0, null, true, "material");
        var equipment = new ItemDefinition(990202, 1, 100, 5, false, "weapon") { WireUsesDurability = true };
        ItemDefinition? Resolve(uint id) => id == definition.Id ? definition : id == equipment.Id ? equipment : null;
        var bag = new InventoryContainer(9, 30);
        var worn = new InventoryContainer(10, 32, InventoryContainerKind.Equipment);
        var first = new InventoryItem(1, 7, 9, 2, definition.Id, 7);
        var second = first with { InstanceId = 2, Slot = 7, Quantity = 6 };
        var bound = first with { InstanceId = 3, Slot = 9, Quantity = 2, BindFlags = 16 };
        var weapon = new InventoryItem(4, 7, 9, 15, equipment.Id, 1, 95, 4, 100)
            { StrengthLevel = 20, QualityCode = 3, AttributeQuality = ItemAttributeQuality.Baseline };
        var equipped = weapon with { InstanceId = 5, ContainerId = 10, Slot = 5 };
        var before = new InventorySnapshot([bag, worn], [first, second, bound, weapon, equipped]);
        var body = new PacketWriter(498).U16(2).U16(7).U16(0).U16(2).U16(0)
            .U16(9).U16(0).U16(2).U16(0).Build()[2..];
        var request = InventoryRequests.ParseOrganize(new(body));
        Require(request.Merges[0].Source == new InventoryAddress(0, 0, 7), "C498 source address order changed.");
        var plan = InventoryOrganizationPlanner.Plan(before,
            request.Merges.Select(m => new InventoryOrganizationMerge(new(9, m.Source.Slot), new(9, m.Target.Slot))).ToArray(), Resolve);
        Require(plan.After.Items.Single(i => i.InstanceId == 1).Quantity == 10
            && plan.After.Items.Single(i => i.InstanceId == 2).Quantity == 3
            && plan.After.Items.Single(i => i.InstanceId == 3).Quantity == 2, "Stack limit or binding compatibility lost.");
        Require(plan.After.Items.Where(i => i.ContainerId == 9).Select(i => i.Slot).SequenceEqual(new ushort[] { 0, 1, 2, 3 }),
            "Bag holes were not compacted in stable order.");
        Require(plan.After.Items.Single(i => i.InstanceId == 4) == (weapon with { Slot = 3 })
            && plan.After.Items.Single(i => i.InstanceId == 5) == equipped, "Equipment identity or metadata changed.");
        Require(before.Items[0] == first && first.Quantity == 7, "Pure planning mutated the original snapshot.");
        var client = plan.Merged.Items.ToDictionary(i => new InventorySlot(i.ContainerId, i.Slot));
        var moves = plan.Moves.Select(m => new InventoryMoveRequest(new(0, 0, m.Source.Slot), new(0, 0, m.Target.Slot))).ToArray();
        var reader = new PacketReader(InventoryPackets.OrganizeReply(moves));
        Require(reader.U16() == 59616 && reader.U32() == moves.Length, "S59616 count is not u32.");
        foreach (var move in moves)
        {
            var targetSlot = reader.U16(); var targetGroup = reader.U16();
            var sourceSlot = reader.U16(); var sourceGroup = reader.U16();
            Require(targetGroup == 0 && sourceGroup == 0 && targetSlot == move.Target.Slot && sourceSlot == move.Source.Slot,
                "Native move map direction changed.");
            var source = new InventorySlot(9, sourceSlot); var target = new InventorySlot(9, targetSlot);
            var item = client[source]; client.Remove(source); client.Add(target, item with { Slot = targetSlot });
        }
        Require(reader.U16() == 0 && reader.Byte() == 0, "Successful completion is marked rejected."); reader.End();
        Require(client.Values.OrderBy(i => i.InstanceId).SequenceEqual(plan.After.Items.OrderBy(i => i.InstanceId)),
            "Native map and authoritative final slots disagree.");
        var exhausted = InventoryOrganizationPlanner.Plan(new([bag], [first with { Quantity = 4 }, second with { Quantity = 6 }]),
            [new(new(9, 7), new(9, 2))], Resolve);
        Require(exhausted.After.Items.Single().InstanceId == 1 && exhausted.After.Items.Single().Quantity == 10,
            "Exhausted source or surviving identity was not preserved.");
        var noOp = InventoryOrganizationPlanner.Plan(exhausted.After, [], Resolve);
        Require(noOp.Moves.Count == 0 && noOp.After.Items.SequenceEqual(exhausted.After.Items), "Repeated compacted sort changed items.");
        Reject(() => InventoryRequests.ParseOrganize(new(new PacketWriter(498).U16(1).Build()[2..])));
        Reject(() => InventoryRequests.ParseOrganize(new(new PacketWriter(498).U16(0).Byte(1).Build()[2..])));
        var rejected = new PacketReader(InventoryPackets.OrganizeReply([], rejected: true));
        Require(rejected.U16() == 59616 && rejected.U32() == 0 && rejected.U16() == 0 && rejected.Byte() == 1,
            "Rejected completion must unlock without moves."); rejected.End();
        return Task.CompletedTask;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Reject(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Malformed organization request accepted."); }
}
