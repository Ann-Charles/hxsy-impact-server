using System.Text.Json;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientMissionFieldTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("mission-field-tests");
        var original = Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db");
        byte[] payload; string hash, encoding, resourceHash;
        using (var db = Open(original, SqliteOpenMode.ReadOnly))
        {
            using var query = db.CreateCommand();
            query.CommandText = "SELECT p.payload,s.table_sha256,s.encoding,s.resource_hash FROM source_tables s JOIN source_payloads p ON p.source_id=s.id WHERE s.table_name='C_Mission.ini';";
            using var reader = query.ExecuteReader();
            Require(reader.Read(), "Canonical Mission source missing.");
            payload = (byte[])reader[0]; hash = reader.GetString(1); encoding = reader.GetString(2); resourceHash = reader.GetString(3);
        }
        var names = ClientSemanticFieldNames.Current.Where(f => f.Source == "C_Mission.ini").ToArray();
        Require(names.Length == 19 && names.All(f => f.SourceSha256 == hash), "Mission semantic family differs.");
        Require(names.Single(f => f.SourceColumn == QuestSourceColumns.Description + 1).Name == "description_base_raw"
            && names.Single(f => f.SourceColumn == QuestSourceColumns.JournalRankPoints + 1).Name == "journal_rank_points_raw",
            "Mission display consumers do not match source ordinals.");
        var source = new ClientResourceSource("C_Mission.ini", "data", "data/db/C_Mission.ini", resourceHash,
            hash, encoding, null, payload, ClientResourceDatasetLoader.Parse("C_Mission.ini", "data", payload, encoding));
        var path = Path.Combine(temporary.Path, "reference.db");
        ClientResourceImporter.Publish(path, new("mission-semantic-fixture", Game, Index, "{}", [source], []));
        var catalog = new ClientResourceCatalog(path, Game, Index);
        var before = Fingerprint(catalog);
        Require(catalog.GetAll("C_Mission.ini").Count == 3391, "Fresh import lost missions.");
        VerifyDictionary(path, names);
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Mission.ini"]) == 0, "Fresh import requires DDL.");
        // Simulate the old schema5 mapping without changing a single source value.
        using (var db = Open(path, SqliteOpenMode.ReadWrite))
            foreach (var field in names)
            {
                Execute(db, $"ALTER TABLE data_mission RENAME COLUMN {field.Name} TO field_{field.SourceColumn:000};");
                Execute(db, $"UPDATE field_dictionary SET sql_column='field_{field.SourceColumn:000}',meaning_status='unverified' WHERE source_table='C_Mission.ini' AND source_column={field.SourceColumn};");
            }
        Require(Fingerprint(catalog) == before, "Legacy resource projection changed values.");
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Mission.ini"]) == 19, "Expected nineteen physical renames.");
        Require(Fingerprint(catalog) == before, "Migration changed source values, IDs or ordering.");
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Mission.ini"]) == 0, "Migration is not idempotent.");
        VerifyDictionary(path, names);
        // Every parsed mission retains all phase scripts and NPC identities.
        var quests = new ClientQuestCatalog(catalog).GetAll();
        foreach (var row in catalog.GetAll("C_Mission.ini"))
        {
            var parsed = quests.Single(q => q.Id == row.ClientId);
            Require(parsed.Scripts[QuestPhase.AcceptCondition].Raw == row.Fields[QuestSourceColumns.AcceptCondition]
                && parsed.Scripts[QuestPhase.AcceptAction].Raw == row.Fields[QuestSourceColumns.AcceptCommand]
                && parsed.Scripts[QuestPhase.Objective].Raw == row.Fields[QuestSourceColumns.FinishCondition]
                && parsed.Scripts[QuestPhase.RewardAction].Raw == row.Fields[QuestSourceColumns.RewardCommand], "Mission phase projection differs.");
        }
        Require(quests.Single(q => q.Id == 3234).StartNpcId == 10219
            && quests.Single(q => q.Id == 3234).FinishNpcId == 10213, "Acceptance and delivery NPC were conflated.");
        Expect(() => ClientSemanticFieldNames.RefreshSources(path, new string('0', 64), Index, ["C_Mission.ini"]));
        using (var db = Open(path, SqliteOpenMode.ReadWrite))
        {
            Execute(db, "ALTER TABLE data_mission RENAME COLUMN accept_npc_id_raw TO field_010;");
            Execute(db, "UPDATE field_dictionary SET sql_column='field_010',meaning_status='unverified' WHERE source_table='C_Mission.ini' AND source_column=10;");
            Execute(db, "ALTER TABLE data_mission RENAME COLUMN default_dialogue_id_raw TO conflicting_name;");
            Execute(db, "UPDATE field_dictionary SET sql_column='conflicting_name' WHERE source_table='C_Mission.ini' AND source_column=24;");
        }
        Expect(() => ClientSemanticFieldNames.RefreshSources(path, Game, Index, ["C_Mission.ini"]));
        using (var db = Open(path, SqliteOpenMode.ReadOnly))
        {
            using var query = db.CreateCommand();
            query.CommandText = "SELECT sql_column||':'||meaning_status FROM field_dictionary WHERE source_table='C_Mission.ini' AND source_column=10;";
            Require((string?)query.ExecuteScalar() == "field_010:unverified", "Partial migration escaped rollback.");
        }
        Require(Fingerprint(catalog) == before, "Rejected migration changed source values.");
        temporary.Complete();
        return Task.CompletedTask;
    }

    private static void VerifyDictionary(string path, IReadOnlyList<ConfirmedResourceFieldName> names)
    {
        using var db = Open(path, SqliteOpenMode.ReadOnly);
        using var query = db.CreateCommand();
        query.CommandText = "SELECT source_column,sql_column,meaning_status,evidence FROM field_dictionary WHERE source_table='C_Mission.ini' ORDER BY source_column;";
        using var reader = query.ExecuteReader();
        var count = 0; var unknown = 0;
        while (reader.Read())
        {
            count++;
            var name = names.SingleOrDefault(f => f.SourceColumn == count);
            if (name is not null) Require(reader.GetString(1) == name.Name && reader.GetString(2) == "confirmed", "Semantic dictionary differs.");
            else if (count is not (1 or 3))
            {
                unknown++;
                Require(reader.GetString(1) == $"field_{count:000}" && reader.GetString(2) == "unverified", "Layout was named without a consumer.");
            }
            Require(reader.GetString(3).Contains(Game) && reader.GetString(3).Contains("original" + count), "Source-qualified evidence missing.");
        }
        Require(count == 30 && unknown == 9, "Mission evidence inventory differs.");
    }

    private static string Fingerprint(ClientResourceCatalog catalog) => ClientDatasetLoader.Hash(
        JsonSerializer.SerializeToUtf8Bytes(catalog.GetAll("C_Mission.ini")));
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        db.Open(); return db;
    }
    private static void Execute(SqliteConnection db, string sql) { using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid migration was accepted."); }
}
