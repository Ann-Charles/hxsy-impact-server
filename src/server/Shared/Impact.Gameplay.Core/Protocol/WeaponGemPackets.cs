using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact58 actual final secondary tables1414C04E8/1414C0550. The adjacent
// primary tables have shared getters for different messages; do not use them.
public static class WeaponGemPackets
{
    public const ushort EquipRequest = 58458; // Zone385, group/slot/gem-slot signed16
    public const ushort UnequipRequest = 54599; // Zone386, gem-slot signed16
    public const ushort StateMessage = 7263; // Zone963, reader1411438D0
    public static bool Handles(ushort message) => message is EquipRequest or UnequipRequest;
    public static (ushort Group, ushort Slot, ushort GemSlot) ReadEquip(PacketReader reader)
    {
        var group = reader.U16(); var slot = reader.U16(); var target = reader.U16(); reader.End();
        if (group > short.MaxValue || slot > short.MaxValue || target > short.MaxValue)
            throw new InvalidDataException("weapon-gem-equip-address-invalid");
        return (group, slot, target);
    }
    public static ushort ReadUnequip(PacketReader reader)
    {
        var slot = reader.U16(); reader.End();
        if (slot > short.MaxValue) throw new InvalidDataException("weapon-gem-unequip-address-invalid");
        return slot;
    }
    public static byte[] State(uint actor, InventorySnapshot inventory, ushort capacity)
    {
        if (actor == 0 || capacity == 0 || capacity > short.MaxValue)
            throw new InvalidDataException("weapon-gem-state-identity-invalid");
        var container = inventory.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.WeaponGem);
        if (container is not null && container.Capacity != capacity)
            throw new InvalidDataException("weapon-gem-state-capacity-changed");
        var entries = inventory.Items.Where(i => container is not null && i.ContainerId == container.Id).ToDictionary(i => i.Slot);
        if (entries.Keys.Any(slot => slot >= capacity)) throw new InvalidDataException("weapon-gem-state-slot-invalid");
        var packet = new PacketWriter(StateMessage).U32(actor).U16(capacity);
        for (ushort slot = 0; slot < capacity; slot++) packet.U16(slot);
        // Seven separately counted vectors, not interleaved slot records.
        void Values(Func<InventoryItem, uint> value)
        {
            packet.U16(capacity);
            for (ushort slot = 0; slot < capacity; slot++)
                packet.U32(entries.TryGetValue(slot, out var item) ? value(item) : 0);
        }
        Values(i => i.TemplateId);
        Values(i => i.QualityCombos?.Slot0.ReferenceId ?? 0);
        Values(i => i.QualityCombos?.Slot1.ReferenceId ?? 0);
        Values(i => i.QualityCombos?.Slot2.ReferenceId ?? 0);
        Values(i => i.QualityCombos?.Slot3.ReferenceId ?? 0);
        Values(i => i.StrengthLevel);
        return packet.Build();
    }
}
