using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

// Impact 18.0.1.63, SHA256 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2.
// S11230 reader141180A30 -> bridge140431770 -> inventory1404C1F30.
public static class BankPackets
{
    public const ushort StateMessage = 11230;
    public const ushort OpenMessage = 52368;
    public const ushort SlotMessage = 14422;
    public const ushort AccountGroupMessage = 53325;
    public const ushort AccountAttachmentsMessage = 55588;

    // .63 reader141186A10; native account map+112 (kind12).
    public static byte[][] AccountState(AccountBankSnapshot state, Func<uint, ItemDefinition?> resolve, InventorySnapshot? previous = null)
    {
        AccountBankInventory.Validate(state.Inventory, resolve);
        var frames = new List<byte[]>();
        // Native1404BB520(kind13, slot) tests child emptiness even when no bag
        // is installed. Declare a zero-capacity cache for these UI attachment
        // slots; this grants no storage address and creates no durable bag.
        for (byte group = 1; group <= 45; group++)
            if (group % 10 is >= 1 and <= 5 && !state.Inventory.Containers.Any(c => c.Kind == InventoryContainerKind.AccountBank && c.GroupId == group))
                frames.Add(new PacketWriter(AccountGroupMessage).Byte(group).U16(0).U16(0).Build());
        foreach (var c in state.Inventory.Containers.Where(c => c.Kind == InventoryContainerKind.AccountBank).OrderBy(c => c.GroupId))
        {
            var items = state.Inventory.Items.Where(i => i.ContainerId == c.Id).OrderBy(i => i.Slot).ToArray();
            var bitmap = new byte[(c.Capacity + 7) / 8];
            foreach (var i in items) bitmap[i.Slot / 8] |= (byte)(0x80 >> (i.Slot % 8));
            var p = new PacketWriter(AccountGroupMessage).Byte(checked((byte)c.GroupId)).U16(c.Capacity)
                .U16(checked((ushort)bitmap.Length)).Raw(bitmap);
            foreach (var i in items) InventoryPackets.WriteItem(p, i, resolve);
            frames.Add(p.Build());
        }
        // .63 reader141186C50 ->1404BFC10 installs kind13/map+128.
        var attachment = state.Inventory.Containers.Single(c => c.Kind == InventoryContainerKind.AccountBankExpansion);
        var bags = state.Inventory.Items.Where(i => i.ContainerId == attachment.Id).ToDictionary(i => i.Slot);
        var slots = new PacketWriter(AccountAttachmentsMessage).Byte(1).Byte(0).U16(attachment.Capacity);
        for (ushort slot = 0; slot < attachment.Capacity; slot++)
        {
            if (!bags.TryGetValue(slot, out var i)) { slots.U32(0); continue; }
            slots.U32(i.TemplateId).String(string.Empty).U16(BagExpansionInventory.Capacity(i, resolve)).Byte(i.BindFlags);
        }
        frames.Add(slots.Build()); return frames.ToArray();
    }

    public static byte[] State(InventorySnapshot snapshot, Func<uint, ItemDefinition?> resolve)
    {
        CharacterBankInventory.Validate(snapshot, resolve);
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bank).ToList();
        // Native empty-bag qualification must find a child cache before the
        // first installation. These capacity0 entries are never asset slots.
        for (ushort group = 1; group < CharacterBankInventory.AttachmentCapacity; group++)
            if (groups.All(c => c.GroupId != group)) groups.Add(new(0, 0, InventoryContainerKind.Bank, group));
        var packet = new PacketWriter(StateMessage).U16(0).U16(7).Raw(new byte[7]).Byte(checked((byte)groups.Count));
        foreach (var group in groups.OrderBy(c => c.GroupId))
        {
            if (group.GroupId > sbyte.MaxValue)
                throw new InvalidDataException("Bank requires a positive capacity and nonnegative native byte group.");
            var items = snapshot.Items.Where(i => group.Capacity > 0 && i.ContainerId == group.Id).OrderBy(i => i.Slot).ToArray();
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
        if (address.Kind is not (4 or 12)) throw new InvalidDataException("Bank address required.");
        var packet = new PacketWriter(SlotMessage).U16(address.Kind == 12 ? (ushort)1 : (ushort)0).U16(address.Group).U16(address.Slot);
        InventoryPackets.WriteItem(packet, item, resolve);
        return packet.Build();
    }
}
