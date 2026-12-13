namespace Impact.Server.Domain;

public enum InventoryContainerKind { Bag, Equipment, WeaponGem, Bank = 4, BagExpansion = 5, AccountBank = 12, AccountBankExpansion = 13 }

public sealed record InventoryContainer(ushort Id, ushort Capacity, InventoryContainerKind Kind = InventoryContainerKind.Bag,
    ushort GroupId = 0);

public static class InventoryEquipmentScope
{
    public const ushort LockedEquipmentGroup = 7;

    public static bool IsCombatEquipmentPage(ushort groupId) => groupId is 0 or 4 or 5;

    public static bool IsCombatEquipmentGroup(ushort groupId) => groupId is 0 or 4 or 5 or LockedEquipmentGroup;

    // Main equipment (active page + locked slots), costume equipment and the independent jade container
    // form one complete combat attribute/instance-validation scope.
    public static bool ContributesAttributes(InventoryContainer container) => ContributesAttributes(container, 0);

    public static bool ContributesAttributes(InventoryContainer container, ushort activeCombatGroup) =>
        container.Kind == InventoryContainerKind.Equipment
            && (container.GroupId == activeCombatGroup || container.GroupId == 1 || container.GroupId == LockedEquipmentGroup)
        || container.Kind == InventoryContainerKind.WeaponGem;
}
public readonly record struct InventorySlot(ushort ContainerId, ushort Slot);
// Impact DataItem bit27 stores these six percentage bytes in this order.
public readonly record struct ItemAttributeQuality(byte Attack, byte Critical, byte Speed,
    byte MaxHp, byte Defence, byte Dodge)
{
    public static ItemAttributeQuality Baseline => new(100, 100, 100, 100, 100, 100);
    public ulong Packed => Attack | ((ulong)Critical << 8) | ((ulong)Speed << 16) |
        ((ulong)MaxHp << 24) | ((ulong)Defence << 32) | ((ulong)Dodge << 40);
    public static ItemAttributeQuality FromPacked(ulong packed) => new((byte)packed,
        (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24),
        (byte)(packed >> 32), (byte)(packed >> 40));
}

public readonly record struct ItemQualityCombo(uint ReferenceId, byte Ratio)
{
    public long Packed => ReferenceId | ((long)Ratio << 32);
    public static ItemQualityCombo FromPacked(long packed) => new((uint)packed, (byte)(packed >> 32));
}
public readonly record struct ItemQualityCombos(ItemQualityCombo Slot0, ItemQualityCombo Slot1,
    ItemQualityCombo Slot2, ItemQualityCombo Slot3);

// Impact DataItem bits6..15: two fixed records, each u32 template + two u32/u8 combos.
public readonly record struct ItemEnchantment(uint TemplateId, ItemQualityCombo Combo0, ItemQualityCombo Combo1);
public readonly record struct ItemEnchantments(ItemEnchantment Slot0, ItemEnchantment Slot1);

public sealed record InventoryItem(long InstanceId, long CharacterId, ushort ContainerId, ushort Slot,
    uint TemplateId, int Quantity, ushort Durability = 0, byte BindFlags = 0, ushort Field58 = 0)
{
    // Field58 is maximum durability for current stack0 definitions; stackable meanings remain opaque.
    public byte StrengthLevel { get; init; }
    public ushort StrengthPotential { get; init; }
    public float StrengthMultiplier { get; init; } = 1f;
    public ushort? QualityCode { get; init; }
    public ushort? EffectiveQualityCode(ItemDefinition definition)
    {
        if (TemplateId != definition.Id)
            throw new InvalidDataException("Item quality template differs from the instance.");
        return QualityCode ?? (definition.QualityCode == 0 ? null : definition.QualityCode);
    }
    public ItemAttributeQuality? AttributeQuality { get; init; }
    public ItemQualityCombos? QualityCombos { get; init; }
    public ItemEnchantments? Enchantments { get; init; }
    // Impact DataItem optional bit5 -> DWORD+60 -> runtime+60. Absolute
    // server Unix seconds, preserved by movement/splitting and fixed saves.
    public uint ExpiresUtcSeconds { get; init; }
}
public sealed record InitialInventoryItem(ushort ContainerId, ushort Slot, uint TemplateId, int Quantity,
    byte BindFlags = 0, ushort Field58 = 0);
public sealed record InventorySnapshot(IReadOnlyList<InventoryContainer> Containers, IReadOnlyList<InventoryItem> Items);

public enum InventoryError { UnknownContainer, InvalidSlot, EmptySource, InvalidQuantity, StackFull, IncompatibleItems, EquipmentUnverified, RequirementNotMet,
    BagNotEmpty, BagShrinkOccupied, BagSelfReference, AccountStorageForbidden, StorageCategoryMismatch }
public enum EquipmentRequirementFailure { Level, Class, WeaponClass, BodyType }
public sealed class InventoryOperationException(InventoryError error, string? detail = null,
    EquipmentRequirementFailure? requirement = null)
    : Exception($"Inventory operation rejected: {error}." + (detail is null ? "" : " " + detail))
{
    public InventoryError Error { get; } = error;
    public EquipmentRequirementFailure? Requirement { get; } = requirement;
}
