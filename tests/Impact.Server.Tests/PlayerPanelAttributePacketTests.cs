using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static class PlayerPanelAttributePacketTests
{
    public static void Run()
    {
        const uint actor = 0x12345678;
        var original = CharacterInitialProfile.Create(4);
        Require(original.DerivedAttributePercentages is null
            && PlayerPanelAttributePackets.DerivedAttributeRates(actor, original).Count == 0,
            "An unqualified old profile must not clear known client attribute rates.");
        var projected = original with { DerivedAttributePercentages = new(1, 2, 3, 4, 5, 6) };
        var packets = PlayerPanelAttributePackets.DerivedAttributeRates(actor, projected);
        var clientRates = new Dictionary<int, float>();
        foreach (var packet in packets)
        {
            Require(packet.Length == 13 && U16(packet, 0) == 57191 && U32(packet, 2) == actor
                && packet[12] == 0, "The native absolute-property reader would not consume exactly this packet.");
            var key = U16(packet, 6);
            Require(key is >= 1337 and <= 1342, "A basic attribute rate was routed to the advanced damage array.");
            // Independently reproduce the confirmed own-player bridge address,
            // rather than borrowing codec constants or its property order.
            clientRates.Add(4 * key - 3724, BitConverter.UInt32BitsToSingle(U32(packet, 8)));
        }
        Require(clientRates.Count == 6 && clientRates[1624] == 1 && clientRates[1628] == 2
            && clientRates[1632] == 3 && clientRates[1636] == 4 && clientRates[1640] == 5
            && clientRates[1644] == 6, "One of the six confirmed client consumers received the wrong rate or scaling.");
        Require(InitialStatsPackets.DerivedStats(original).AsSpan().SequenceEqual(InitialStatsPackets.DerivedStats(projected)),
            "Panel rates changed the independent S8825 cache layout.");

        var cleared = projected with { DerivedAttributePercentages = new(0, 0, 0, 0, 0, 0) };
        Require(PlayerPanelAttributePackets.DerivedAttributeRates(actor, cleared).All(packet => U32(packet, 8) == 0),
            "An explicit zero snapshot omitted cleanup of previously published rates.");
        Require(JsonSerializer.Deserialize<CharacterInitialProfile>(JsonSerializer.Serialize(projected))!
            .DerivedAttributePercentages == projected.DerivedAttributePercentages,
            "The complete profile did not preserve the typed rate snapshot on reopen.");
        var earlierJson = JsonSerializer.Serialize(original).Replace("\"DerivedAttributePercentages\":null,", "");
        Require(!earlierJson.Contains(nameof(CharacterInitialProfile.DerivedAttributePercentages), StringComparison.Ordinal),
            "The compatibility fixture still contains the newly added field.");
        Require(JsonSerializer.Deserialize<CharacterInitialProfile>(earlierJson)!.DerivedAttributePercentages is null,
            "An older stored profile gained invented percentage contributions.");
        Expect<InvalidDataException>(() => PlayerPanelAttributePackets.DerivedAttributeRates(actor,
            projected with { DerivedAttributePercentages = new(1, 2, 3, 4, 5, float.NaN) }));
        Expect<InvalidDataException>(() => PlayerPanelAttributePackets.DerivedAttributeRates(actor,
            projected with { DerivedAttributePercentages = new(float.PositiveInfinity, 2, 3, 4, 5, 6) }));
        Expect<ArgumentOutOfRangeException>(() => PlayerPanelAttributePackets.DerivedAttributeRates(0, original));
        Expect<ArgumentNullException>(() => PlayerPanelAttributePackets.DerivedAttributeRates(actor, null!));
        Console.WriteLine("PASS PlayerPanelAttributePacketTests: native reader/own-player offsets, independent cache, clear and JSON compatibility");
    }

    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidDataException("Expected " + typeof(T).Name);
    }
}
