namespace Impact.Server.Domain;

public static class ItemDurability
{
    // Impact .58 140481F40 reads C_Item+628 (original column54), with zero -> 1.
    // For durability items, DataItem+58 is the maximum; +56 is current wear.
    public static ushort InitialMaximum(ItemDefinition definition) =>
        definition.InitialDurability == 0 ? (ushort)1 : definition.InitialDurability;

    public static void ValidateWire(InventoryItem item, ItemDefinition definition)
    {
        // MigrationDone 14040EFEB performs signed current*100/maximum with no zero guard.
        if (definition.WireUsesDurability && item.Durability > 0
            && (item.Durability > short.MaxValue || item.Field58 == 0 || item.Field58 > short.MaxValue
                || item.Durability > item.Field58))
            throw new InvalidDataException("A worn item requires a positive signed maximum durability at least equal to its current durability.");
    }
}
