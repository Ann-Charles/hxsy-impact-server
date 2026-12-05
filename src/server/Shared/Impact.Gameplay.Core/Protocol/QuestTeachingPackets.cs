namespace Impact.Server.Protocol;

public static class QuestTeachingPackets
{
    // .58 1403CDD10 ->1403A5D70 -> writer140395E60, getter140382D48.
    // This shared request also has non-teaching producers. Only mode0 with
    // an actually active, matching TeachingComplete goal is admitted here.
    public const ushort CompleteRequest = 49721;
    public static ushort ReadCompletion(PacketReader reader)
    {
        var mode = reader.U16(); var teaching = reader.U16(); reader.End();
        if (mode != 0 || teaching is 0 or >= 64)
            throw new InvalidDataException("Unsupported teaching completion mode/type.");
        return teaching;
    }
}
