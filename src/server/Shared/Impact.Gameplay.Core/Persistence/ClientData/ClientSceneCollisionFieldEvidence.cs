#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

public static class ClientSceneCollisionFieldEvidence
{
    public const string Column = "collision_resource_name_raw";
    public const string Evidence = "Impact .58 SHA21b311448cd9: scene globe_data original5 -> SceneQuery string+40 "
        + "at 1411FD880, consumed as SMP filename by 14032D9A0/14032C870; docs/history/implementation/scene/scene-collision-adaptation-20261011.md";
    public static readonly string[] DynamicPrefix = ["client_key", "header_min_half_cell_x_or_mask_raw", "header_max_half_cell_x_or_mask_raw", "header_min_half_cell_y_or_mask_raw", "header_max_half_cell_y_or_mask_raw"];
    internal static string DynamicColumn(int index) => index < DynamicPrefix.Length ? DynamicPrefix[index] : $"blocked_mask_word_{index - 5:000}_raw";
    public const string DynamicEvidence = "Impact .58 SHA21b311448cd9: 1411FB6E0 original1 ID,2/3 half-cell X bounds,4/5 half-cell Y bounds; "
        + "subsequent nonzero row-major mask cells; wrapped physical rows contain continuation mask words in prefix columns; 140F25A30 lookup; docs/history/implementation/scene/scene-collision-adaptation-20261011.md";
    internal static bool Applies(string game, string index, string table, int count) =>
        game == ClientPlayerAttributeCatalog.CurrentGameSha256 && index == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256
        && table is "scene_globe_data" or "scene_dynamic_block" && count >= 5;
#if HXSY_SQLITE_COMPATIBILITY
    public static void Refresh(string path, string game, string index)
    {
        ClientResourceImporter.EnsureOffline(path);
        using var db = ClientDataImporter.Connect(path, SqliteOpenMode.ReadWrite);
        db.DefaultTimeout = 1; ClientDataImporter.ValidateIdentity(db, game, index);
        using var tx = db.BeginTransaction(deferred: false); Refresh(db, tx, game, index); tx.Commit();
    }

    internal static void Refresh(SqliteConnection db, SqliteTransaction tx, string game, string index)
    {
        if (!Applies(game, index, "scene_globe_data", 5)) throw new InvalidDataException("collision-field-sample-unavailable");
        using var q = db.CreateCommand(); q.Transaction = tx;
        q.CommandText = """
            SELECT s.table_name,s.table_sha256,p.payload,d.sql_column FROM source_tables s
            JOIN source_layouts l ON l.source_id=s.id AND l.sql_table='scene_globe_data' AND l.column_count>=5
            JOIN source_payloads p ON p.source_id=s.id
            JOIN field_dictionary d ON d.source_id=s.id AND d.section_name='globe_data' AND d.source_column=5;
            """;
        var count = 0;
        using (var r = q.ExecuteReader())
            while (r.Read())
            {
                if (ClientDatasetLoader.Hash((byte[])r[2]) != r.GetString(1) || r.GetString(3) is not ("field_005" or Column))
                    throw new InvalidDataException($"collision-scene-source-or-field-differs: {r.GetString(0)}");
                count++;
            }
        if (count == 0) return;
        q.CommandText = "PRAGMA table_info(scene_globe_data);";
        var columns = new HashSet<string>();
        using (var r = q.ExecuteReader()) while (r.Read()) columns.Add(r.GetString(1));
        if (!columns.Contains(Column))
        {
            if (!columns.Contains("field_005")) throw new InvalidDataException("collision-scene-field-layout-unavailable");
            q.CommandText = "ALTER TABLE scene_globe_data RENAME COLUMN field_005 TO collision_resource_name_raw;";
            q.ExecuteNonQuery();
        }
        q.CommandText = """
            UPDATE field_dictionary SET sql_column=$column,meaning_status='confirmed',evidence=$evidence
            WHERE sql_table='scene_globe_data' AND section_name='globe_data' AND source_column=5;
            """;
        q.Parameters.AddWithValue("$column", Column); q.Parameters.AddWithValue("$evidence", Evidence); q.ExecuteNonQuery();
        RefreshDynamic(db, tx);
    }
    private static void RefreshDynamic(SqliteConnection db, SqliteTransaction tx)
    {
        using var q = db.CreateCommand(); q.Transaction = tx;
        q.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='scene_dynamic_block';";
        if (Convert.ToInt32(q.ExecuteScalar()) == 0) return;
        q.CommandText = "SELECT s.table_name,s.table_sha256,p.payload FROM source_tables s JOIN source_payloads p ON p.source_id=s.id JOIN source_layouts l ON l.source_id=s.id AND l.sql_table='scene_dynamic_block';";
        using (var r = q.ExecuteReader()) while (r.Read())
            if (ClientDatasetLoader.Hash((byte[])r[2]) != r.GetString(1)) throw new InvalidDataException($"collision-dynamic-source-differs: {r.GetString(0)}");
        q.CommandText = "PRAGMA table_info(scene_dynamic_block);";
        var columns = new HashSet<string>(); using (var r = q.ExecuteReader()) while (r.Read()) columns.Add(r.GetString(1));
        for (var at = 0; at < ClientResourceSchema.DirectFieldLimit; at++)
        {
            var name = DynamicColumn(at); var previous = at == 0 ? "client_key" : $"field_{at + 1:000}";
            if (!columns.Contains(name))
            {
                var initialSemantic = at is > 0 and < 5 ? new[] { "", "half_cell_min_x_raw", "half_cell_max_x_raw", "half_cell_min_y_raw", "half_cell_max_y_raw" }[at]
                    : at >= 5 ? $"blocked_half_cell_{at - 5:000}_raw" : previous;
                if (columns.Contains(initialSemantic)) previous = initialSemantic;
                if (!columns.Contains(previous))
                {
                    if (at >= DynamicPrefix.Length) break;
                    throw new InvalidDataException("collision-dynamic-field-layout-unavailable");
                }
                q.CommandText = $"ALTER TABLE scene_dynamic_block RENAME COLUMN {previous} TO {name};"; q.ExecuteNonQuery();
            }
            q.CommandText = "UPDATE field_dictionary SET sql_column=$column,meaning_status='confirmed',evidence=$evidence WHERE sql_table='scene_dynamic_block' AND section_name='dynamic_block' AND source_column=$ordinal;";
            q.Parameters.Clear(); q.Parameters.AddWithValue("$column", name); q.Parameters.AddWithValue("$evidence", DynamicEvidence); q.Parameters.AddWithValue("$ordinal", at + 1); q.ExecuteNonQuery();
        }
    }

#endif
}
