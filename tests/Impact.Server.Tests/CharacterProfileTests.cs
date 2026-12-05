using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class CharacterProfileTests
{
    internal static Task Run()
    {
        var character = new Character(17, 3, 0, "属性测试", 4, new byte[32]);
        var profile = CharacterInitialProfile.Create(4);
        Require(profile.SurvivalGhostMode == ushort.MaxValue && profile.PacketField176 == ushort.MaxValue
            && profile.PacketField180 == 3060, "Observed normal-state sentinels were replaced with zero");
        Require(profile.Provenance == "Impact58ObservedLevelOneClass4", "Observed profile provenance was lost");
        Require(profile.HudPanelId == 1, "Initial character must use the existing C_Panel initial default");
        var packet = ZoneCharacterPackets.State(character, profile);
        var nameBytes = Encoding.UTF8.GetByteCount(character.Name);
        // Independent .58 reader positions including message ID: three u16-length strings precede the scalars.
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet) == 4038, "Wrong state message ID");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(12 + nameBytes)) == 0x4109999A,
            "Captured float bits are misplaced");
        Require(packet[16 + nameBytes] == 20, "Captured scaled byte is misplaced");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(17 + nameBytes)) == 0x01010000,
            "Actor flags are misplaced");
        Require(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(21 + nameBytes)) == 1, "Level wire position differs");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(23 + nameBytes)) == 362, "Current HP wire position differs");
        Require(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(27 + nameBytes)) == 351, "Max HP wire position differs");
        var qualified = ZoneCharacterPackets.State(character, profile with { CharacterStateFlags = 33 });
        Require(BinaryPrimitives.ReadUInt32LittleEndian(qualified.AsSpan(31 + nameBytes)) == 33
            && qualified.AsSpan(0, 31 + nameBytes).SequenceEqual(packet.AsSpan(0, 31 + nameBytes)),
            "S4038 qualification flags shifted the adjacent identity/HP fields.");
        // .62 tail: +840/+842/+844, map848 count, +864, map872 count, map888 count.
        // The local empty maps leave seven u16 values, with +844 as the third.
        var tailOffset = 455 + nameBytes;
        Require(packet.AsSpan(tailOffset).SequenceEqual(
            new byte[] { 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            "S4038 HUD panel or trailing map count is missing or misplaced");
        var alternatePanel = ZoneCharacterPackets.State(character, profile with { HudPanelId = 2 });
        Require(alternatePanel.AsSpan(tailOffset).SequenceEqual(
            new byte[] { 0, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            "HUD panel selection did not reach its u16 wire field");
        Expect<InvalidDataException>(() => ZoneCharacterPackets.State(character, profile with { HudPanelId = 0 }));
        Expect<InvalidDataException>(() => ZoneCharacterPackets.State(character, profile with { ClassMask = 8 }));
        var fallback = CharacterInitialProfile.Create(8);
        Require(fallback.Provenance == "LocalFallbackUnverifiedClass" && fallback.CurrentHp == 1 && fallback.MaxHp == 1
            && fallback.ExtendedProperties.Count == 0 && fallback.HudPanelId == 1, "Unobserved class claims the official snapshot or lacks the common panel");
        Expect<ArgumentOutOfRangeException>(() => CharacterInitialProfile.Create(3));

        // These keys/counts and zero values were independently decoded from the level-one official 57005.
        ushort[] expectedKeys = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 22, 23, 25, 26, 27, 101];
        var properties = new PacketReader(ZoneCharacterPackets.ExtendedProperties(profile));
        Require(properties.U16() == 57005 && properties.U16() == 26, "Extended property ID/count differs");
        foreach (var key in expectedKeys)
            Require(properties.U16() == key && properties.U32() == 0 && properties.U32() == 0,
                "Extended property key or 64-bit zero value differs");
        properties.End();

        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "character-profile.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("profile-test");
        var stranger = characters.GetOrCreateLocalAccount("profile-stranger");
        var persistedCharacter = characters.Create(account, 0, "持久属性", 4, new byte[32]);
        var store = new CharacterProgressStore(path);
        var initial = store.GetOrCreate(persistedCharacter);
        Require(initial.Level == 1 && initial.CurrentHp == 362 && initial.MaxHp == 351, "Initial profile was not seeded");
        var changed = initial with
        {
            Level = 2,
            CurrentHp = 200,
            MaxHp = 451,
            ExtendedProperties = new Dictionary<ushort, ulong> { [101] = 42 }
        };
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            // Profiles saved by the earlier server do not contain the newly identified sentinels.
            var oldJson = JsonNode.Parse(JsonSerializer.Serialize(changed))!.AsObject();
            oldJson.Remove("PacketField176"); oldJson.Remove("SurvivalGhostMode"); oldJson.Remove("PacketField180");
            oldJson.Remove("HudPanelId");
            oldJson.Remove(nameof(CharacterInitialProfile.ExtendedProperties));
            oldJson.Remove(nameof(CharacterInitialProfile.GuildMemberCurrency));
            CharacterProfileTestSupport.WriteJson(connection, persistedCharacter.Id, oldJson.ToJsonString());
            command.Parameters.AddWithValue("$id", persistedCharacter.Id);
            command.CommandText = "DELETE FROM character_currency_balances WHERE character_id=$id; INSERT INTO character_currency_balances VALUES($id,0,101,42,0);";
            command.ExecuteNonQuery();
        }
        characters.Initialize();
        var reopened = new CharacterProgressStore(path);
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var reentry = reopened.GetOrCreate(persistedCharacter);
            Require(reentry.Level == 2 && reentry.CurrentHp == 200 && reentry.MaxHp == 451
                && reentry.ExtendedProperties.Count == 1 && reentry.ExtendedProperties[101] == 42,
                "Reentry reset persisted progress to initial values");
            Require(reentry.SurvivalGhostMode == ushort.MaxValue && reentry.PacketField180 == 3060 && reentry.HudPanelId == 1,
                "An earlier JSON profile lost required new defaults");
        }
        Expect<InvalidDataException>(() => reopened.GetOrCreate(persistedCharacter with { AccountId = stranger }));
        return Task.CompletedTask;
    }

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
