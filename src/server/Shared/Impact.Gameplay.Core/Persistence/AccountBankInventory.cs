using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

// Account authority is separate from a role's frozen inventory. CharacterId=0
// inside this account-owned image; only the pure combined planner borrows the
// active role identity, and only a committed withdrawal changes durable owner.
public sealed record AccountBankSnapshot(long Version, InventorySnapshot Inventory);
public sealed record AccountBankPrepared(AccountBankSnapshot BeforeAccount, InventorySnapshot Before,
    InventorySnapshot After, InventorySnapshot AfterAccount, InventoryMoveRequest Reply);
public sealed record AccountBankCommit(InventorySnapshot Before, InventorySnapshot After,
    AccountBankSnapshot Account, InventoryMoveRequest Reply);

public static class AccountBankInventory
{
    // Explicit local capacities, no purchased bags are fabricated. Current
    // tab types1..6 address shared/gem/costume/production/special/temporary.
    public static AccountBankSnapshot Empty() => new(0, new(
        new ushort[] { 0, 10, 20, 30, 40, 50 }.Select(g => new InventoryContainer(
            (ushort)(60000 + g), g == 50 ? (ushort)120 : (ushort)40, InventoryContainerKind.AccountBank, g))
            .Append(new(60100, 46, InventoryContainerKind.AccountBankExpansion)).ToArray(), []));

    public static void Validate(InventorySnapshot image, Func<uint, ItemDefinition?>? resolve = null)
    {
        if (image.Containers.Count > 32 || image.Containers.Select(c => c.Id).Distinct().Count() != image.Containers.Count
            || image.Containers.Select(c => (c.Kind, c.GroupId)).Distinct().Count() != image.Containers.Count
            || image.Containers.Any(c => c.Capacity is 0 or > 4096 || c.Kind is not
                (InventoryContainerKind.AccountBank or InventoryContainerKind.AccountBankExpansion)))
            throw new InvalidDataException("Invalid account bank container domain.");
        var attachment = image.Containers.Single(c => c.Kind == InventoryContainerKind.AccountBankExpansion);
        if (attachment.GroupId != 0 || attachment.Capacity != 46)
            throw new InvalidDataException("Account bank attachment domain differs.");
        var addresses = new HashSet<InventorySlot>(); var identities = new HashSet<long>();
        foreach (var item in image.Items)
        {
            var c = image.Containers.SingleOrDefault(c => c.Id == item.ContainerId);
            if (c is null || item.CharacterId != 0 || item.InstanceId <= 0 || item.Quantity is <= 0 or > ushort.MaxValue
                || item.Slot >= c.Capacity || !addresses.Add(new(c.Id, item.Slot)) || !identities.Add(item.InstanceId))
                throw new InvalidDataException("Invalid account bank item ownership/address.");
            if (c.Kind == InventoryContainerKind.AccountBank && resolve is not null)
                RequireCategory(c.GroupId, resolve(item.TemplateId) ?? throw new InvalidDataException("Missing account bank item definition."));
            if (c.Kind != InventoryContainerKind.AccountBankExpansion) continue;
            if (item.Slot % 10 is < 1 or > 5 || item.Slot > 45 || item.Quantity != 1 || item.ExpiresUtcSeconds != 0)
                throw new InvalidDataException("Invalid account bank expansion slot.");
            var child = image.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.AccountBank && c.GroupId == item.Slot);
            if (child is null || resolve is not null && child.Capacity != BagExpansionInventory.Capacity(item, resolve))
                throw new InvalidDataException("Account expansion lost its actual child capacity.");
        }
        foreach (var c in image.Containers.Where(c => c.Kind == InventoryContainerKind.AccountBank))
            if (c.GroupId % 10 == 0 ? c.GroupId > 50 : c.GroupId > 45 || c.GroupId % 10 > 5
                || !image.Items.Any(i => i.ContainerId == attachment.Id && i.Slot == c.GroupId))
                throw new InvalidDataException("Account bank group has no declared base or bag owner.");
        if (new ushort[] { 0, 10, 20, 30, 40, 50 }.Any(g => !image.Containers.Any(c => c.Kind == InventoryContainerKind.AccountBank && c.GroupId == g)))
            throw new InvalidDataException("Account bank base group is absent.");
    }

    public static AccountBankPrepared Plan(InventoryStore store, CharacterAssetMutationContext context,
        long character, AccountBankSnapshot account, InventoryMoveRequest request, int quantity = 0)
    {
        Validate(account.Inventory, store.GetDefinition);
        var before = context.State.Inventory;
        // Native right-click sends attachment -> this page's base group with
        // slotFFFF. Interpret that precise gesture as unequip to the role bag,
        // including typed banks which cannot themselves store a type56 bag.
        if (request.Source.Kind == 13 && request.Target.Kind == 12 && request.Target.Slot == ushort.MaxValue
            && request.Source.Slot <= 45 && request.Source.Slot % 10 is >= 1 and <= 5
            && request.Target.Group == request.Source.Slot / 10 * 10)
            request = request with { Target = new(0, ushort.MaxValue, ushort.MaxValue) };
        if (request.Source.Kind is not (0 or 12 or 13) || request.Target.Kind is not (0 or 12 or 13)
            || request.Source.Kind == 0 && request.Target.Kind == 0)
            throw new InventoryOperationException(InventoryError.InvalidSlot);
        var occupied = before.Containers.Select(c => c.Id).ToHashSet();
        var mapping = new Dictionary<ushort, ushort>();
        foreach (var c in account.Inventory.Containers)
        {
            var id = Enumerable.Range(0, ushort.MaxValue).Select(i => (ushort)i).First(i => !occupied.Contains(i));
            occupied.Add(id); mapping.Add(c.Id, id);
        }
        var combined = new InventorySnapshot(before.Containers.Concat(account.Inventory.Containers.Select(c => c with { Id = mapping[c.Id] })).ToArray(),
            before.Items.Concat(account.Inventory.Items.Select(i => i with { CharacterId = character, ContainerId = mapping[i.ContainerId] })).ToArray());
        var state = context with { State = context.State with { Inventory = combined } };
        // .63 kind13 lookup1404B65C0 ignores its group argument and always
        // selects cache group0. The native UI sends group13, not group0.
        InventorySlot Address(InventoryAddress a) => new(combined.Containers.SingleOrDefault(c => (ushort)c.Kind == a.Kind
            && c.GroupId == (a.Kind == 13 && a.Group is 0 or 13 ? 0 : a.Group))?.Id
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer), a.Slot);
        // Current1404AFC30 rejects the same complete static flag family,
        // irrespective of which role or item template performs the deposit.
        void Qualify(InventorySlot slot)
        {
            var item = combined.Items.SingleOrDefault(i => i.ContainerId == slot.ContainerId && i.Slot == slot.Slot);
            if (item is null) return;
            var definition = store.GetDefinition(item.TemplateId)
                ?? throw new InventoryOperationException(InventoryError.InvalidSlot, "Account storage item definition is unavailable.");
            if ((definition.StaticFlags & 0x40000010UL) != 0)
                throw new InventoryOperationException(InventoryError.AccountStorageForbidden,
                    $"template={item.TemplateId}; flags=0x{definition.StaticFlags:X}");
        }
        if (request.Target.Kind is 12 or 13) Qualify(Address(request.Source));
        if (request.Source.Kind is 12 or 13 && request.Target.Slot != ushort.MaxValue) Qualify(Address(request.Target));
        InventoryMoveResult moved;
        if (request.Source.Kind == 13 || request.Target.Kind == 13)
        {
            if (quantity != 0 || request.Source.Kind == 13 && request.Source.Slot % 10 is < 1 or > 5
                || request.Target.Kind == 13 && request.Target.Slot % 10 is < 1 or > 5)
                throw new InventoryOperationException(InventoryError.InvalidSlot);
            moved = BagExpansionInventory.Move(combined, character, Address(request.Source),
                request.Target.Kind == 0 && request.Target.Slot == ushort.MaxValue ? default : Address(request.Target),
                request.Target.Kind == 0 && request.Target.Slot == ushort.MaxValue, 0, store.GetDefinition,
                InventoryContainerKind.AccountBank, InventoryContainerKind.AccountBankExpansion);
        }
        else if (request.Target.Slot == ushort.MaxValue)
            moved = store.PlanAutomaticStorageMove(state, character, Address(request.Source), (InventoryContainerKind)request.Target.Kind,
                request.Target.Group == ushort.MaxValue ? null : request.Target.Group);
        else moved = store.PlanMove(state, character, Address(request.Source), Address(request.Target), quantity);
        var roleIds = before.Containers.Select(c => c.Id).ToHashSet();
        var inverse = mapping.ToDictionary(p => p.Value, p => p.Key);
        // New child groups allocated by the common bag planner receive a stable
        // account-local container ID independent of this role's internal IDs.
        var accountIds = account.Inventory.Containers.Select(c => c.Id).ToHashSet();
        foreach (var c in moved.Snapshot.Containers.Where(c => !roleIds.Contains(c.Id) && !inverse.ContainsKey(c.Id)))
        {
            var id = Enumerable.Range(60000, 1000).Select(i => (ushort)i).First(i => !accountIds.Contains(i));
            accountIds.Add(id); inverse[c.Id] = id;
        }
        var after = new InventorySnapshot(before.Containers, moved.Snapshot.Items.Where(i => roleIds.Contains(i.ContainerId)).ToArray());
        var bank = new InventorySnapshot(moved.Snapshot.Containers.Where(c => !roleIds.Contains(c.Id)).Select(c => c with { Id = inverse[c.Id] }).ToArray(),
            moved.Snapshot.Items.Where(i => !roleIds.Contains(i.ContainerId)).Select(i => i with { CharacterId = 0, ContainerId = inverse[i.ContainerId] }).ToArray());
        Validate(bank, store.GetDefinition);
        var destination = moved.Snapshot.Containers.Single(c => c.Id == moved.Target.ContainerId);
        return new(account, before, after, bank, request with { Target = new((ushort)destination.Kind,
            destination.Kind == InventoryContainerKind.AccountBankExpansion ? (ushort)13 : destination.GroupId, moved.Target.Slot) });
    }

    public static AccountBankPrepared Organize(InventoryStore store, CharacterAssetMutationContext context,
        AccountBankSnapshot account, BankOrganizeRequest request)
    {
        if (request.Kind != 12) throw new InventoryOperationException(InventoryError.UnknownContainer);
        Validate(account.Inventory, store.GetDefinition);
        var plan = InventoryOrganizationPlanner.PlanBank(account.Inventory, request.Kind, request.Group, store.GetDefinition);
        return new(account, context.State.Inventory, context.State.Inventory, plan.After,
            new(new(12, request.Group, 0), new(12, request.Group, 0)));
    }

    // Current C_Item type59 is the secret-stone family; the existing item
    // catalog qualifies costume31..36 as EquipmentGroup1. Other account pages
    // retain ordinary storage eligibility until a narrower family is mapped.
    private static void RequireCategory(ushort group, ItemDefinition definition)
    {
        if (group is >= 10 and <= 15 && definition.ItemType != 59
            || group is >= 20 and <= 25 && definition.ItemType is not (>= 31 and <= 36))
            throw new InventoryOperationException(InventoryError.StorageCategoryMismatch,
                $"group={group}; template={definition.Id}; type={definition.ItemType}");
    }
}
