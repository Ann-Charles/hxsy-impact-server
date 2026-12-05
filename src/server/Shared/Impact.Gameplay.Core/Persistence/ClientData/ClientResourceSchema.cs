using Microsoft.Data.Sqlite;

namespace Impact.Server.Persistence.ClientData;

internal sealed record ClientResourceLayout(string Table, string[] Fields);

internal static class ClientResourceSchema
{
    public const int Version = 5;
    public const int DirectFieldLimit = 256;

    public static IReadOnlyDictionary<string, ClientResourceLayout> Layouts(ClientResourceDataset dataset)
    {
        var result = new Dictionary<string, ClientResourceLayout>(StringComparer.Ordinal);
        foreach (var source in dataset.Sources)
            foreach (var table in source.Tables)
            {
                var fields = Fields(source.Name, table.Columns);
                ClientSemanticFieldNames.Apply(source, dataset, fields);
                ClientSceneCoreFieldEvidence.Apply(dataset.GameSha256, dataset.PackageIndexSha256, table.SqlTable, table.Section, fields);
                if (ClientSceneCollisionFieldEvidence.Applies(dataset.GameSha256, dataset.PackageIndexSha256, table.SqlTable, fields.Length))
                {
                    if (table.SqlTable == "scene_globe_data") fields[4] = ClientSceneCollisionFieldEvidence.Column;
                    else for (var index = 0; index < fields.Length; index++) fields[index] = ClientSceneCollisionFieldEvidence.DynamicColumn(index);
                }
                if (!result.TryGetValue(table.SqlTable, out var previous) || previous.Fields.Length < fields.Length)
                    result[table.SqlTable] = new ClientResourceLayout(table.SqlTable, fields);
            }
        return result;
    }

    public static string[] Fields(string source, int count)
    {
        if (ClientDatasetLoader.SupportedTables.TryGetValue(source, out var expected))
        {
            if (expected != count) throw new InvalidDataException($"Confirmed source column count changed: {source}");
            var fields = ClientRelationalSchema.Get(source).Fields.ToArray();
            fields[0] = "client_key";
            return fields;
        }
        return Enumerable.Range(0, Math.Min(count, DirectFieldLimit)).Select(index => index == 0 ? "client_key" : $"field_{index + 1:000}").ToArray();
    }

    public static void Create(SqliteConnection connection, SqliteTransaction transaction,
        IReadOnlyDictionary<string, ClientResourceLayout> layouts)
    {
        Execute(connection, transaction, """
            PRAGMA application_id=1213748036;
            PRAGMA user_version=5;
            CREATE TABLE dataset (
                id INTEGER PRIMARY KEY AUTOINCREMENT, singleton INTEGER NOT NULL UNIQUE CHECK(singleton=1),
                sample TEXT NOT NULL, game_sha256 TEXT NOT NULL CHECK(length(game_sha256)=64),
                packageindex_sha256 TEXT NOT NULL CHECK(length(packageindex_sha256)=64),
                source_summary_json TEXT NOT NULL CHECK(json_valid(source_summary_json)), imported_utc TEXT NOT NULL
            );
            CREATE TABLE source_tables (
                id INTEGER PRIMARY KEY AUTOINCREMENT, table_name TEXT NOT NULL UNIQUE, kind TEXT NOT NULL,
                virtual_path TEXT, resource_hash TEXT NOT NULL UNIQUE CHECK(length(resource_hash)=16),
                table_version TEXT NOT NULL, column_count INTEGER NOT NULL, record_count INTEGER NOT NULL,
                table_sha256 TEXT NOT NULL CHECK(length(table_sha256)=64), encoding TEXT NOT NULL, scene_key TEXT UNIQUE
            );
            CREATE TABLE source_payloads (
                id INTEGER PRIMARY KEY AUTOINCREMENT, source_id INTEGER NOT NULL UNIQUE REFERENCES source_tables(id),
                payload BLOB NOT NULL
            );
            CREATE TABLE source_layouts (
                id INTEGER PRIMARY KEY AUTOINCREMENT, source_id INTEGER NOT NULL REFERENCES source_tables(id),
                section_name TEXT NOT NULL, sql_table TEXT NOT NULL, table_version TEXT NOT NULL,
                column_count INTEGER NOT NULL, record_count INTEGER NOT NULL,
                translation_layout_json TEXT CHECK(translation_layout_json IS NULL OR json_valid(translation_layout_json)),
                UNIQUE(source_id,section_name)
            );
            CREATE TABLE field_dictionary (
                id INTEGER PRIMARY KEY AUTOINCREMENT, source_id INTEGER NOT NULL REFERENCES source_tables(id),
                source_table TEXT NOT NULL, section_name TEXT NOT NULL, source_column INTEGER NOT NULL,
                sql_table TEXT NOT NULL, sql_column TEXT NOT NULL, meaning_status TEXT NOT NULL, evidence TEXT NOT NULL,
                UNIQUE(source_id,section_name,source_column)
            );
            CREATE TABLE source_extra_fields (
                id INTEGER PRIMARY KEY AUTOINCREMENT, source_id INTEGER NOT NULL REFERENCES source_tables(id),
                section_name TEXT NOT NULL, source_row INTEGER NOT NULL, field_ordinal INTEGER NOT NULL,
                value TEXT NOT NULL, UNIQUE(source_id,section_name,source_row,field_ordinal)
            );
            """);
        foreach (var layout in layouts.Values)
        {
            var fields = string.Join(',', layout.Fields.Select(field => $"{Quote(field)} TEXT NOT NULL"));
            // A short variable-width row keeps SQL NULL in absent columns; empty source fields stay empty TEXT.
            fields = fields.Replace(" TEXT NOT NULL", " TEXT", StringComparison.Ordinal);
            var numeric = layout.Table == "data_item" ? string.Concat(new[]
            {
                "item_type", "required_level", "stack_limit", "initial_durability", "class_mask"
            }.Select(name => $",{Quote(name)} INTEGER GENERATED ALWAYS AS ({UnsignedNumber(name + "_raw")}) VIRTUAL")) : "";
            Execute(connection, transaction,
                $"CREATE TABLE {Quote(layout.Table)} (id INTEGER PRIMARY KEY AUTOINCREMENT," +
                "source_id INTEGER NOT NULL REFERENCES source_tables(id),source_row INTEGER NOT NULL CHECK(source_row>=0)," +
                "section_name TEXT NOT NULL,resource_scene_key TEXT,field_count INTEGER NOT NULL CHECK(field_count>0)," +
                $"entry_key TEXT,value_raw TEXT,raw_text TEXT,{fields}," +
                $"client_id INTEGER GENERATED ALWAYS AS ({UnsignedNumber("client_key")}) VIRTUAL{numeric}," +
                "UNIQUE(source_id,source_row));");
            Execute(connection, transaction,
                $"CREATE INDEX {Quote(layout.Table + "_client_id_idx")} ON {Quote(layout.Table)}(client_id);" +
                $"CREATE INDEX {Quote(layout.Table + "_client_key_idx")} ON {Quote(layout.Table)}(client_key);" +
                $"CREATE INDEX {Quote(layout.Table + "_scene_idx")} ON {Quote(layout.Table)}(resource_scene_key,section_name,source_row);");
        }
        if (layouts.ContainsKey("data_node")) Execute(connection, transaction, """
            CREATE TABLE map_scene_links (
                id INTEGER PRIMARY KEY AUTOINCREMENT, map_row_id INTEGER NOT NULL UNIQUE REFERENCES data_node(id),
                map_client_id INTEGER NOT NULL UNIQUE, scene_source_id INTEGER NOT NULL REFERENCES source_tables(id)
            );
            """);
        foreach (var (name, table, text, description, title) in new[]
        {
            ("items", "data_item", "text_item_cn", true, false),
            ("biology", "data_biology", "text_biology_cn", false, false),
            ("missions", "data_mission", "text_mission_cn", false, false),
            ("maps", "data_node", "text_node_cn", false, false),
            ("partners", "data_partner", "text_partner_cn", false, true)
        })
        {
            if (!layouts.ContainsKey(table)) continue;
            var hasText = layouts.ContainsKey(text);
            string TextColumn(string column) => hasText
                ? $"(SELECT t.{Quote(column)} FROM {Quote(text)} t WHERE t.client_id=b.client_id ORDER BY t.source_row LIMIT 1)"
                : "NULL";
            var cn = TextColumn("name");
            Execute(connection, transaction,
                $"CREATE VIEW {Quote(name)} AS SELECT b.*,{cn} AS name_cn,COALESCE({cn},b.name_base) AS display_name" +
                (description ? $",{TextColumn("description")} AS description_cn" : "") +
                (title ? $",{TextColumn("title")} AS title_cn" : "") + $" FROM {Quote(table)} b;");
            Execute(connection, transaction, $"CREATE INDEX {Quote(table + "_name_idx")} ON {Quote(table)}(name_base);");
            if (hasText) Execute(connection, transaction, $"CREATE INDEX {Quote(text + "_name_idx")} ON {Quote(text)}(name);");
        }
        if (layouts.ContainsKey("data_item")) Execute(connection, transaction,
            "CREATE INDEX data_item_filter_idx ON data_item(item_type,required_level);");
    }

    public static string Quote(string value) => ClientRelationalSchema.Quote(value);

    private static string UnsignedNumber(string name)
    {
        var column = Quote(name);
        return $"CASE WHEN {column}<>'' AND {column} NOT GLOB '*[^0-9]*' AND length({column})<=10 " +
            $"AND CAST({column} AS INTEGER)<=4294967295 THEN CAST({column} AS INTEGER) ELSE NULL END";
    }

    internal static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
