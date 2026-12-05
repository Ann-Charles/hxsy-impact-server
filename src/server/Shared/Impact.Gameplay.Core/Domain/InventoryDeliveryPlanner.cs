namespace Impact.Server.Domain;

public sealed record InventoryDeliveryChange(InventoryItem? Before, InventoryItem After);
public sealed record InventoryDeliveryPlan(InventorySnapshot After, IReadOnlyList<InventoryDeliveryChange> Changes);

// One pure bag algorithm for transaction-owned and online memory-owned assets.
// No mutation or instance allocation happens until the whole capacity check succeeds.
public static class InventoryDeliveryPlanner
{
    public static InventoryDeliveryPlan Plan(InventorySnapshot snapshot, ItemDefinition definition,
        int quantity, InventoryItem prototype, Func<uint, ItemDefinition?> resolve, Func<long>? allocate = null,
        long? nowUtcMs = null)
    {
        var bags = BagExpansionInventory.Bags(snapshot, resolve);
        if (!bags.Any(c => c.GroupId == 0)) throw new InventoryOperationException(InventoryError.UnknownContainer);
        var bagOrder = bags.Select((bag, index) => (bag.Id, index)).ToDictionary(p => p.Id, p => p.index);
        var limit = Math.Min(ushort.MaxValue, definition.MaxStack);
        if (limit < 1 || quantity is < 1 or > ushort.MaxValue || prototype.TemplateId != definition.Id)
            throw new InventoryOperationException(InventoryError.InvalidQuantity);
        prototype = prototype with { InstanceId = 0, ContainerId = bags[0].Id, Slot = 0, Quantity = 1 };
        prototype = ItemLifetime.Acquire(prototype, definition, nowUtcMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var compatible = snapshot.Items.Where(i => bagOrder.ContainsKey(i.ContainerId) && Compatible(i, prototype, resolve))
            .OrderBy(i => bagOrder[i.ContainerId]).ThenBy(i => i.Slot).ToArray();
        var occupied = snapshot.Items.Select(i => new InventorySlot(i.ContainerId, i.Slot)).ToHashSet();
        var free = bags.SelectMany(bag => Enumerable.Range(0, bag.Capacity)
            .Select(i => new InventorySlot(bag.Id, checked((ushort)i)))).Where(i => !occupied.Contains(i)).ToArray();
        if (compatible.Sum(i => (long)Math.Max(0, limit - i.Quantity)) + (long)free.Length * limit < quantity)
            throw new InventoryOperationException(InventoryError.StackFull);
        var changes = new List<InventoryDeliveryChange>();
        var updated = snapshot.Items.ToList();
        foreach (var item in compatible)
        {
            var amount = Math.Min(quantity, Math.Max(0, limit - item.Quantity));
            if (amount == 0) continue;
            var after = item with { Quantity = item.Quantity + amount };
            changes.Add(new(item, after)); updated[updated.FindIndex(i => i.InstanceId == item.InstanceId)] = after;
            quantity -= amount;
            if (quantity == 0) break;
        }
        foreach (var slot in free)
        {
            if (quantity == 0) break;
            var amount = Math.Min(quantity, limit);
            var item = prototype with { InstanceId = allocate?.Invoke() ?? 0,
                ContainerId = slot.ContainerId, Slot = slot.Slot, Quantity = amount };
            changes.Add(new(null, item)); updated.Add(item); quantity -= amount;
        }
        return new(new(snapshot.Containers, updated.OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray()), changes);
    }

    public static bool Compatible(InventoryItem left, InventoryItem right, Func<uint, ItemDefinition?> resolve) =>
        left.TemplateId == right.TemplateId && left.BindFlags == right.BindFlags && left.Field58 == right.Field58
        && left.Durability == right.Durability && left.StrengthLevel == right.StrengthLevel
        && left.StrengthPotential == right.StrengthPotential && left.StrengthMultiplier == right.StrengthMultiplier
        && (left.EffectiveQualityCode(resolve(left.TemplateId) ?? throw new InvalidDataException("Missing item definition.")) ?? 0)
            == (right.EffectiveQualityCode(resolve(right.TemplateId) ?? throw new InvalidDataException("Missing item definition.")) ?? 0)
        && left.AttributeQuality == right.AttributeQuality && left.QualityCombos == right.QualityCombos
        && left.Enchantments == right.Enchantments && left.ExpiresUtcSeconds == right.ExpiresUtcSeconds;
}
