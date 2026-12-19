using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class BankExpansionFeedbackTests
{
    internal static void Run(bool personalOnly = false)
    {
        var resources = ClientResourceIdentity.OpenData(Directory.GetCurrentDirectory());
        var catalog = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var bag = resources.GetAll("C_Item.ini").Where(r => r.ClientId is not null && r.Fields.Length == 69 && r.Fields[8] == "56")
            .Select(r => catalog.GetItem(r.ClientId!.Value)!).First(d => d.BagExpansionCapacity > 0 && (d.StaticFlags & 0x40000010UL) == 0);
        var store = new InventoryStore("work/tmp/unused-bank-expansion-repro.db", catalog.GetItem);
        var profile = CharacterInitialProfile.Create(16384);
        CharacterAssetMutationContext Context(InventorySnapshot inventory) => new(new(inventory, profile, 1, 0, 0),
            () => throw new InvalidOperationException("Whole bag movement must not allocate an instance."),
            () => throw new InvalidOperationException(), _ => false, _ => false);
        var role = new InventorySnapshot([new(0, 30)], [new(1, 1, 0, 19, bag.Id, 1)]);
        // Exact real C54095 address family: from0/0/19 to13/13/N, not the
        // synthetic group0 input used by the earlier planner-only check.
        InventoryMoveRequest Request(InventoryAddress from, InventoryAddress to) => InventoryRequests.ParseMove(
            new PacketReader(new PacketWriter(InventoryRequests.MoveMessage).U16(from.Kind).U16(from.Slot).U16(from.Group)
                .U16(to.Kind).U16(to.Slot).U16(to.Group).Build().AsSpan(2).ToArray()));
        if (!personalOnly) foreach (ushort slot in new ushort[] { 1, 11, 21, 31, 41 })
        {
            var installed = AccountBankInventory.Plan(store, Context(role), 1, AccountBankInventory.Empty(),
                Request(new(0, 0, 19), new(13, 13, slot)));
            var child = installed.AfterAccount.Containers.Single(c => c.Kind == InventoryContainerKind.AccountBank && c.GroupId == slot);
            Require(child.Capacity == bag.BagExpansionCapacity && installed.Reply.Target == new InventoryAddress(13, 13, slot)
                && installed.AfterAccount.Items.Single().InstanceId == 1, "Real kind13/group13 installation or ACK failed.");
            var removed = AccountBankInventory.Plan(store, Context(installed.After), 1, new(1, installed.AfterAccount),
                Request(new(13, 13, slot), new(12, (ushort)(slot / 10 * 10), ushort.MaxValue)));
            Require(removed.After.Items.Single().InstanceId == 1 && removed.AfterAccount.Items.Count == 0 && removed.Reply.Target.Kind == 0,
                "Actual native right-click did not unequip the attachment to an ordinary role bag.");
            if (slot == 1)
            {
                var occupied = installed.AfterAccount with { Items = installed.AfterAccount.Items.Append(new(2, 0, child.Id, 0, bag.Id, 1)).ToArray() };
                try
                {
                    AccountBankInventory.Plan(store, Context(installed.After), 1, new(1, occupied),
                        Request(new(13, 13, slot), new(12, 0, ushort.MaxValue)));
                    throw new InvalidOperationException("Native right-click removed an occupied account bag.");
                }
                catch (InventoryOperationException error) when (error.Error == InventoryError.BagNotEmpty) { }
                var full = installed.After with { Items = Enumerable.Range(0, 30)
                    .Select(i => new InventoryItem(100 + i, 1, 0, (ushort)i, bag.Id, 1)).ToArray() };
                try
                {
                    AccountBankInventory.Plan(store, Context(full), 1, new(1, installed.AfterAccount),
                        Request(new(13, 13, slot), new(12, 0, ushort.MaxValue)));
                    throw new InvalidOperationException("Native right-click discarded a bag when the role inventory was full.");
                }
                catch (InventoryOperationException error) when (error.Error == InventoryError.StackFull) { }
            }
        }
        if (!personalOnly) Console.WriteLine("PASS actual native account right-click -> kind12/base/FFFF unequips across all five page families; occupied bag and full role inventory refuse safely.");

        var bank = CharacterBankInventory.Ensure(role);
        Require(ReferenceEquals(bank, CharacterBankInventory.Ensure(bank)), "Personal opening changes declared containers repeatedly.");
        _ = InventoryStore.PlanAssetRelocations(1, role, bank);
        var lease = new ScenePlayerLease(1, Guid.NewGuid());
        var npc = new SceneNpcInteractionContext(lease, new("bank-expansion"), 100, 10600, Guid.NewGuid());
        var facts = new GameInventorySceneFacts(100, 100, 100, 0, 1, null, [npc]) { BankContext = npc };
        var business = new GameInventoryBusiness(store, null!, null);
        GameInventoryBusinessPlan Move(InventorySnapshot state, InventoryAddress from, InventoryAddress to, GameInventorySceneFacts? authority = null)
        {
            var frame = InventoryPackets.MoveReply(Request(from, to), true);
            return business.Plan(InventoryRequests.MoveMessage, new PacketReader(frame.AsSpan(2, 12).ToArray()), Context(state), 1, authority ?? facts);
        }
        try
        {
            Move(bank, new(0, 0, 19), new(5, 4, 1), facts with { BankContext = null });
            throw new InvalidOperationException("Personal bank bag installed without its NPC authority.");
        }
        catch (InventoryOperationException) { }
        var equipped = Move(bank, new(0, 0, 19), new(5, 4, 1));
        var expanded = equipped.Mutation.Inventory;
        BagExpansionInventory.Validate(expanded, catalog.GetItem);
        var personalChild = expanded.Containers.Single(c => c.Kind == InventoryContainerKind.Bank && c.GroupId == 1);
        Require(personalChild.Capacity == bag.BagExpansionCapacity
            && expanded.Containers.Where(c => c.Kind == InventoryContainerKind.Bank).Sum(c => c.Capacity) == 40 + bag.BagExpansionCapacity
            && equipped.Mutation.Result.SceneChange?.NpcAuthority == npc, "Personal bag capacity/authority failed.");
        _ = InventoryStore.PlanAssetRelocations(1, bank, expanded);
        var item = expanded.Items.Single();
        var held = expanded with { Items = expanded.Items.Append(new(2, 1, personalChild.Id, 0, bag.Id, 1)).ToArray() };
        try
        {
            Move(held, new(5, 4, 1), new(4, ushort.MaxValue, ushort.MaxValue));
            throw new InvalidOperationException("Occupied personal bag was removed.");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.BagNotEmpty) { }
        var returned = Move(expanded, new(5, 4, 1), new(4, ushort.MaxValue, ushort.MaxValue)).Mutation.Inventory;
        Require(returned.Items.Single().InstanceId == item.InstanceId && returned.Containers.All(c => c.Id != personalChild.Id),
            "Empty personal bag removal lost identity or retained capacity.");
        _ = InventoryStore.PlanAssetRelocations(1, expanded, returned);
        var compatible = Move(expanded, new(5, 4, 1), new(4, 0, ushort.MaxValue)).Mutation.Inventory;
        Require(compatible.Items.SequenceEqual(returned.Items) && compatible.Containers.SequenceEqual(returned.Containers),
            "Native FFFF automatic group and explicit personal base group resolved differently.");
        var compact = AuxiliaryInventoryPackets.AppendFinalAuxiliary(new PacketWriter(1), expanded, catalog.GetItem).Build();
        // Fallback ordinary21 slots precede actual personal6 slots. Both are
        // native compact groups, not fabricated acquired bank bag instances.
        var personalHeader = 3 + 3 + 21 * 4;
        Require(compact[2] == 2 && compact[personalHeader] == 4 && BitConverter.ToUInt16(compact, personalHeader + 1) == 6
            && BitConverter.ToUInt32(compact, personalHeader + 3 + 4) == bag.Id, "Personal bag re-entry compact group4 is absent.");
        var bankFrame = BankPackets.State(expanded, catalog.GetItem);
        Require(bankFrame[13] == 6 && BitConverter.ToUInt16(bankFrame, 14) == 40, "Personal base/child native caches differ.");
        Console.WriteLine("PASS personal group4 bag installation, NPC authority, actual capacity, Archive relocation topology, occupied removal rejection, empty removal and re-entry encoding.");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
