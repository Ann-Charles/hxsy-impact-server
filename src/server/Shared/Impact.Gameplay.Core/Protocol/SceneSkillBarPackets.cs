namespace Impact.Server.Protocol;

// .63 S3648 registration1411671C4, reader14113F8BC ->14050CF50:
// one u16 vector count followed by u16 skills. Empty exits temporary mode.
public static class SceneSkillBarPackets
{
    public const ushort StateMessage = 3648;

    public static byte[] State(IReadOnlyList<ushort> skills)
    {
        if (skills.Count is not (0 or 6)) throw new InvalidDataException("scene-skill-bar-slot-count-invalid");
        var writer = new PacketWriter(StateMessage).U16(checked((ushort)skills.Count));
        foreach (var skill in skills) writer.U16(skill);
        return writer.Build();
    }
}
