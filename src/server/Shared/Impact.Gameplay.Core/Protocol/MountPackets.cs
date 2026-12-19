using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class MountPackets
{
    public const ushort RequestMessage = 29313;
    // Current 18.0.1.63 native capture: right-click sends one u32 effect ID.
    // Only the requesting actor's active equipped ride is supported here.
    public const ushort CancelBuffMessage = 16460;
    public static bool Read(PacketReader reader)
    {
        var mounted = reader.Byte(); reader.End();
        if (mounted > 1) throw new InvalidDataException("mount-request/invalid-state");
        return mounted == 1;
    }

    // Current38006 reader14041EF20: mask2's PicID/range then shared2002 mode;
    // optional4000 movement bits follow. Member zero is the driver, holes are0.
    public static byte[] State(uint actor, SceneMountState? mount, byte restoredMovementFlags = 0, bool restoreFixedMovement = false)
    {
        if (actor == 0) throw new ArgumentOutOfRangeException(nameof(actor));
        var flags = mount?.Source.OriginalMovementFlags ?? restoredMovementFlags;
        if (mount?.Ride.FixedMovement == true) flags |= 0x20;
        var movement = mount?.Ride.FixedMovement == true || restoreFixedMovement;
        var packet = new PacketWriter(CharacterAppearancePackets.StateMessage).U32(actor).Byte(0).U32(movement ? 0x4002u : 2u).U16(movement ? (ushort)4 : (ushort)3)
            .U32(mount?.Ride.PictureId ?? 0).U32(unchecked((uint)(mount?.Ride.AttackRange ?? 0)))
            .U32(mount?.Ride.Mode ?? 0);
        if (movement) packet.U32(flags);
        packet.U16(mount?.Ride.Seats ?? 0);
        if (mount is not null)
            for (var seat = 0; seat < mount.Ride.Seats; seat++) packet.U32(seat == 0 ? actor : 0);
        return packet.Build();
    }
}
