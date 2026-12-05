namespace Impact.Server.Domain;

// Source and Target are authoritative addresses after any supported automatic equipment resolution.
public sealed record InventoryMoveResult(InventorySnapshot Snapshot, InventorySlot Source, InventorySlot Target)
{
    public InventorySnapshot? Before { get; init; }
    public PlayerWeaponResourceReceipt? EquipmentReceipt { get; init; }
}
