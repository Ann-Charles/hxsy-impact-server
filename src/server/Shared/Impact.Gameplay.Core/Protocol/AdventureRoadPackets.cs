namespace Impact.Server.Protocol;

public static class AdventureRoadPackets
{
    public const ushort LearnRequest = 56332;
    public const ushort ResetRequest = 5233;

    public static IReadOnlyList<uint> ReadLearn(PacketReader reader)
    {
        var count = reader.U16();
        if (count is 0 or > 81 || reader.Remaining != count * 4)
            throw new InvalidDataException("adventure-road-learn-body-invalid");
        var positions = new uint[count];
        for (int i = 0; i < count; i++) positions[i] = reader.U32();
        reader.End();
        return Array.AsReadOnly(positions);
    }

    // Field32's exact native meaning remains unknown.1 selects the current
    // consumer's refresh-only path; the list always replaces the full state.
    public static byte[] State(IReadOnlyList<uint> positions)
    {
        if (positions.Count > 81 || positions.Any(p => p > 80) || positions.Distinct().Count() != positions.Count)
            throw new InvalidDataException("adventure-road-state-invalid");
        var writer = new PacketWriter(52112).U32(1).U16(checked((ushort)positions.Count));
        foreach (var position in positions) writer.U32(position);
        return writer.Build();
    }

    public static byte[] ReplaceNodeSkill(uint previous, uint replacement)
        => new PacketWriter(3893).U32(previous).U32(replacement).Build();
}
