using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientTreasureIndexFieldTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private static readonly string[] Sources = ["C_TreasureIndex.ini", "T_TreasureIndex_cn.ini"];

    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("treasure-index-fields");
        var path = Path.Combine(temporary.Path, "reference.db");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "ATTACH DATABASE $path AS reference;";
            sql.Parameters.AddWithValue("$path", Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db"));
            sql.ExecuteNonQuery(); sql.Parameters.Clear();
            sql.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables WHERE table_name IN ('C_TreasureIndex.ini','T_TreasureIndex_cn.ini');
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE data_treasure_index AS SELECT * FROM reference.data_treasure_index;
                CREATE TABLE text_treasure_index_cn AS SELECT * FROM reference.text_treasure_index_cn;
                PRAGMA user_version=5;
                PRAGMA application_id=1213748036;
                """;
            sql.ExecuteNonQuery();
            // Exercise legacy migration even after the canonical database has been migrated.
            foreach (var field in ClientSemanticFieldNames.Current.Where(f => Sources.Contains(f.Source)))
            {
                sql.CommandText = "SELECT sql_table,sql_column FROM field_dictionary WHERE source_table=$source AND source_column=$ordinal;";
                sql.Parameters.AddWithValue("$source", field.Source); sql.Parameters.AddWithValue("$ordinal", field.SourceColumn);
                string table, column;
                using (var reader = sql.ExecuteReader()) { reader.Read(); table = reader.GetString(0); column = reader.GetString(1); }
                if (column != $"field_{field.SourceColumn:000}")
                {
                    sql.CommandText = $"ALTER TABLE \"{table}\" RENAME COLUMN \"{column}\" TO \"field_{field.SourceColumn:000}\";";
                    sql.ExecuteNonQuery();
                }
                sql.CommandText = "UPDATE field_dictionary SET sql_column=$name,meaning_status='unknown',evidence=NULL WHERE source_table=$source AND source_column=$ordinal;";
                sql.Parameters.AddWithValue("$name", $"field_{field.SourceColumn:000}");
                sql.ExecuteNonQuery(); sql.Parameters.Clear();
            }
        }
        var catalog = new ClientResourceCatalog(path, Game, Index);
        var before = Sources.ToDictionary(source => source, source => catalog.GetAll(source)
            .Select(row => (row.Id, row.ClientKey, row.ClientId, row.SourceRow, Fields: string.Join('|', row.Fields), row.RawText)).ToArray());
        if (before[Sources[0]].Length != 6093 || before[Sources[1]].Length != 6859)
            throw new InvalidOperationException("Current encyclopedia source rows differ.");
        if (ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources) != 19)
            throw new InvalidOperationException("Encyclopedia semantic rename count differs.");
        foreach (var source in Sources)
            if (!before[source].SequenceEqual(catalog.GetAll(source)
                .Select(row => (row.Id, row.ClientKey, row.ClientId, row.SourceRow, Fields: string.Join('|', row.Fields), row.RawText))))
                throw new InvalidOperationException("Semantic migration changed original encyclopedia data or identities.");
        var migrated = File.ReadAllBytes(path);
        if (ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources) != 0 || !migrated.SequenceEqual(File.ReadAllBytes(path)))
            throw new InvalidOperationException("Encyclopedia migration is not idempotent.");
        var sword = catalog.GetAll(Sources[0]).Where(row => row.Fields[2] == "1").ToArray();
        if (sword.Length != 74 || sword.Any(row => !ushort.TryParse(row.Fields[12], out var threshold) || threshold == 0))
            throw new InvalidOperationException("Sword list no longer demonstrates the missing capability1 gate.");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var sql = db.CreateCommand();
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_TreasureIndex.ini' AND source_column IN (2,7,10,16) AND meaning_status='confirmed';";
            if (Convert.ToInt32(sql.ExecuteScalar()) != 0) throw new InvalidOperationException("Unresolved encyclopedia fields were guessed.");
            sql.CommandText = "UPDATE source_tables SET table_sha256='wrong' WHERE table_name='C_TreasureIndex.ini';";
            sql.ExecuteNonQuery();
        }
        var invalid = File.ReadAllBytes(path);
        try { ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources); throw new InvalidOperationException("Wrong source hash was accepted."); }
        catch (InvalidDataException) { }
        if (!invalid.SequenceEqual(File.ReadAllBytes(path))) throw new InvalidOperationException("Rejected source changed the database.");
        temporary.Complete();
        return Task.CompletedTask;
    }
}
