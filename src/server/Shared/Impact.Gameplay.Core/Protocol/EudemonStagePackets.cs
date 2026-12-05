namespace Impact.Server.Protocol;

public static class EudemonStagePackets
{
    // Impact 140415A50 -> float setter1403F2090 -> integer setter1403D8610.
    // key1045 writes PlayerData+2188, matching S4038+176 initialization.
    public static byte[] State(uint actor, short stage)
    {
        if (actor == 0 || stage is < -1 or > 4) throw new InvalidDataException("Unqualified Eudemon stage.");
        return new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actor).U16(1045)
            .U32(BitConverter.SingleToUInt32Bits(stage)).Byte(0).Build();
    }
}
