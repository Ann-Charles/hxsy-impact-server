using System.Text.Json;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientQuestRelatedFieldTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("quest-related-fields");
        var original = Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db");
        var sources = new List<ClientResourceSource>();
        var counts = new Dictionary<string, int>();
        using (var db = Open(original, SqliteOpenMode.ReadOnly))
            foreach (var source in ClientQuestRelatedFieldEvidence.AuditedSources)
            {
                using var query = db.CreateCommand();
                query.CommandText = "SELECT p.payload,s.table_sha256,s.encoding,s.resource_hash,s.record_count FROM source_tables s JOIN source_payloads p ON p.source_id=s.id WHERE s.table_name=$source;";
                query.Parameters.AddWithValue("$source", source);
                using var reader = query.ExecuteReader();
                Require(reader.Read(), "Quest-related source missing: " + source);
                var payload = (byte[])reader[0]; var hash = reader.GetString(1); var encoding = reader.GetString(2);
                sources.Add(new(source, "data", "data/db/" + source, reader.GetString(3), hash, encoding, null, payload,
                    ClientResourceDatasetLoader.Parse(source, "data", payload, encoding, source.StartsWith("T_", StringComparison.Ordinal))));
                counts[source] = reader.GetInt32(4);
            }
        var path = Path.Combine(temporary.Path, "reference.db");
        ClientResourceImporter.Publish(path, new("quest-related-fixture", Game, Index, "{}", sources, []));
        var catalog = new ClientResourceCatalog(path, Game, Index);
        var names = ClientSemanticFieldNames.Current.Where(field => counts.ContainsKey(field.Source)).ToArray();
        Require(names.Length == 69, "Quest-related confirmed family differs.");
        var before = counts.Keys.ToDictionary(source => source, source => Fingerprint(catalog, source));
        foreach (var source in counts.Keys) Require(catalog.GetAll(source).Count == counts[source], "Import lost source rows: " + source);
        VerifyDictionary(path, names);
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, counts.Keys.ToArray()) == 0, "Fresh family import requires DDL.");
        using (var db = Open(path, SqliteOpenMode.ReadWrite)) foreach (var field in names)
        {
            using var query = db.CreateCommand();
            query.CommandText = "SELECT sql_table FROM field_dictionary WHERE source_table=$source AND source_column=$column;";
            query.Parameters.AddWithValue("$source", field.Source); query.Parameters.AddWithValue("$column", field.SourceColumn);
            var table = (string)query.ExecuteScalar()!;
            Execute(db, $"ALTER TABLE {table} RENAME COLUMN {field.Name} TO field_{field.SourceColumn:000};");
            query.CommandText = "UPDATE field_dictionary SET sql_column=$name,meaning_status='unverified' WHERE source_table=$source AND source_column=$column;";
            query.Parameters.AddWithValue("$name", $"field_{field.SourceColumn:000}"); query.ExecuteNonQuery();
        }
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, counts.Keys.ToArray()) == 69, "Family migration omitted confirmed physical columns.");
        VerifyDictionary(path, names);
        foreach (var source in counts.Keys) Require(Fingerprint(catalog, source) == before[source], "Migration changed values, IDs or ordering: " + source);
        var bytes = File.ReadAllBytes(path);
        Require(ClientSemanticFieldNames.RefreshSources(path, Game, Index, counts.Keys.ToArray()) == 0
            && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Family refresh rewrites an unchanged database.");
        Expect(() => ClientSemanticFieldNames.RefreshSources(path, new string('0', 64), Index, counts.Keys.ToArray()));
        // Conflict in a different table must reject the entire requested family.
        using (var db = Open(path, SqliteOpenMode.ReadWrite))
        {
            Execute(db, "ALTER TABLE data_mission_list RENAME COLUMN accept_npc_id_raw TO field_002;");
            Execute(db, "UPDATE field_dictionary SET sql_column='field_002',meaning_status='unverified' WHERE source_table='C_MissionList.ini' AND source_column=2;");
            Execute(db, "ALTER TABLE data_season_pass_mission RENAME COLUMN reward_command_script_raw TO conflicting_name;");
            Execute(db, "UPDATE field_dictionary SET sql_column='conflicting_name' WHERE source_table='C_SeasonPassMission.ini' AND source_column=13;");
        }
        Expect(() => ClientSemanticFieldNames.RefreshSources(path, Game, Index, counts.Keys.ToArray()));
        using (var db = Open(path, SqliteOpenMode.ReadOnly))
        {
            using var query = db.CreateCommand();
            query.CommandText = "SELECT sql_column||':'||meaning_status FROM field_dictionary WHERE source_table='C_MissionList.ini' AND source_column=2;";
            Require((string?)query.ExecuteScalar() == "field_002:unverified", "Rejected family leaked dictionary changes.");
        }
        foreach (var source in counts.Keys) Require(Fingerprint(catalog, source) == before[source], "Rejected family changed source values.");
        temporary.Complete();
        return Task.CompletedTask;
    }

    private static void VerifyDictionary(string path, IReadOnlyList<ConfirmedResourceFieldName> names)
    {
        using var db = Open(path, SqliteOpenMode.ReadOnly);
        foreach (var source in ClientQuestRelatedFieldEvidence.AuditedSources)
        {
            using var query = db.CreateCommand();
            query.CommandText = "SELECT source_column,sql_table,sql_column,meaning_status,evidence FROM field_dictionary WHERE source_table=$source ORDER BY source_column;";
            query.Parameters.AddWithValue("$source", source);
            using var reader = query.ExecuteReader();
            while (reader.Read())
            {
                var column = reader.GetInt32(0); var field = names.SingleOrDefault(f => f.Source == source && f.SourceColumn == column);
                if (field is not null) Require(reader.GetString(2) == field.Name && reader.GetString(3) == "confirmed", "Confirmed family dictionary differs.");
                else if (column != 1 && !(source == "T_Mission_cn.ini" && column == 2))
                    Require(reader.GetString(2) == $"field_{column:000}" && reader.GetString(3) == "unverified", "Unqualified family column was named.");
                Require(reader.GetString(4).Contains(Game) && reader.GetString(4).Contains("original" + column), "Family evidence lost original ordinal or sample.");
            }
        }
    }
    private static string Fingerprint(ClientResourceCatalog catalog, string source) => ClientDatasetLoader.Hash(JsonSerializer.SerializeToUtf8Bytes(catalog.GetAll(source)));
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        db.Open(); return db;
    }
    private static void Execute(SqliteConnection db, string sql) { using var query = db.CreateCommand(); query.CommandText = sql; query.ExecuteNonQuery(); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid family migration was accepted."); }
}
