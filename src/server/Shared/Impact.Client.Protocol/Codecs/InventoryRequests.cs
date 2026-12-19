namespace Impact.Server.Protocol;

// Impact 18.0.1.58, SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
// Wire addresses are (kind, group, slot); ContainerId in the database is an internal key.
public readonly record struct InventoryAddress(ushort Kind, ushort Group, ushort Slot);
public sealed record InventoryMoveRequest(InventoryAddress Source, InventoryAddress Target);
public sealed record InventorySplitRequest(InventoryAddress Source, InventoryAddress Target, ushort Quantity);
public sealed record InventoryDiscardRequest(InventoryAddress Source, ushort Quantity);
public sealed record BankOrganizeRequest(ushort Kind, ushort Group);
public sealed record InventoryOrganizeRequest(IReadOnlyList<InventoryMoveRequest> Merges);

public static class InventoryRequests
{
    public const ushort MoveMessage = 54095;
    public const ushort SplitMessage = 50553;
    public const ushort DiscardMessage = 36629;
    public const ushort OrganizeMessage = 498;
    public const ushort BankOrganizeMessage = 37156;

    // Current .63: 14039ADE0 ->385D60, registration14116050E.
    public static BankOrganizeRequest ParseBankOrganize(PacketReader reader)
    {
        var kind = reader.U16(); var group = reader.U16();
        var reserved = reader.U16(); var mode = reader.Byte(); reader.End();
        if (kind is not (4 or 12) || kind == 4 && group != 0
            || kind == 12 && group is not (0 or 10 or 20 or 30 or 40 or 50)
            || reserved != 0 || mode != 0)
            throw new InvalidDataException("Unsupported bank organization scope.");
        return new(kind, group);
    }

    // .58 AutoStackBtn -> 0x140C613F0 -> sender 0x1403A5B00 -> writer 0x140387C40.
    // u16 count, then source slot/group and target slot/group; kind is always bag0.
    public static InventoryOrganizeRequest ParseOrganize(PacketReader reader)
    {
        var count = reader.U16();
        if (reader.Remaining != count * 8) throw new InvalidDataException("Invalid inventory organization vector.");
        var merges = new InventoryMoveRequest[count];
        for (var index = 0; index < count; index++)
        {
            var sourceSlot = reader.U16(); var sourceGroup = reader.U16();
            var targetSlot = reader.U16(); var targetGroup = reader.U16();
            merges[index] = new(new(0, sourceGroup, sourceSlot), new(0, targetGroup, targetSlot));
        }
        reader.End();
        return new(merges);
    }

    // .58 writer 0x140385770, sender 0x14039EA50: kind, slot, group for each address.
    // Whole-item moves, swaps and equipment drags use the same request.
    public static InventoryMoveRequest ParseMove(PacketReader reader)
    {
        var sourceKind = reader.U16();
        var sourceSlot = reader.U16();
        var sourceGroup = reader.U16();
        var targetKind = reader.U16();
        var targetSlot = reader.U16();
        var targetGroup = reader.U16();
        reader.End();
        return new(new(sourceKind, sourceGroup, sourceSlot), new(targetKind, targetGroup, targetSlot));
    }

    // .58 writer 0x1403865C0, sender 0x14039D3E0: both addresses share the final kind.
    public static InventorySplitRequest ParseSplit(PacketReader reader)
    {
        var sourceSlot = reader.U16();
        var sourceGroup = reader.U16();
        var targetSlot = reader.U16();
        var targetGroup = reader.U16();
        var quantity = reader.U16();
        var kind = reader.U16();
        reader.End();
        return new(new(kind, sourceGroup, sourceSlot), new(kind, targetGroup, targetSlot), quantity);
    }

    // .58 writer 0x140386680, sender 0x14039D6B0: kind, slot, group, quantity.
    public static InventoryDiscardRequest ParseDiscard(PacketReader reader)
    {
        var kind = reader.U16();
        var slot = reader.U16();
        var group = reader.U16();
        var quantity = reader.U16();
        reader.End();
        return new(new(kind, group, slot), quantity);
    }

    // These overloads accept a message body without its two-byte message ID.
    public static InventoryMoveRequest ParseMove(byte[] body) => ParseMove(new PacketReader(body));
    public static InventorySplitRequest ParseSplit(byte[] body) => ParseSplit(new PacketReader(body));
    public static InventoryDiscardRequest ParseDiscard(byte[] body) => ParseDiscard(new PacketReader(body));
}
