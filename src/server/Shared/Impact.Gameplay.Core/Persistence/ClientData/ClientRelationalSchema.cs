#if HXSY_SQLITE_COMPATIBILITY
using Microsoft.Data.Sqlite;
#endif

namespace Impact.Server.Persistence.ClientData;

internal sealed record ClientTableLayout(string Source, string Table, string[] Fields,
    IReadOnlyDictionary<int, string> KnownFields, string Evidence, int MinimumSchemaVersion = 3)
{
    public string Projection => string.Join(',', Fields.Select(ClientRelationalSchema.Quote));
}

internal static class ClientRelationalSchema
{
    // Ordinals in this mapping are zero based. Unknown meanings keep their source column number.
    private static readonly IReadOnlyDictionary<string, ClientTableLayout> Layouts = BuildLayouts();

    public static ClientTableLayout Get(string source) => Layouts.TryGetValue(source, out var layout)
        ? layout : throw new InvalidDataException($"Unsupported source layout: {source}");

    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

#if HXSY_SQLITE_COMPATIBILITY
    public static void Create(SqliteConnection connection, SqliteTransaction transaction)
    {
        Execute(connection, transaction, """
            PRAGMA application_id=1213748036;
            PRAGMA user_version=4;
            CREATE TABLE dataset (
                singleton INTEGER PRIMARY KEY CHECK(singleton=1), sample TEXT NOT NULL,
                game_sha256 TEXT NOT NULL CHECK(length(game_sha256)=64),
                packageindex_sha256 TEXT NOT NULL CHECK(length(packageindex_sha256)=64),
                source_summary_json TEXT NOT NULL CHECK(json_valid(source_summary_json)), imported_utc TEXT NOT NULL
            );
            CREATE TABLE source_tables (
                table_name TEXT PRIMARY KEY, table_version TEXT NOT NULL,
                column_count INTEGER NOT NULL CHECK(column_count>0), record_count INTEGER NOT NULL CHECK(record_count>=0),
                table_sha256 TEXT NOT NULL CHECK(length(table_sha256)=64)
            ) WITHOUT ROWID;
            CREATE TABLE source_layouts (
                table_name TEXT PRIMARY KEY REFERENCES source_tables(table_name), encoding TEXT NOT NULL,
                translation_layout_json TEXT CHECK(translation_layout_json IS NULL OR json_valid(translation_layout_json))
            ) WITHOUT ROWID;
            CREATE TABLE field_dictionary (
                source_table TEXT NOT NULL REFERENCES source_tables(table_name), source_column INTEGER NOT NULL,
                sql_table TEXT NOT NULL, sql_column TEXT NOT NULL, meaning_status TEXT NOT NULL,
                evidence TEXT NOT NULL, PRIMARY KEY(source_table,source_column), UNIQUE(sql_table,sql_column)
            ) WITHOUT ROWID;
            """);
        foreach (var layout in Layouts.Values)
        {
            var fields = string.Join(',', layout.Fields.Select(field => $"{Quote(field)} TEXT NOT NULL"));
            var numeric = layout.Source == "C_Item.ini" ? string.Concat(new[]
            {
                "item_type", "required_level", "stack_limit", "initial_durability", "class_mask"
            }.Select(name => $",{Quote(name)} INTEGER GENERATED ALWAYS AS ({UnsignedNumber(name + "_raw")}) VIRTUAL")) : "";
            Execute(connection, transaction,
                $"CREATE TABLE {Quote(layout.Table)} (id INTEGER PRIMARY KEY CHECK(id BETWEEN 0 AND 4294967295)," +
                $"source_row INTEGER NOT NULL UNIQUE CHECK(source_row>=0),{fields}{numeric}," +
                "CHECK(CAST(client_id_raw AS INTEGER)=id)) WITHOUT ROWID;");
        }
        Execute(connection, transaction, """
            CREATE INDEX item_name_index ON item_definitions(name_base);
            CREATE INDEX item_filter_index ON item_definitions(item_type,required_level);
            CREATE INDEX biology_name_index ON biology_definitions(name_base);
            CREATE INDEX mission_name_index ON mission_definitions(name_base);
            CREATE INDEX map_scene_index ON map_definitions(scene_key);
            CREATE INDEX partner_name_index ON partner_definitions(name_base);
            CREATE INDEX item_cn_name_index ON item_text_cn(name);
            CREATE INDEX biology_cn_name_index ON biology_text_cn(name);
            CREATE INDEX mission_cn_name_index ON mission_text_cn(name);
            CREATE INDEX map_cn_name_index ON map_text_cn(name);
            CREATE INDEX partner_cn_name_index ON partner_text_cn(name);
            CREATE VIEW items AS SELECT b.*, t.name AS name_cn, t.description AS description_cn,
                COALESCE(t.name,b.name_base) AS display_name
                FROM item_definitions b LEFT JOIN item_text_cn t ON t.id=b.id;
            CREATE VIEW biology AS SELECT b.*, t.name AS name_cn, COALESCE(t.name,b.name_base) AS display_name
                FROM biology_definitions b LEFT JOIN biology_text_cn t ON t.id=b.id;
            CREATE VIEW missions AS SELECT b.*, t.name AS name_cn, COALESCE(t.name,b.name_base) AS display_name
                FROM mission_definitions b LEFT JOIN mission_text_cn t ON t.id=b.id;
            CREATE VIEW maps AS SELECT b.*, t.name AS name_cn, COALESCE(t.name,b.name_base) AS display_name
                FROM map_definitions b LEFT JOIN map_text_cn t ON t.id=b.id;
            CREATE VIEW partners AS SELECT b.*, t.name AS name_cn, t.title AS title_cn,
                COALESCE(t.name,b.name_base) AS display_name
                FROM partner_definitions b LEFT JOIN partner_text_cn t ON t.id=b.id;
            """);
    }

    private static string UnsignedNumber(string raw)
    {
        var column = Quote(raw);
        // An invalid source value must stay visible in *_raw, not become a fabricated numeric zero.
        return $"CASE WHEN {column}<>'' AND {column} NOT GLOB '*[^0-9]*' AND length({column})<=10 " +
            $"AND CAST({column} AS INTEGER)<=4294967295 THEN CAST({column} AS INTEGER) ELSE NULL END";
    }

#endif
    private static IReadOnlyDictionary<string, ClientTableLayout> BuildLayouts()
    {
        var names = new Dictionary<string, string>
        {
            ["Item"] = "item_definitions",
            ["Biology"] = "biology_definitions",
            ["Mission"] = "mission_definitions",
            ["Node"] = "map_definitions",
            ["Partner"] = "partner_definitions",
            ["MissionList"] = "mission_lists",
            ["Transport"] = "transport_costs",
            ["PartnerGrow"] = "partner_grow",
            ["PartnerTalk"] = "partner_talk",
            ["PartnerMission"] = "partner_missions",
            ["PartnerMemories"] = "partner_memories",
            ["PartnerCombo"] = "partner_combos",
            ["PartnerSoulInfusion"] = "partner_soul_infusion",
            ["EudemonStarAbility"] = "eudemon_star_ability",
            ["EudemonBackground"] = "eudemon_backgrounds",
            ["EudemonCollect"] = "eudemon_collect",
            ["EudemonTalk"] = "eudemon_talk",
            ["EudemonRank"] = "eudemon_ranks",
            ["EudemonBattle"] = "eudemon_battles",
            ["EudemonBattleItem"] = "eudemon_battle_items",
            ["EudemonBattleMap"] = "eudemon_battle_maps",
            ["EudemonBattleMission"] = "eudemon_battle_missions",
            ["EudemonBattleBiology"] = "eudemon_battle_biology",
            ["EudemonBattleSpell"] = "eudemon_battle_spells",
            ["EudemonBattleEnchant"] = "eudemon_battle_enchants",
            ["Spell"] = "spell_definitions",
            ["Enchant"] = "enchant_definitions"
        };
        var known = new Dictionary<string, Dictionary<int, string>>
        {
            ["C_Item.ini"] = new()
            {
                [7] = "name_base",
                [8] = "item_type_raw",
                [13] = "required_level_raw",
                [22] = "effect_ids_raw",
                [27] = "stack_limit_raw",
                [53] = "initial_durability_raw",
                [68] = "class_mask_raw"
            },
            ["C_Biology.ini"] = new() { [5] = "name_base", [6] = "category_raw" },
            ["C_Mission.ini"] = new() { [2] = "name_base" },
            ["C_Node.ini"] = new() { [1] = "name_base", [11] = "scene_key" },
            ["C_Partner.ini"] = new() { [3] = "title_base", [4] = "name_base" },
            ["T_Item_cn.ini"] = new() { [1] = "name", [2] = "description" },
            ["T_Biology_cn.ini"] = new() { [1] = "name" },
            ["T_Mission_cn.ini"] = new() { [1] = "name" },
            ["T_Node_cn.ini"] = new() { [1] = "name" },
            ["T_Partner_cn.ini"] = new() { [1] = "title", [2] = "name" }
        };
        var result = new Dictionary<string, ClientTableLayout>();
        foreach (var (source, count) in ClientDatasetLoader.SupportedTables)
        {
            var translated = source.StartsWith("T_", StringComparison.Ordinal);
            var stem = source[2..].Replace("_cn.ini", "", StringComparison.Ordinal).Replace(".ini", "", StringComparison.Ordinal);
            var table = names[stem];
            if (translated) table = stem switch
            {
                "Item" => "item_text_cn",
                "Biology" => "biology_text_cn",
                "Mission" => "mission_text_cn",
                "Node" => "map_text_cn",
                "Partner" => "partner_text_cn",
                _ => table + "_text_cn"
            };
            var mapped = known.TryGetValue(source, out var existing) ? new Dictionary<int, string>(existing) : [];
            mapped[0] = "client_id_raw";
            var fields = Enumerable.Range(0, count).Select(index => mapped.TryGetValue(index, out var name)
                ? name : $"field_{index + 1:000}").ToArray();
            var evidence = source == "C_Item.ini" ? "docs/history/implementation/character/initial-inventory-data.md" : "docs/history/research/impact/client-world-data.md;docs/history/research/impact/client-data-tables.md";
            var addedSkills = source is "C_Spell.ini" or "C_Enchant.ini";
            if (addedSkills) evidence = "docs/history/research/impact/client-skill-database.md;docs/history/implementation/character/initial-inventory-data.md";
            result.Add(source, new ClientTableLayout(source, table, fields, mapped, evidence, addedSkills ? 4 : 3));
        }
        return result;
    }

#if HXSY_SQLITE_COMPATIBILITY
    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
#endif
}
