using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact 18.0.1.63, SHA256 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2.
// S11230 reader141180A30 -> bridge140431770 -> inventory1404C1F30.
public static class BankPackets
{
    public const ushort StateMessage = 11230;
    public const ushort OpenMessage = 52368;
    public const ushort SlotMessage = 14422;

    public static byte[] State(InventorySnapshot snapshot, Func<uint, ItemDefinition?> resolve)
    {
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bank).OrderBy(c => c.GroupId).ToArray();
        var packet = new PacketWriter(StateMessage).U16(0).U16(7).Raw(new byte[7]).Byte(checked((byte)groups.Length));
        foreach (var group in groups)
        {
            if (group.Capacity == 0 || group.GroupId > sbyte.MaxValue)
                throw new InvalidDataException("Bank requires a positive capacity and nonnegative native byte group.");
            var items = snapshot.Items.Where(i => i.ContainerId == group.Id).OrderBy(i => i.Slot).ToArray();
            var bitmap = new byte[(group.Capacity + 7) / 8];
            foreach (var item in items)
            {
                if (item.Slot >= group.Capacity) throw new InvalidDataException("Bank item exceeds its capacity.");
                bitmap[item.Slot / 8] |= (byte)(0x80 >> (item.Slot % 8));
            }
            packet.U16(group.Capacity).Byte((byte)group.GroupId).U16(checked((ushort)bitmap.Length)).Raw(bitmap);
            foreach (var item in items) InventoryPackets.WriteItem(packet, item, resolve);
        }
        return packet.Build();
    }

    // Reader1403802A4 installs the actual NPC actor; bridge1404310D0 requires state first.
    public static byte[] Open(uint actor) => new PacketWriter(OpenMessage).U32(actor).Build();

    // Reader14114AD80: first u16 == 1 selects account bank, zero selects character bank.
    public static byte[] Slot(InventoryAddress address, InventoryItem? item, Func<uint, ItemDefinition?> resolve)
    {
        if (address.Kind != (ushort)InventoryContainerKind.Bank) throw new InvalidDataException("Character bank address required.");
        var packet = new PacketWriter(SlotMessage).U16(0).U16(address.Group).U16(address.Slot);
        InventoryPackets.WriteItem(packet, item, resolve);
        return packet.Build();
    }
}
