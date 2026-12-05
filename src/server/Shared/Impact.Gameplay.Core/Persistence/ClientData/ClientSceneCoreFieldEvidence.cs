#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

internal sealed record ConfirmedSceneCoreField(string Table, string Section, int Ordinal, string Name, string Evidence, int MinimumColumns);

// Only stable prefix slots are shared across the 83/99/115-column patrol layouts.
internal static class ClientSceneCoreFieldEvidence
{
    internal const int BiologyTemplateIndex = 1, PatrolModeIndex = 2, PositionXIndex = 5, PositionYIndex = 6;
    internal const int GlobeVersionIndex = 3, NormalAreaIdIndex = 1, NormalAreaGeometryIndex = 2;
    internal const int AreaXIndex = 1, AreaYIndex = 2, AreaKindIndex = 6;
    internal const int PositionKindIndex = 7, GatewayGeometryIndex = 1, GatewayFirstEventIndex = 2;
    private const string RetreatBasis = "Impact58 SHA21b311448cd9; docs/history/research/impact/ai-retreat-scene-events-20261016.md; ";
    private const string OuterBasis = "Impact58 SHA21b311448cd9; docs/history/research/impact/ai-scene-outer-fields-20261016.md; ";
    private const string Basis = "Impact58 SHA21b311448cd9; docs/history/research/impact/ai-scene-core-field-registration-20261016.md; ";
    private const string ConsumerBasis = "Impact58 SHA21b311448cd9; docs/history/research/impact/scene-field-consumers-registration-20261016.md; ";
    internal static IReadOnlyList<ConfirmedSceneCoreField> Names { get; } = new ConfirmedSceneCoreField[]
    {
        new("scene_biology", "biology", 2, "biology_template_id_raw", Basis + "reader1411FE550 DWORD4 -> consumer140CDB630 Biology lookup", 7),
        new("scene_biology", "biology", 3, "patrol_mode_id_raw", Basis + "reader1411FE550 DWORD8 -> consumer1403C0650 SceneData224 patrol lookup", 7),
        new("scene_biology", "biology", 6, "position_x_raw", Basis + "reader1411FE550 float20 -> consumer1403C0650/1403C5C70/140CDB630 XY", 7),
        new("scene_biology", "biology", 7, "position_y_raw", Basis + "reader1411FE550 float24 -> consumer1403C0650/1403C5C70/140CDB630 XY", 7),
        new("scene_mob_patrol_mode", "mob_patrol_mode", 2, "first_point_x_raw", Basis + "reader1411FDDF0 first point float0 -> consumer1403C0650 XY", 83),
        new("scene_mob_patrol_mode", "mob_patrol_mode", 3, "first_point_y_raw", Basis + "reader1411FDDF0 first point float4 -> consumer1403C0650 XY", 83),
        new("scene_mob_patrol_mode", "mob_patrol_mode", 114, "v5_location_selection_mode_raw", Basis + "reader1411FDDF0 V>=5 16x7 slots then DWORD32; consumer1403C0650 value3 selects patrol point; other values unverified", 115),
        new("scene_globe_data", "globe_data", 4, "format_version_raw", ConsumerBasis + "reader1411FD880 reads V-prefixed source token, parses suffix into SceneData0; downstream readers branch on version", 4),
        new("scene_event_area", "event_area", 2, "position_x_raw", ConsumerBasis + "reader1411FCC90 float4; consumer1403C63E0 resolves NORMAL shape, copies XY into travel point", 9),
        new("scene_event_area", "event_area", 3, "position_y_raw", ConsumerBasis + "reader1411FCC90 float8; consumer1403C63E0 resolves NORMAL shape, copies XY into travel point", 9),
        new("scene_event_area", "event_area", 7, "area_kind_raw", ConsumerBasis + "reader1411FCC90 dispatches GATEWAY/NORMAL/BORN/REVIVE/MUSIC to separate SceneData maps; not an event ID", 9),
        new("scene_normal_area", "normal_area", 2, "normal_area_id_raw", ConsumerBasis + "reader1411FDB00 DWORD4; consumer1403C63E0 matches destination area against record4", 3),
        new("scene_normal_area", "normal_area", 3, "event_area_id_raw", ConsumerBasis + "reader1411FDB00 DWORD8; consumer1403C63E0 uses record8 to query NORMAL geometry in SceneData160", 3),
        new("scene_position", "position", 2, "position_x_raw", ConsumerBasis + "reader1411FE230 float4; consumer14049C200 copies float4/8/12 to transform translation128/132/136", 9),
        new("scene_position", "position", 3, "position_y_raw", ConsumerBasis + "reader1411FE230 float8; consumer14049C200 copies float4/8/12 to transform translation128/132/136", 9),
        new("scene_position", "position", 4, "position_z_raw", ConsumerBasis + "reader1411FE230 float12; consumer14049C200 copies float4/8/12 to transform translation128/132/136", 9),
        new("scene_position", "position", 8, "position_kind_code_raw", OuterBasis + "reader1411FE230 original8 DWORD64; consumer14049C200 compares record64 with purpose50..55 before copying XYZ; original9 is separate text, not kind", 9),
        new("scene_gateway_area", "gateway_area", 2, "event_area_id_raw", OuterBasis + "reader1411FD2E0 stable prefix DWORD4 in all gateway versions; consumer1403C6320/1403D6EC0 through1403C93A0 obtains record4 then queries SceneData128 GATEWAY geometry; separate kind-specific map", 6),
        new("scene_gateway_area", "gateway_area", 3, "first_event_id_raw", RetreatBasis + "reader1411FD2E0 original3 first event ID in V<=1 and V>1 layouts; record64 vector pairs lowDWORD kind/highDWORD eventID, V<=1 implicit kind0; consumer140CDA950 selects first kind0 pair and queries SceneData352 event program by highDWORD; original4 is NOT a common-prefix kind across6/9/13 layouts", 6)
    };

    internal static bool IsCurrent(string game, string index) => game == ClientPlayerAttributeCatalog.CurrentGameSha256
        && index == ClientPlayerAttributeCatalog.CurrentPackageIndexSha256;
    internal static string? For(string game, string index, string table, string section, int count, int at)
        => IsCurrent(game, index) ? Names.FirstOrDefault(field => field.Table == table && field.Section == section
            && field.Ordinal == at + 1 && count >= field.MinimumColumns)?.Evidence : null;
    internal static void Apply(string game, string index, string table, string section, string[] fields)
    {
        if (!IsCurrent(game, index)) return;
        foreach (var field in Names.Where(field => field.Table == table && field.Section == section && fields.Length >= field.MinimumColumns))
            fields[field.Ordinal - 1] = field.Name;
    }

#if HXSY_SQLITE_COMPATIBILITY
    internal static int Refresh(SqliteConnection db, SqliteTransaction tx, string game, string index)
    {
        if (!IsCurrent(game, index)) throw new InvalidDataException("scene-core-field-sample-unavailable");
        using var q = db.CreateCommand(); q.Transaction = tx;
        // Validate every affected archived scene once, before altering any shared physical table.
        var layoutPredicates = Names.GroupBy(field => field.Table).Select((group, i) =>
        {
            q.Parameters.AddWithValue($"$table{i}", group.Key);
            q.Parameters.AddWithValue($"$minimum{i}", group.Min(field => field.MinimumColumns));
            return $"(l.sql_table=$table{i} AND l.column_count >= $minimum{i})";
        }).ToArray();
        q.CommandText = $"""
            SELECT s.table_name,s.table_sha256,p.payload FROM source_tables s
            LEFT JOIN source_payloads p ON p.source_id=s.id
            WHERE EXISTS(SELECT 1 FROM source_layouts l WHERE l.source_id=s.id
                AND ({string.Join(" OR ", layoutPredicates)}));
            """;
        var sources = 0;
        using (var r = q.ExecuteReader()) while (r.Read())
        {
            if (r.IsDBNull(2) || ClientDatasetLoader.Hash((byte[])r[2]) != r.GetString(1))
                throw new InvalidDataException($"scene-core-source-differs: {r.GetString(0)}");
            sources++;
        }
        if (sources == 0) throw new InvalidDataException("scene-core-sources-unavailable");
        var changed = 0;
        foreach (var field in Names)
        {
            q.Parameters.Clear();
            q.CommandText = """
                SELECT d.sql_column FROM field_dictionary d JOIN source_layouts l
                ON l.source_id=d.source_id AND l.section_name=d.section_name AND l.sql_table=d.sql_table
                WHERE d.sql_table=$table AND d.section_name=$section AND d.source_column=$ordinal
                    AND l.column_count >= $minimum;
                """;
            q.Parameters.AddWithValue("$table", field.Table); q.Parameters.AddWithValue("$section", field.Section);
            q.Parameters.AddWithValue("$ordinal", field.Ordinal); q.Parameters.AddWithValue("$minimum", field.MinimumColumns);
            var previous = $"field_{field.Ordinal:000}"; var count = 0;
            using (var r = q.ExecuteReader()) while (r.Read())
            {
                if (r.GetString(0) != previous && r.GetString(0) != field.Name)
                    throw new InvalidDataException($"scene-core-dictionary-conflict: {field.Table}/{field.Ordinal}");
                count++;
            }
            if (count == 0) throw new InvalidDataException($"scene-core-dictionary-unavailable: {field.Table}/{field.Ordinal}");
            q.CommandText = $"PRAGMA table_info({ClientResourceSchema.Quote(field.Table)});";
            var columns = new HashSet<string>(); using (var r = q.ExecuteReader()) while (r.Read()) columns.Add(r.GetString(1));
            if (!columns.Contains(field.Name))
            {
                if (!columns.Contains(previous)) throw new InvalidDataException("scene-core-physical-column-unavailable");
                q.CommandText = $"ALTER TABLE {ClientResourceSchema.Quote(field.Table)} RENAME COLUMN {ClientResourceSchema.Quote(previous)} TO {ClientResourceSchema.Quote(field.Name)};";
                q.ExecuteNonQuery(); changed++;
            }
            q.CommandText = """
                UPDATE field_dictionary SET sql_column=$name,meaning_status='confirmed',evidence=$evidence
                WHERE sql_table=$table AND section_name=$section AND source_column=$ordinal
                    AND source_id IN (SELECT source_id FROM source_layouts WHERE section_name=$section AND column_count >= $minimum);
                """;
            q.Parameters.AddWithValue("$name", field.Name); q.Parameters.AddWithValue("$evidence", field.Evidence);
            if (q.ExecuteNonQuery() != count) throw new InvalidDataException("scene-core-dictionary-count-differs");
        }
        return changed;
    }

    internal static string BiologyTemplateColumn(SqliteConnection db, SqliteTransaction? transaction = null)
    {
        using var q = db.CreateCommand(); q.Transaction = transaction;
        // Shared physical columns are changed atomically across scenes. Resolve through
        // one nonempty layout and the dictionary's source/section/ordinal unique index.
        q.CommandText = """
            SELECT sql_column FROM field_dictionary WHERE source_id=(
                SELECT source_id FROM source_layouts WHERE sql_table='scene_biology' AND column_count>=7 LIMIT 1)
                AND section_name='biology' AND source_column=2;
            """;
        using var r = q.ExecuteReader();
        if (!r.Read()) throw new InvalidDataException("scene-biology-template-column-unavailable");
        var column = r.GetString(0);
        if (column is not ("field_002" or "biology_template_id_raw") || r.Read())
            throw new InvalidDataException("scene-biology-template-column-conflict");
        return ClientResourceSchema.Quote(column);
    }
#endif
}
