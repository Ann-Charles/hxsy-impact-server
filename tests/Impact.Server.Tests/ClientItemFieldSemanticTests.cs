using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientItemFieldSemanticTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private static readonly string[] Sources = ["C_Item.ini", "C_ItemMall.ini", "C_Store.ini"];
    private static readonly int[] ItemColumns = [3, 4, 26, 27, 29, 30, 33, 34, 35, 36, 37, 39, 40,
        47, 48, 49, 50, 51, 55, 57, 58, 59, 60, 61, 63, 64, 65, 66, 68];

    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("item-field-semantics");
        var path = Path.Combine(temporary.Path, "reference.db");
        using (var db = Open(path))
        {
            using var sql = db.CreateCommand();
            sql.CommandText = "ATTACH DATABASE $reference AS reference;";
            sql.Parameters.AddWithValue("$reference", Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db"));
            sql.ExecuteNonQuery(); sql.Parameters.Clear();
            sql.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables
                    WHERE table_name IN ('C_Item.ini','C_ItemMall.ini','C_Store.ini');
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE data_item AS SELECT * FROM reference.data_item WHERE client_id IN (10002,10389,10534,21599);
                CREATE TABLE data_item_mall AS SELECT * FROM reference.data_item_mall WHERE client_id IN (43332,61053);
                CREATE TABLE data_store AS SELECT * FROM reference.data_store WHERE client_id IN (1,151,514);
                PRAGMA user_version=5; PRAGMA application_id=1213748036;
                """;
            sql.ExecuteNonQuery();
            // Exercise an old snapshot even after the canonical database has migrated.
            foreach (var source in Sources)
            {
                sql.CommandText = "SELECT source_column,sql_table,sql_column FROM field_dictionary WHERE source_table=$source ORDER BY source_column;";
                sql.Parameters.AddWithValue("$source", source);
                var fields = new List<(int Column, string Table, string Name)>();
                using (var reader = sql.ExecuteReader())
                    while (reader.Read()) fields.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
                sql.Parameters.Clear();
                foreach (var field in fields.Where(field => source == "C_Store.ini"
                    ? field.Column >= 4 && (field.Column % 3 is 0 or 1) : ItemColumns.Contains(field.Column)))
                {
                    var previous = $"field_{field.Column:000}";
                    if (field.Name != previous)
                    {
                        sql.CommandText = $"ALTER TABLE {field.Table} RENAME COLUMN {field.Name} TO {previous};";
                        sql.ExecuteNonQuery();
                    }
                    sql.CommandText = "UPDATE field_dictionary SET sql_column=$name,meaning_status='unverified',evidence='fixture old snapshot' WHERE source_table=$source AND source_column=$column;";
                    sql.Parameters.AddWithValue("$name", previous);
                    sql.Parameters.AddWithValue("$source", source);
                    sql.Parameters.AddWithValue("$column", field.Column);
                    sql.ExecuteNonQuery(); sql.Parameters.Clear();
                }
            }
        }
        var resources = new ClientResourceCatalog(path, Game, Index);
        var before = Sources.ToDictionary(source => source, source => resources.GetAll(source)
            .Select(row => (row.Id, row.ClientKey, row.SourceRow, Fields: string.Join('|', row.Fields))).ToArray());
        VerifyFreshImport(Path.Combine(temporary.Path, "imported.db"), path, resources);
        if (ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources) != 138)
            throw new InvalidOperationException("Shared item/shop migration did not name exactly the confirmed 138 columns.");
        var bytes = File.ReadAllBytes(path);
        if (ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources) != 0 || !bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
            throw new InvalidOperationException("Repeated scoped item migration changed the database.");
        foreach (var source in Sources)
            if (!before[source].SequenceEqual(resources.GetAll(source)
                .Select(row => (row.Id, row.ClientKey, row.SourceRow, Fields: string.Join('|', row.Fields)))))
                throw new InvalidOperationException("Item/shop semantic DDL changed original fields or identities.");
        using (var db = Open(path))
        {
            using var sql = db.CreateCommand();
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Store.ini' AND source_column>=5 AND source_column%3=2 AND meaning_status='unverified' AND sql_column GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 40) throw new InvalidOperationException("Skipped goods fields were given invented meanings.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table IN ('C_Item.ini','C_ItemMall.ini') AND source_column IN (5,6,7,24,25,31,38,52,53,56,62,67) AND meaning_status='unverified' AND sql_column GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 24) throw new InvalidOperationException("Opaque item fields were promoted without evidence.");
            foreach (var field in ClientSemanticFieldNames.Current.Where(field => Sources.Take(2).Contains(field.Source)
                && ItemColumns.Contains(field.SourceColumn)))
            {
                sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table=$source AND source_column=$column AND sql_column=$name AND meaning_status='confirmed' AND evidence LIKE '%game.bin SHA256=' || $game || '%';";
                sql.Parameters.AddWithValue("$source", field.Source);
                sql.Parameters.AddWithValue("$column", field.SourceColumn);
                sql.Parameters.AddWithValue("$name", field.Name);
                sql.Parameters.AddWithValue("$game", Game);
                if ((long)sql.ExecuteScalar()! != 1) throw new InvalidOperationException("Confirmed item name lacks source-bound evidence.");
                sql.Parameters.Clear();
            }
            // A later source conflict must roll back earlier item DDL and metadata together.
            sql.CommandText = """
                ALTER TABLE data_item RENAME COLUMN lifetime_unit_raw TO field_026;
                UPDATE field_dictionary SET sql_column='field_026' WHERE source_table='C_Item.ini' AND source_column=26;
                ALTER TABLE data_store RENAME COLUMN goods_40_quantity_raw TO conflicting_quantity;
                UPDATE field_dictionary SET sql_column='conflicting_quantity' WHERE source_table='C_Store.ini' AND source_column=123;
                """;
            sql.ExecuteNonQuery();
        }
        try { ClientSemanticFieldNames.RefreshSources(path, Game, Index, Sources); throw new InvalidOperationException("Conflicting goods mapping was accepted."); }
        catch (InvalidDataException) { }
        using (var db = Open(path))
        {
            using var sql = db.CreateCommand();
            sql.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_table='C_Item.ini' AND source_column=26;";
            if ((string?)sql.ExecuteScalar() != "field_026") throw new InvalidOperationException("An earlier item rename escaped atomic rollback.");
        }
        temporary.Complete();
        return Task.CompletedTask;
    }

    private static SqliteConnection Open(string path)
    {
        var db = new SqliteConnection($"Data Source={path};Pooling=False");
        db.Open(); return db;
    }

    private static void VerifyFreshImport(string importedPath, string fixturePath, ClientResourceCatalog fixture)
    {
        var sources = new List<ClientResourceSource>();
        using (var db = Open(fixturePath))
            foreach (var name in Sources.Take(2))
            {
                using var sql = db.CreateCommand();
                sql.CommandText = "SELECT p.payload,s.table_sha256,s.encoding,s.resource_hash FROM source_tables s JOIN source_payloads p ON p.source_id=s.id WHERE s.table_name=$name;";
                sql.Parameters.AddWithValue("$name", name);
                using var reader = sql.ExecuteReader();
                if (!reader.Read()) throw new InvalidOperationException("Item source archive missing.");
                var payload = (byte[])reader[0];
                var hash = reader.GetString(1);
                var encoding = reader.GetString(2);
                sources.Add(new(name, "data", "data/db/" + name, reader.GetString(3), hash, encoding, null,
                    payload, ClientResourceDatasetLoader.Parse(name, "data", payload, encoding)));
            }
        // Use current archived bytes through the real parser/importer, rather than copying
        // an already migrated schema. The source scope is only these two item tables.
        ClientResourceImporter.Publish(importedPath, new("item-semantic-import", Game, Index, "{}", sources, []));
        if (ClientSemanticFieldNames.RefreshSources(importedPath, Game, Index, Sources.Take(2).ToArray()) != 0)
            throw new InvalidOperationException("Fresh item import still requires semantic DDL.");
        var imported = new ClientResourceCatalog(importedPath, Game, Index);
        foreach (var source in Sources.Take(2))
            foreach (var row in fixture.GetAll(source))
            {
                var actual = imported.GetByClientKey(source, row.ClientKey);
                if (actual.Count != 1 || actual[0].ClientId != row.ClientId || actual[0].SourceRow != row.SourceRow
                    || !actual[0].Fields.SequenceEqual(row.Fields))
                    throw new InvalidOperationException("Fresh item import changed native keys, ordinals or values.");
            }
    }
}
