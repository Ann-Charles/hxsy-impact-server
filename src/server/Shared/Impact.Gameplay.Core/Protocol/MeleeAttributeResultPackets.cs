namespace Impact.Server.Protocol;

public sealed record MeleeAttributeResult(uint SourceActorId, uint TargetActorId, int Field40,
    ushort AttributeKey, IReadOnlyList<int> RawValues, uint Flags);

// Impact 18.0.1.58 / game.bin SHA-256
// 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// Current reader 0x1404D3990, dispatcher 0x141168630, bridge 0x140435570.
// Each raw value is an attribute delta, applied before its negation enters the hit cache.
// Encoding does not select ordinary-attack flags or commit authoritative server health.
public static class MeleeAttributeResultPackets
{
    public const ushort Message = 45144;
    public const int MaximumValueCount = short.MaxValue;

    // Current .58 producer1404D46B2..46F8/1404D4E07..4E18 rebuilds low
    // presentation bits. A single raw0 with bit0 absent becomes cache0x8;
    // raw flags0x8 itself is not the source of this presentation decision.
    public static bool IsSingleZeroMiss(MeleeAttributeResult result)
        => result.RawValues.Count == 1 && result.RawValues[0] == 0 && (result.Flags & 1) == 0;

    public static byte[] Result(uint sourceActorId, uint targetActorId, int field40,
        ushort attributeKey, ReadOnlySpan<int> rawValues, uint flags)
    {
        if (rawValues.Length is <= 0 or > MaximumValueCount)
            throw new ArgumentOutOfRangeException(nameof(rawValues));
        var writer = new PacketWriter(Message).U32(sourceActorId).U32(targetActorId)
            .U32(unchecked((uint)field40)).U16(attributeKey).U16((ushort)rawValues.Length);
        foreach (var value in rawValues) writer.U32(unchecked((uint)value));
        return writer.U32(flags).Build();
    }

    public static MeleeAttributeResult Parse(byte[] body) => Parse(new PacketReader(body));

    public static MeleeAttributeResult Parse(PacketReader reader)
    {
        var sourceActorId = reader.U32();
        var targetActorId = reader.U32();
        var field40 = unchecked((int)reader.U32());
        var attributeKey = reader.U16();
        var count = unchecked((short)reader.U16());
        // Native signed i16 > 0 loop; an empty vector never reaches the result bridge.
        if (count <= 0) throw new InvalidDataException("Result count must be a positive signed i16.");
        if (reader.Remaining != count * 4 + 4)
            throw new InvalidDataException("Result values and trailing flags do not match the count.");
        var values = new int[count];
        for (var i = 0; i < count; i++) values[i] = unchecked((int)reader.U32());
        var flags = reader.U32();
        reader.End();
        return new MeleeAttributeResult(sourceActorId, targetActorId, field40,
            attributeKey, Array.AsReadOnly(values), flags);
    }
}
