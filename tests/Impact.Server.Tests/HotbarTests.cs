using System.Buffers.Binary;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class HotbarTests
{
    internal static Task Run()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "hotbars.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("hotbars");
        var stranger = characters.GetOrCreateLocalAccount("hotbars-stranger");
        var first = characters.Create(account, 0, "快捷一", 4, new byte[32]);
        var second = characters.Create(account, 1, "快捷二", 4, new byte[32]);
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            MigrationTestSupport.RemoveModulesAfterVersion11(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "DROP TABLE character_hotbar_slots; PRAGMA user_version=10;";
            command.ExecuteNonQuery();
        }
        characters.Initialize();
        Require(characters.List(account).Select(value => value.Id).SequenceEqual(new[] { first.Id, second.Id }),
            "Schema10 hotbar migration changed existing character identities.");
        var store = new HotbarStore(path);
        // Independent current-client wire fixture: bar0, slot0, opaque skill reference.
        var body = Convert.FromHexString("000000002DC900D0920C0006");
        var request = HotbarPackets.ParseUpdate(new(body));
        Require(request == new HotbarSlotRequest(0, 0, 0x06000C92D000C92DUL), "Current slot fixture was decoded incorrectly.");
        Require(Convert.ToHexString(HotbarPackets.Initial(store.Get(account, first.Id))) == "3BA50000",
            "No-record initialization no longer uses the confirmed empty collection.");
        store.Save(account, first.Id, request);
        // Reconstruct the store and retain all 64 bits, including the signed SQLite boundary.
        store = new(path);
        store.Save(account, first.Id, new(3, 7, 0xFEDCBA9876543210));
        var bars = store.Get(account, first.Id);
        Require(bars.Count == 4 && bars.All(bar => bar.Count == 8)
            && bars[0][0] == request.Value && bars[3][7] == 0xFEDCBA9876543210
            && bars[0][1] == ulong.MaxValue, "Saved slots or untouched empty slots changed.");
        Require(store.Get(account, second.Id).Count == 0, "Characters shared a hotbar.");
        Expect(() => store.Get(stranger, first.Id));
        Expect(() => store.Save(stranger, first.Id, request));
        Expect(() => store.Save(account, first.Id, request with { Bar = 4 }));
        Expect(() => store.Save(account, first.Id, request with { Slot = 8 }));
        for (var count = 0; count < body.Length; count++)
            Expect(() => HotbarPackets.ParseUpdate(new(body[..count])));
        Expect(() => HotbarPackets.ParseUpdate(new([.. body, 0])));
        var packet = HotbarPackets.Initial(bars);
        Require(packet.Length == 268 && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == 4
            && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)) == 8
            && BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(6)) == request.Value,
            "Initial hotbar framing did not retain native counts and u64 values.");
        store.Save(account, first.Id, request with { Value = HotbarPackets.EmptySlot });
        Require(new HotbarStore(path).Get(account, first.Id)[0][0] == HotbarPackets.EmptySlot,
            "Removing a skill did not survive reconnect.");
        return Task.CompletedTask;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid hotbar input or owner was accepted.");
    }
}
