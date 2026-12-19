using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

public static class GuardianPackets
{
    public const ushort QueryMessage = 0xbb51;
    public const ushort InviteMessage = 0x9034;
    public const ushort RespondMessage = 0xba75;
    public const ushort SnapshotMessage = 0x2b7a;
    public const ushort InvitationMessage = 0xf9ac;
    public static bool Handles(ushort message) => message is QueryMessage or InviteMessage or RespondMessage;
    public static byte[][] State(GuardianRoster roster) => [Snapshot(roster),
        .. roster.Invitations.Take(1).Select(invitation => Invitation(invitation.CharacterId, invitation.Name))];

    public static string ReadInvite(PacketReader reader)
    {
        var name = reader.String(); reader.End();
        if (name.Length is < 1 or > 16 || name.Contains('\0')) throw new InvalidDataException("guardian-name-invalid");
        return name;
    }
    public static (uint Peer, bool Accepted) ReadResponse(PacketReader reader)
    {
        var kind = reader.U16(); var peer = reader.U32(); var response = reader.U16(); var extra = reader.U32(); reader.End();
        if (kind != 0 || peer == 0 || response is not (2 or 3 or 4) || extra != 0)
            throw new InvalidDataException("guardian-response-context-unavailable");
        return (peer, response == 2);
    }
    public static byte[] Invitation(uint inviter, string name)
    {
        if (inviter == 0 || name.Length is < 1 or > 16) throw new InvalidDataException("guardian-inviter-invalid");
        return new PacketWriter(InvitationMessage).U16(0).U32(inviter).String(name).U32(0).Build();
    }
    public static byte[] Snapshot(GuardianRoster roster)
    {
        if (roster.Peers.Count > 1000 || roster.Peers.Select(peer => peer.CharacterId).Distinct().Count() != roster.Peers.Count)
            throw new InvalidDataException("guardian-roster-invalid");
        var writer = new PacketWriter(SnapshotMessage).Byte(0).U32(1).U16(0).U32(0).U32(0).U16(0).U16(0).String("")
            .U32(checked((uint)roster.Peers.Count));
        foreach (var peer in roster.Peers)
            writer.U32(peer.CharacterId).String(peer.Name).U16(1).U32(peer.Bond).U16(0).U32(0);
        return writer.U32(0).U32(0).Build();
    }
}
