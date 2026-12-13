using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class AccountBankRepairTests
{
    internal static void Run()
    {
        var resources = ClientResourceIdentity.OpenData(Directory.GetCurrentDirectory());
        var catalog = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var rows = resources.GetAll("C_Item.ini").Where(r => r.ClientId is not null && r.Fields.Length == 69
            && uint.TryParse(r.Fields[8], out _)).ToArray();
        var stack = rows.Where(r => ushort.TryParse(r.Fields[27], out var count) && count >= 12)
            .Select(r => catalog.GetItem(r.ClientId!.Value)!).First(d => d.MaxStack >= 12 && (d.StaticFlags & 0x40000010UL) == 0);
        var bag = rows.Where(r => r.Fields[8] == "56" && r.Fields[9] == "13")
            .Select(r => catalog.GetItem(r.ClientId!.Value)!).First(d => d.BagExpansionCapacity > 0 && (d.StaticFlags & 0x40000010UL) == 0);
        var store = new InventoryStore("work/tmp/unused-account-bank-repair.db", catalog.GetItem);
        long identity = 1000;
        CharacterAssetMutationContext Context(InventorySnapshot inventory, long character = 1) => new(
            new(inventory, CharacterInitialProfile.Create(16384), 1, 0, 0), () => ++identity,
            () => throw new InvalidOperationException(), _ => false, _ => false);
        var role = new InventorySnapshot([new(0, 10)], [new(1, 1, 0, 0, stack.Id, 12), new(2, 1, 0, 1, bag.Id, 1)]);
        var empty = AccountBankInventory.Empty();
        var deposit = AccountBankInventory.Plan(store, Context(role), 1, empty, new(new(0, 0, 0), new(12, 0, 0)));
        Require(deposit.After.Items.All(i => i.InstanceId != 1) && deposit.AfterAccount.Items.Single().CharacterId == 0,
            "Deposit retained a second role copy or assigned shared ownership to the depositor.");
        var shared = new AccountBankSnapshot(1, deposit.AfterAccount);
        var role2 = new InventorySnapshot([new(0, 10)], []);
        var withdrawal = AccountBankInventory.Plan(store, Context(role2, 2), 2, shared, new(new(12, 0, 0), new(0, ushort.MaxValue, ushort.MaxValue)));
        Require(withdrawal.After.Items.Single() is { InstanceId: 1, CharacterId: 2, Quantity: 12 }
            && withdrawal.AfterAccount.Items.Count == 0, "Another owned role did not withdraw the exact shared instance.");
        var split = AccountBankInventory.Plan(store, Context(role), 1, empty, new(new(0, 0, 0), new(12, 0, 1)), 4);
        Require(split.After.Items.Single(i => i.InstanceId == 1).Quantity == 8
            && split.AfterAccount.Items.Single() is { Quantity: 4 } && split.AfterAccount.Items.Single().InstanceId > 1000,
            "Split did not preserve quantities and reserve an independent real identity.");
        foreach (var group in new ushort[] { 10, 20 })
        {
            if (group == 10 && stack.ItemType == 59 || group == 20 && stack.ItemType is >= 31 and <= 36) continue;
            try
            {
                AccountBankInventory.Plan(store, Context(role), 1, empty, new(new(0, 0, 0), new(12, group, 0)));
                throw new InvalidOperationException("Wrong item family entered a typed bank page.");
            }
            catch (InventoryOperationException error) when (error.Error == InventoryError.StorageCategoryMismatch) { }
        }
        var storageRows = rows.Concat(resources.GetAll("C_ItemMall.ini").Where(r => r.ClientId is not null && r.Fields.Length == 69)).ToArray();
        foreach (var page in new[] { (Group: (ushort)10, Types: new[] { "59" }), (Group: (ushort)20, Types: new[] { "31", "32", "33", "34", "35", "36" }) })
        {
            var definition = storageRows.Where(r => page.Types.Contains(r.Fields[8]))
                .Select(r => catalog.GetItem(r.ClientId!.Value)!).First(d => (d.StaticFlags & 0x40000010UL) == 0);
            var source = new InventorySnapshot([new(0, 10)], [new(20, 1, 0, 0, definition.Id, 1)]);
            var accepted = AccountBankInventory.Plan(store, Context(source), 1, empty, new(new(0, 0, 0), new(12, page.Group, 0)));
            Require(accepted.AfterAccount.Items.Single().TemplateId == definition.Id && accepted.After.Items.Count == 0,
                "An eligible current secret-stone/costume family could not enter its matching account bank page.");
        }
        var prohibited = storageRows.Where(r => r.Fields[8] is "32" or "34")
            .Select(r => catalog.GetItem(r.ClientId!.Value)!).First(d => (d.StaticFlags & 0x40000010UL) != 0);
        try
        {
            var source = new InventorySnapshot([new(0, 10)], [new(21, 1, 0, 0, prohibited.Id, 1)]);
            AccountBankInventory.Plan(store, Context(source), 1, empty, new(new(0, 0, 0), new(12, 20, 0)));
            throw new InvalidOperationException("A prohibited costume entered account storage.");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.AccountStorageForbidden) { }
        var expanded = AccountBankInventory.Plan(store, Context(role), 1, empty, new(new(0, 0, 1), new(13, 0, 1)));
        var child = expanded.AfterAccount.Containers.Single(c => c.Kind == InventoryContainerKind.AccountBank && c.GroupId == 1);
        Require(child.Capacity == bag.BagExpansionCapacity && expanded.AfterAccount.Items.Single().Quantity == 1,
            "Account bag installation did not use its current resource capacity.");
        var held = expanded.AfterAccount with { Items = expanded.AfterAccount.Items.Append(new(3, 0, child.Id, 0, stack.Id, 1)).ToArray() };
        try
        {
            AccountBankInventory.Plan(store, Context(expanded.After), 1, new(2, held), new(new(13, 0, 1), new(0, ushort.MaxValue, ushort.MaxValue)));
            throw new InvalidOperationException("Occupied account bag was removed.");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.BagNotEmpty) { }
        var removed = AccountBankInventory.Plan(store, Context(expanded.After), 1, new(2, expanded.AfterAccount),
            new(new(13, 0, 1), new(0, ushort.MaxValue, ushort.MaxValue)));
        Require(removed.AfterAccount.Containers.All(c => c.Kind != InventoryContainerKind.AccountBank || c.GroupId != 1)
            && removed.After.Items.Any(i => i.InstanceId == 2), "Empty bank bag did not return with its original identity.");
        var packets = BankPackets.AccountState(new(3, expanded.AfterAccount), catalog.GetItem);
        var baseFrame = packets.Single(p => BitConverter.ToUInt16(p) == BankPackets.AccountGroupMessage && p[2] == 0);
        var childFrame = packets.Single(p => BitConverter.ToUInt16(p) == BankPackets.AccountGroupMessage && p[2] == 1);
        Require(BitConverter.ToUInt16(baseFrame, 3) == 40 && BitConverter.ToUInt16(childFrame, 3) == bag.BagExpansionCapacity,
            "Account snapshot did not encode actual base/child capacities.");
        Require(packets.Any(p => BitConverter.ToUInt16(p) == BankPackets.AccountGroupMessage && p[2] == 2
            && BitConverter.ToUInt16(p, 3) == 0), "Uninstalled native bag child lacks its empty UI cache.");
        Require(BitConverter.ToUInt16(packets[^1]) == BankPackets.AccountAttachmentsMessage && packets[^1][2] == 1
            && BitConverter.ToUInt16(packets[^1], 4) == 46, "Account attachment snapshot differs from current native reader.");
        Require(BitConverter.ToUInt16(BankPackets.Slot(new(12, 10, 0), null, catalog.GetItem), 2) == 1,
            "Account slot update wrote the personal bank cache.");
        Console.WriteLine("PASS account bank cross-role ownership, native pages, split quantities, bag capacity/empty removal and occupied-bag rejection.");
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
