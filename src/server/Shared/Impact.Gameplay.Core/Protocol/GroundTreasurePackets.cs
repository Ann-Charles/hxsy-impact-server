using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58: ordinal479/480/530 and C2S36. Current factories, readers and
// CTreasure/own-player consumers are archived in impact-monster-rewards-20261010.
public static class GroundTreasurePackets
{
    public const ushort SpawnMessage = 40069;
    public const ushort RemoveMessage = 18337;
    public const ushort PickUpMessage = 43660;
    public const ushort PickUpOkMessage = 31688;

    public static byte[] Spawn(GroundTreasure treasure)
    {
        if (treasure.ActorId == 0 || treasure.Item.TemplateId is 0 or > ushort.MaxValue
            || treasure.Item.Quantity is < 1 or > ushort.MaxValue
            || !float.IsFinite(treasure.Position.X) || !float.IsFinite(treasure.Position.Y))
            throw new InvalidDataException("Treasure cannot be represented by the current native spawn.");
        var x = BitConverter.SingleToUInt32Bits(treasure.Position.X);
        var y = BitConverter.SingleToUInt32Bits(treasure.Position.Y);
        return new PacketWriter(SpawnMessage).U32(treasure.ActorId).U32(x).U32(y).U32(x).U32(y)
            .U16(checked((ushort)treasure.Item.TemplateId)).U16(checked((ushort)treasure.Item.Quantity))
            .U32(0).U16(0).Byte(0).U32(checked((uint)treasure.OwnerCharacterId)).Byte(0).Build();
    }
    public static byte[] Remove(uint actorId) => new PacketWriter(RemoveMessage).U32(actorId).Build();

    // .58 140671620/140671C70: +40 is an optional name-prefix lookup, +44
    // is display quality, +46/+48 locate the committed inventory item. No quantity field.
    public static byte[] PickedUp(uint playerActorId, InventoryItem item, ushort bagGroup, ushort slot) => new PacketWriter(PickUpOkMessage)
        .U32(playerActorId).U32(item.TemplateId).U32(0).U16(item.QualityCode ?? 0)
        .U16(bagGroup).U16(slot).Build();
}
