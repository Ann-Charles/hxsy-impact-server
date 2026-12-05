using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact 18.0.1.58, SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// Own-session initialization includes the compact ordinary bag attachment group.
// Other auxiliary request groups below retain their existing empty initialization.
public static class AuxiliaryInventoryPackets
{
    // Reader 0x14116A0C0 after ordinary bag groups: u8 group count, then each group
    // u8 group ID, u16 capacity and capacity u32 entries. Optional details occur only
    // for nonzero entries. This observed group is entirely empty; the final string follows it.
    public static PacketWriter AppendFinalAuxiliary(PacketWriter packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        packet.Byte(1).Byte(0).U16(21);
        for (var slot = 0; slot < 21; slot++)
            packet.U32(0);
        return packet;
    }

    public static PacketWriter AppendFinalAuxiliary(PacketWriter packet, InventorySnapshot snapshot,
        Func<uint, ItemDefinition?> resolve)
    {
        BagExpansionInventory.Validate(snapshot, resolve);
        var container = snapshot.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.BagExpansion);
        if (container is null) return AppendFinalAuxiliary(packet); // existing empty compatibility initialization
        packet.Byte(1).Byte(0).U16(container.Capacity);
        var installed = snapshot.Items.Where(i => i.ContainerId == container.Id).ToDictionary(i => i.Slot);
        for (ushort slot = 0; slot < container.Capacity; slot++)
        {
            if (!installed.TryGetValue(slot, out var item)) { packet.U32(0); continue; }
            // Current S8383 ->141086650 ->1404BBAA0: capacity->runtime+56,
            // flag byte->runtime+4; the group is installed at inventory+96,
            // the same map used by kind5 movement. This is not a DataItem bitmap.
            packet.U32(item.TemplateId).String(string.Empty).U16(BagExpansionInventory.Capacity(item, resolve)).Byte(item.BindFlags);
        }
        return packet;
    }

    public static byte[] ForRequest(ushort requestMessage) => requestMessage switch
    {
        2202 => RegisteredEmptyGroups(57168, [0, 4, 5], 21),
        18883 => CompletedEmptyWideGroup(),
        46055 => RegisteredEmptyGroups(7429, [0], 40),
        _ => throw new ArgumentOutOfRangeException(nameof(requestMessage), requestMessage,
            "Unknown auxiliary inventory initialization request.")
    };

    // Readers 0x141169580 (57168) / 0x14116AAD0 (7429): first section creates each
    // group with its capacity. Second section supplies item updates and is empty here.
    private static byte[] RegisteredEmptyGroups(ushort message, ushort[] groups, ushort capacity)
    {
        var packet = new PacketWriter(message).U16(checked((ushort)groups.Length));
        foreach (var group in groups)
            packet.U16(group).U16(capacity);
        return packet.U16(0).Build();
    }

    // Reader 0x141169250: u8 groups, each (u16 capacity, u16 group, u16 bitmap size,
    // MSB bitmap and DataItems). A nonzero completion byte advances the initialization queue.
    private static byte[] CompletedEmptyWideGroup() =>
        new PacketWriter(54013).Byte(1).U16(100).U16(0).U16(13)
            .Raw(new byte[13]).Byte(1).Build();
}
