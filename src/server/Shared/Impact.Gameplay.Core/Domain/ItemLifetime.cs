namespace Impact.Server.Domain;

// Current .58 template reader1411E6826 and DataItem reader14031F470.
// Activation candidate: V15 CCloneItem::SetDueDate A87B30, PutIntoContainer
// 4AF580/4AFD9A (4..6), DoUseItemAfterCheck48A607 (1..3).
public static class ItemLifetime
{
    public static bool IsTimed(ItemDefinition definition) => definition.LifetimeUnit != 0 || definition.LifetimeValue != 0;

    // This increment admits acquisition-timed stackable consumables. First-use
    // equipment/reusable timers retain an explicit producer gap.
    public static bool SupportsAcquisition(ItemDefinition definition) =>
        definition.LifetimeUnit is >= 4 and <= 6 && definition.LifetimeValue > 0
        && definition.ItemType == 57 && !definition.WireUsesDurability && definition.EquipmentSlot is null;

    public static uint DurationSeconds(ushort unit, uint value)
    {
        var multiplier = unit switch { 1 or 4 => 60u, 2 or 5 => 3600u, 3 or 6 => 86400u, _ => 0u };
        if (multiplier == 0 || value == 0) throw new InvalidDataException("item-lifetime-unit-or-value-unmapped");
        return checked(multiplier * value);
    }

    public static void RequireCreation(ItemDefinition definition)
    {
        if (IsTimed(definition) && !SupportsAcquisition(definition))
            throw new InvalidDataException($"item={definition.Id}:item-lifetime-activation-producer-unavailable");
        if (IsTimed(definition)) _ = DurationSeconds(definition.LifetimeUnit, definition.LifetimeValue);
    }

    public static InventoryItem Acquire(InventoryItem item, ItemDefinition definition, long nowUtcMs)
    {
        if (item.TemplateId != definition.Id || nowUtcMs < 0) throw new InvalidDataException("item-lifetime-source-invalid");
        RequireCreation(definition);
        if (!IsTimed(definition) || item.ExpiresUtcSeconds != 0) return item;
        var expiry = checked((uint)(nowUtcMs / 1000 + DurationSeconds(definition.LifetimeUnit, definition.LifetimeValue)));
        // The current native getter reserves1..10000 for an unactivated day count.
        if (expiry <= 10000) throw new InvalidDataException("item-lifetime-clock-outside-native-deadline-domain");
        return item with { ExpiresUtcSeconds = expiry };
    }

    public static string? UseIssue(InventoryItem item, ItemDefinition definition, long nowUtcMs)
    {
        if (nowUtcMs < 0 || item.TemplateId != definition.Id) return "item-lifetime-source-invalid";
        if (item.ExpiresUtcSeconds is > 0 and <= 10000) return "item-lifetime-invalid-absolute-deadline";
        if (item.ExpiresUtcSeconds != 0 && item.ExpiresUtcSeconds <= nowUtcMs / 1000) return "item-instance-expired";
        if (!IsTimed(definition)) return null;
        if (!SupportsAcquisition(definition)) return "item-lifetime-activation-producer-unavailable";
        // Older development grants did not record acquisition time. Never give
        // them a fresh seven days at use/login or infer it from current time.
        return item.ExpiresUtcSeconds == 0 ? "item-lifetime-acquisition-deadline-missing" : null;
    }

    public static InventorySnapshot RemoveExpiredBags(InventorySnapshot snapshot, long nowUtcMs)
    {
        if (nowUtcMs < 0) throw new ArgumentOutOfRangeException(nameof(nowUtcMs));
        var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).Select(c => c.Id).ToHashSet();
        var retained = snapshot.Items.Where(i => !bags.Contains(i.ContainerId) || i.ExpiresUtcSeconds == 0
            || i.ExpiresUtcSeconds > nowUtcMs / 1000).ToArray();
        return retained.Length == snapshot.Items.Count ? snapshot : new(snapshot.Containers, retained);
    }
}
