namespace Impact.Server.Protocol;

// Impact .58 S18972 reader141137F00 -> consumer1404245D0.
// Zero duration selects native effect lifetime; bone0 selects L04.
public static class ActorPresentationPackets
{
    public const ushort EffectMessage = 18972;
    public static byte[] AttachedEffect(uint actorId, int effectId, float durationTenths = 0,
        int actionId = 0, short bone = 0)
    {
        if (actorId == 0 || effectId <= 0 || !float.IsFinite(durationTenths) || durationTenths < 0
            || actionId is < 0 or > 0x7FFFFF) throw new ArgumentOutOfRangeException(nameof(effectId));
        return new PacketWriter(EffectMessage).U32(BitConverter.SingleToUInt32Bits(durationTenths))
            .U32(BitConverter.SingleToUInt32Bits(actionId)).U32(0)
            .U32(checked((uint)effectId)).U32(actorId).U32(BitConverter.SingleToUInt32Bits(bone))
            .String(string.Empty).U32(0).Byte(0).Build();
    }
}
