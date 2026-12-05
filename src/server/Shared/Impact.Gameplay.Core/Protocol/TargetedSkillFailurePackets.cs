namespace Impact.Server.Protocol;

// Impact .58 S40994 reader14113DFD0 and bridge140437D50. A zero
// start byte selects UI event54 instead of the successful action branch:
// FunctionWnd clears its pending skill and refreshes shortcut availability,
// then the actor component clears its short-skill wait flag (virtual416).
public static class TargetedSkillFailurePackets
{
    public static byte[] Refused(ushort skillId) => new PacketWriter(SkillCastPackets.StartMessage)
        .U16(skillId).U32(0).U32(0).Byte(0).Byte(0).Build();
}
