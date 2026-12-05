using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class InitialStatsPacketTests
{
    internal static Task Run()
    {
        var profile = CharacterInitialProfile.Create(4);
        var packet = InitialStatsPackets.DerivedStats(profile);
        Require(packet.Length == 56 && U16(packet, 0) == 8825, "S8825 has the wrong ID or fixed size");
        // Independent offsets derived from 0x141129FA0's explicit read order, including the message ID.
        Require(U32(packet, 2) == 4 && U32(packet, 6) == 4, "Local +32/+80 values are misplaced");
        Require(U32(packet, 10) == profile.MaxHp, "Derived update overwrites max HP with another value");
        Require(U32(packet, 14) == 58 && U32(packet, 18) == 49, "Local +36/+40 values are misplaced");
        Require(U32(packet, 22) == 0x43160000 && U32(packet, 30) == 0x42C80000
            && U32(packet, 40) == 0x42C80000, "150-percent critical damage or 100-percent fields have incorrect float encoding");
        Require(U32(packet, 26) == 0 && U16(packet, 34) == 20, "+52/+60 changed their wire widths");
        var scaledRate = BitConverter.UInt32BitsToSingle(U32(packet, 36));
        var baseRate = BitConverter.UInt32BitsToSingle(profile.PacketField136Bits);
        Require(Math.Abs(scaledRate * 0.01f - baseRate) < 0.00001f && scaledRate > 0f,
            "The percent fields replaced the base movement rate");
        Require(U32(packet, 44) == 190 && U32(packet, 48) == 190 && U32(packet, 52) == 3060,
            "Opaque +72/+76/+84 fields are misplaced");

        var changed = profile with
        {
            MaxHp = 451,
            DerivedField48 = 115f,
            DerivedField56 = 125f,
            DerivedField64 = 900f,
            DerivedField68 = 135f,
            DerivedField72 = 201
        };
        var changedPacket = InitialStatsPackets.DerivedStats(changed);
        Require(U32(changedPacket, 10) == 451 && Float(changedPacket, 22) == 115f
            && Float(changedPacket, 30) == 125f && Float(changedPacket, 36) == 900f
            && Float(changedPacket, 40) == 135f && U32(changedPacket, 44) == 201,
            "S8825 ignores persisted profile changes");
        Expect<InvalidDataException>(() => InitialStatsPackets.DerivedStats(profile with { MaxHp = 0 }));
        Expect<InvalidDataException>(() => InitialStatsPackets.DerivedStats(profile with { ClassMask = 3 }));
        Expect<InvalidDataException>(() => InitialStatsPackets.DerivedStats(profile with { DerivedField48 = float.NaN }));
        Expect<InvalidDataException>(() => InitialStatsPackets.DerivedStats(profile with { DerivedField64 = 0f }));
        Expect<InvalidDataException>(() => InitialStatsPackets.DerivedStats(profile with { DerivedField68 = -1f }));

        // Loading an earlier profile fills only missing fields, retaining its HP and progress.
        var earlier = JsonNode.Parse(JsonSerializer.Serialize(profile with { Level = 2, CurrentHp = 200, MaxHp = 451 }))!.AsObject();
        foreach (var key in earlier.Select(entry => entry.Key).Where(key => key.StartsWith("DerivedField", StringComparison.Ordinal)).ToArray())
            earlier.Remove(key);
        var upgraded = JsonSerializer.Deserialize<CharacterInitialProfile>(earlier.ToJsonString())!;
        Require(upgraded.Level == 2 && upgraded.CurrentHp == 200 && upgraded.MaxHp == 451
            && upgraded.DerivedField48 == 150f && upgraded.DerivedField56 == 100f && upgraded.DerivedField68 == 100f,
            "Missing derived defaults reset progress or become zero");
        Require(U32(InitialStatsPackets.DerivedStats(upgraded), 10) == 451, "Upgraded max HP was replaced");

        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "derived-profile.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("derived-profile-test");
        var character = characters.Create(account, 0, "倍率持久测试", 4, new byte[32]);
        var progress = new CharacterProgressStore(path);
        progress.GetOrCreate(character);
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            connection.Open();
            CharacterProfileTestSupport.WriteJson(connection, character.Id, JsonSerializer.Serialize(changed));
        }
        var reopened = new CharacterProgressStore(path);
        for (var index = 0; index < 2; index++)
        {
            var reentry = reopened.GetOrCreate(character);
            Require(reentry.MaxHp == 451 && reentry.DerivedField48 == 115f && reentry.DerivedField56 == 125f
                && reentry.DerivedField64 == 900f && reentry.DerivedField68 == 135f && reentry.DerivedField72 == 201,
                "Reentry resets persisted derived statistics");
        }
        return Task.CompletedTask;
    }

    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
    private static float Float(byte[] bytes, int offset) => BitConverter.UInt32BitsToSingle(U32(bytes, offset));
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
