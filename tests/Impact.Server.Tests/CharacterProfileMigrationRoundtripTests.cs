using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Microsoft.Data.Sqlite;

internal static class CharacterProfileMigrationRoundtripTests
{
    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("profile-migration-roundtrip");
        var source = Path.Combine(directory.Path, "impact.db");
        var mallSource = Path.Combine(directory.Path, "mall.db");

        var characters = new CharacterStore(source); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("profile-roundtrip");
        var character = characters.Create(account, 0, "CoreRoundtrip", 4, [1, 2, 3]);
        new CharacterProgressStore(source).GetOrCreate(character);
        var expected = CharacterProfilePersistenceTests.CompleteProfile(4);
        var original = JsonNode.Parse(CharacterProfilePersistenceTests.Json(expected, marker: true))!.AsObject();
        original["FutureNullableField"] = null;
        original["FutureUnsignedField"] = ulong.MaxValue;
        using (var db = BusinessDatabase.Open(source))
        {
            CharacterProfileTestSupport.RestoreLegacyLayout(db);
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE character_progress SET profile_json=@json WHERE character_id=@id; PRAGMA user_version=22;";
            command.Parameters.AddWithValue("@id", character.Id); command.Parameters.AddJson("@json", original.ToJsonString());
            command.ExecuteNonQuery(); command.Parameters.Clear();
            command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);"; command.ExecuteNonQuery();
        }
        _ = new ItemMallManagementStore(mallSource);
        SqliteConnection.ClearAllPools();
        var sourceHash = Hash(source); var mallHash = Hash(mallSource);
        var normalized = Path.Combine(directory.Path, "normalized.db");
        File.Copy(source, normalized);
        var normalizedCharacters = new CharacterStore(normalized); normalizedCharacters.Initialize();
        var normalizedCharacter = normalizedCharacters.List(account).Single();
        CharacterProfilePersistenceTests.EqualCore(expected,
            new CharacterProgressStore(normalized).GetOrCreate(normalizedCharacter));
        using (var db = BusinessDatabase.Open(normalized)) VerifyResidual(db, character.Id);
        await using (var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("profile-normalization"))
        {
            var pgAccount = fixture.CreateAccount("typed-profile");
            var pgCharacter = fixture.CreateCharacter(pgAccount, 0, "typed-profile", 4, [1, 2, 3]);
            new CharacterProgressStore(fixture.Target).GetOrCreate(pgCharacter);
            using (var db = BusinessDatabase.Open(fixture.Target))
                CharacterProfileTestSupport.WriteJson(db, pgCharacter.Id, original.ToJsonString());
            CharacterProfilePersistenceTests.EqualCore(expected,
                new CharacterProgressStore(fixture.Target).GetOrCreate(pgCharacter));
            using (var db = BusinessDatabase.Open(fixture.Target)) VerifyResidual(db, pgCharacter.Id);
            PostgresRuntimeSchema.RequireReady(fixture.Target);
            PostgresRuntimeSchema.RequireReady(fixture.Mall, mall: true);
        }
        Require(Hash(source) == sourceHash && Hash(mallSource) == mallHash,
            "Compatibility normalization or PG typed validation changed the original source pair.");
        Console.WriteLine("Legacy SQLite profile normalization and current development PG typed semantics passed; full PG schema rebuild/reverse export is outside this regression.");
        using (var db = BusinessDatabase.Open(source, readOnly: true))
        using (var command = db.CreateCommand())
        {
            command.CommandText = "PRAGMA user_version;";
            Require(Convert.ToInt32(command.ExecuteScalar()) == 22, "Private normalization updated the historical source marker.");
            command.CommandText = "SELECT profile_json FROM character_progress WHERE character_id=@id;";
            command.Parameters.AddWithValue("@id", character.Id);
            Require(JsonNode.DeepEquals(original, JsonNode.Parse((string)command.ExecuteScalar()!)),
                "Private normalization replaced the historical profile JSON.");
        }
        SqliteConnection.ClearAllPools();

        directory.Complete();
    }

    private static void VerifyResidual(BusinessConnection db, long character)
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT profile_json,level,experience_low,experience_high FROM character_progress WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", character);
        using var reader = command.ExecuteReader();
        Require(reader.Read() && reader.GetInt64(1) == 123 && reader.GetInt64(2) == uint.MaxValue && reader.GetInt64(3) == uint.MaxValue,
            "Roundtrip did not preserve strong core columns and the complete UInt64 experience.");
        var residual = JsonNode.Parse(reader.GetString(0))!.AsObject();
        Require(CharacterProfilePersistence.CoreFields.All(key => !residual.ContainsKey(key))
            && residual["FutureProfileField"]?["status"]?.GetValue<string>() == "preserve"
            && residual.ContainsKey("FutureNullableField") && residual["FutureNullableField"] is null
            && residual["FutureUnsignedField"]?.GetValue<ulong>() == ulong.MaxValue,
            "Roundtrip restored a parallel JSON core authority or lost unknown/null/full-width metadata.");
    }

    private static string Hash(string path)
    { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
