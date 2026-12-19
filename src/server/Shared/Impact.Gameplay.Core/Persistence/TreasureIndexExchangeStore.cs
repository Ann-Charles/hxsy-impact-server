using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed record TreasureIndexExchangeReceipt(InventorySnapshot Before, InventorySnapshot After,
    ushort CurrencyKey, ulong BalanceAfter, ulong Spent, uint ItemId, int Quantity);

// The five-service planner freezes materials, items and balance in one Game
// proposal. The legacy transaction entry retains its character-owned PG boundary.
public sealed class TreasureIndexExchangeStore(BusinessDatabaseTarget path, InventoryStore inventory,
    ClientTreasureIndexCatalog catalog)
{
    internal CharacterAssetMutation<TreasureIndexExchangeReceipt> PlanMemory(CharacterAssetMutationContext context,
        long character, TreasureIndexExchangeRequest request, uint capabilityThreshold, bool goldenEnabled, long nowUtcMs)
    {
        var entry = catalog.Get(request.EntryId);
        if (request.Count == 0 || entry.CapabilityThreshold > capabilityThreshold
            || entry.CurrencyKey == 18 && !goldenEnabled || entry.ContextMask != 0)
            throw new InvalidDataException($"treasure-index={request.EntryId}: invalid quantity/capability/context");
        var item = inventory.GetDefinition(entry.ItemId) ?? throw new InvalidDataException("treasure-index-item-missing");
        var quantity = checked((int)((ulong)entry.OutputQuantity * request.Count));
        if (quantity > Math.Min(item.MaxStack, ushort.MaxValue) || item.MaxStack <= 1 && request.Count != 1)
            throw new InvalidDataException("treasure-index-quantity-exceeds-native-stack-limit");
        var spent = checked((ulong)entry.UnitCost * request.Count);
        var balances = context.State.Profile.ExtendedProperties.ToDictionary();
        var remaining = CharacterCurrencyStore.PreviewDebit(balances.GetValueOrDefault(entry.CurrencyKey), spent);
        var before = context.State.Inventory;
        var input = before;
        if (entry.MaterialItemId != 0)
        {
            var bags = before.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
            var consumed = InventoryConsumptionStore.PlanByTemplate(before.Items, character, entry.MaterialItemId,
                checked((int)((ulong)entry.MaterialQuantity * request.Count)), bags).ToDictionary(c => c.Before.InstanceId);
            input = new(before.Containers, before.Items.Where(i => !consumed.ContainsKey(i.InstanceId))
                .Concat(consumed.Values.Where(c => c.Remaining > 0).Select(c => c.Before with { Quantity = c.Remaining })).ToArray());
        }
        var after = InventoryDeliveryPlanner.Plan(input, item, quantity, catalog.Create(entry.ItemId, character),
            inventory.GetDefinition, context.AllocateItem, nowUtcMs).After;
        balances[entry.CurrencyKey] = remaining;
        return new(after, context.State.Profile with { ExtendedProperties = balances },
            new(before, after, entry.CurrencyKey, remaining, spent, entry.ItemId, quantity));
    }

    public TreasureIndexExchangeReceipt Exchange(long account, long character, TreasureIndexExchangeRequest request,
        uint capabilityThreshold, bool goldenEnabled)
    {
        var entry = catalog.Get(request.EntryId);
        if (request.Count == 0 || entry.CapabilityThreshold > capabilityThreshold
            || entry.CurrencyKey == 18 && !goldenEnabled)
            throw new InvalidDataException($"treasure-index={request.EntryId}: invalid quantity/capability");
        // Context enumeration and the exclusive 0x40000000 mode are not mapped.
        // Reject the category rather than accepting an arbitrary client-selected entry.
        if (entry.ContextMask != 0)
            throw new InvalidDataException($"treasure-index={request.EntryId}: context={entry.ContextMask:X8} unmapped");
        var item = inventory.GetDefinition(entry.ItemId) ?? throw new InvalidDataException("treasure-index-item-missing");
        var quantity = checked((int)((ulong)entry.OutputQuantity * request.Count));
        if (quantity > Math.Min(item.MaxStack, ushort.MaxValue) || item.MaxStack <= 1 && request.Count != 1)
            throw new InvalidDataException("treasure-index-quantity-exceeds-native-stack-limit");
        var spent = checked((ulong)entry.UnitCost * request.Count);
        // Validate source-specific creation before entering a mutating transaction.
        var prototype = catalog.Create(entry.ItemId, character);
        using var db = BusinessDatabase.OpenForCharacter(path, character);
        using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var balance = CharacterCurrencyStore.Read(db, tx, character, entry.CurrencyKey);
        _ = CharacterCurrencyStore.PreviewDebit(balance, spent);
        var before = InventoryStore.ReadSnapshot(db, tx, character);
        if (entry.MaterialItemId != 0)
        {
            var bags = before.Containers.Where(c => c.Kind == InventoryContainerKind.Bag)
                .Select(c => c.Id).ToHashSet();
            InventoryConsumptionStore.ConsumeByTemplate(db, tx, character, entry.MaterialItemId,
                checked((int)((ulong)entry.MaterialQuantity * request.Count)), bags);
        }
        var after = inventory.AddItems(db, tx, character, quantity, prototype);
        var remaining = CharacterCurrencyStore.DebitKnownBalance(db, tx, character, entry.CurrencyKey, balance, spent);
        tx.Commit();
        return new(before, after, entry.CurrencyKey, remaining, spent, entry.ItemId, quantity);
    }
}
