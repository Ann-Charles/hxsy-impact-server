namespace Impact.Server.Protocol;

public static class PlayerRevivePackets
{
    public const ushort RequestMessage = 9356;
    public const uint NearbyMode = 4;
    public const ushort RevivedMessage = 57178;

    // .58 reader141133270; handler14116D5A0 -> secondary+120 -> own Revive/1002.
    public static byte[] Revived(uint actorId, uint aliveFlags) => new PacketWriter(RevivedMessage)
        .U32(actorId).U32(aliveFlags & ~ActorStatePackets.DeadActorFlag).Byte(4).Build();
}
