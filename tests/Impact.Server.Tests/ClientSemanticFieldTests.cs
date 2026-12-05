using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ClientSemanticFieldTests
{
    private const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("semantic-field-tests");
        var path = Path.Combine(temporary.Path, "reference.db");
        var original = Path.GetFullPath("work/runtime/sqlite/impact_client_18_0_1_58.db");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "ATTACH DATABASE $path AS reference;";
            // This native SQLite build does not enable URI filenames for ATTACH. Every
            // reference-qualified statement below is SELECT; all DDL targets the fixture.
            sql.Parameters.AddWithValue("$path", original);
            sql.ExecuteNonQuery(); sql.Parameters.Clear();
            sql.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables
                    WHERE table_name IN ('C_Level.ini','C_Spell.ini','C_SpellFormula.ini','T_Spell_cn.ini',
                        'C_Item.ini','C_ItemMall.ini','C_ItemCombo.ini','T_ItemCombo_cn.ini','C_Enchant.ini','T_Enchant_cn.ini','T_ItemMall_cn.ini','C_Biology.ini','C_Ai.ini','C_Parameter.ini','C_DropItem.ini',
                        'C_AdventureRoad.ini','C_TreasureIndex.ini','T_TreasureIndex_cn.ini','C_ItemMallEnchant.ini','C_Store.ini','C_Mission.ini',
                        'C_MissionList.ini','C_PartnerMission.ini','C_EudemonBattleMission.ini','C_SeasonPassMission.ini','C_Dialogue.ini','T_Dialogue_cn.ini','T_Mission_cn.ini',
                        'C_EquipmentLevel.ini','C_EquipSet.ini');
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE data_level AS SELECT * FROM reference.data_level ORDER BY id LIMIT 2;
                CREATE TABLE data_mission AS SELECT * FROM reference.data_mission ORDER BY id LIMIT 2;
                CREATE TABLE data_mission_list AS SELECT * FROM reference.data_mission_list ORDER BY id LIMIT 2;
                CREATE TABLE data_partner_mission AS SELECT * FROM reference.data_partner_mission ORDER BY id LIMIT 2;
                CREATE TABLE data_eudemon_battle_mission AS SELECT * FROM reference.data_eudemon_battle_mission ORDER BY id LIMIT 2;
                CREATE TABLE data_season_pass_mission AS SELECT * FROM reference.data_season_pass_mission ORDER BY id LIMIT 2;
                CREATE TABLE data_dialogue AS SELECT * FROM reference.data_dialogue ORDER BY id LIMIT 2;
                CREATE TABLE text_dialogue_cn AS SELECT * FROM reference.text_dialogue_cn ORDER BY id LIMIT 2;
                CREATE TABLE text_mission_cn AS SELECT * FROM reference.text_mission_cn ORDER BY id LIMIT 2;
                CREATE TABLE data_biology AS SELECT * FROM reference.data_biology ORDER BY id LIMIT 2;
                CREATE TABLE data_ai AS SELECT * FROM reference.data_ai ORDER BY id LIMIT 2;
                CREATE TABLE data_parameter AS SELECT * FROM reference.data_parameter ORDER BY id LIMIT 2;
                CREATE TABLE data_drop_item AS SELECT * FROM reference.data_drop_item ORDER BY id LIMIT 2;
                CREATE TABLE data_adventure_road AS SELECT * FROM reference.data_adventure_road ORDER BY id LIMIT 2;
                CREATE TABLE data_treasure_index AS SELECT * FROM reference.data_treasure_index ORDER BY id LIMIT 2;
                CREATE TABLE text_treasure_index_cn AS SELECT * FROM reference.text_treasure_index_cn ORDER BY id LIMIT 2;
                CREATE TABLE data_spell AS SELECT * FROM reference.data_spell ORDER BY id LIMIT 2;
                CREATE TABLE data_spell_formula AS SELECT * FROM reference.data_spell_formula ORDER BY id LIMIT 2;
                CREATE TABLE text_spell_cn AS SELECT * FROM reference.text_spell_cn ORDER BY id LIMIT 2;
                CREATE TABLE data_item AS SELECT * FROM reference.data_item ORDER BY id LIMIT 2;
                CREATE TABLE data_equipment_level AS SELECT * FROM reference.data_equipment_level ORDER BY id LIMIT 2;
                CREATE TABLE data_equip_set AS SELECT * FROM reference.data_equip_set ORDER BY id LIMIT 2;
                CREATE TABLE data_store AS SELECT * FROM reference.data_store ORDER BY id LIMIT 2;
                CREATE TABLE data_item_mall AS SELECT * FROM reference.data_item_mall ORDER BY id LIMIT 2;
                CREATE TABLE data_item_combo AS SELECT * FROM reference.data_item_combo ORDER BY id LIMIT 2;
                CREATE TABLE text_item_combo_cn AS SELECT * FROM reference.text_item_combo_cn ORDER BY id LIMIT 2;
                CREATE TABLE data_enchant AS SELECT * FROM reference.data_enchant ORDER BY id LIMIT 2;
                CREATE TABLE data_item_mall_enchant AS SELECT * FROM reference.data_item_mall_enchant ORDER BY id LIMIT 2;
                CREATE TABLE text_enchant_cn AS SELECT * FROM reference.text_enchant_cn ORDER BY id LIMIT 2;
                CREATE TABLE text_item_mall_cn AS SELECT * FROM reference.text_item_mall_cn ORDER BY id LIMIT 2;
                ALTER TABLE data_item RENAME COLUMN icon_reference_raw TO field_002;
                ALTER TABLE data_item_mall RENAME COLUMN icon_reference_raw TO field_002;
                UPDATE field_dictionary SET sql_column='field_002'
                    WHERE source_table IN ('C_Item.ini','C_ItemMall.ini') AND source_column=2;
                PRAGMA user_version=5;
                PRAGMA application_id=1213748036;
                """;
            sql.ExecuteNonQuery();
        }
        // Retain a resource array before DDL; catalog reconstructs exactly the same ordinal
        // values from the renamed dictionary afterwards, independent of physical SQL names.
        var catalog = new ClientResourceCatalog(path, Game, Index);
        var before = catalog.GetAll("C_Level.ini").Select(r => (r.Id, r.ClientKey, Fields: string.Join('|', r.Fields))).ToArray();
        var itemBefore = ClientSemanticFieldNames.Current.Select(f => f.Source).Distinct()
            .ToDictionary(source => source, source => catalog.GetAll(source)
                .Select(r => (r.Id, r.ClientKey, Fields: string.Join('|', r.Fields))).ToArray());
        var changed = ClientSemanticFieldNames.Refresh(path, Game, Index);
        if (changed < 0 || changed > ClientSemanticFieldNames.Current.Count) throw new InvalidOperationException("Semantic rename count differs.");
        var migratedBytes = File.ReadAllBytes(path);
        if (ClientSemanticFieldNames.Refresh(path, Game, Index) != 0) throw new InvalidOperationException("Semantic rename is not idempotent.");
        if (!migratedBytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
            throw new InvalidOperationException("Repeated semantic refresh rewrote the migrated database.");
        var after = catalog.GetAll("C_Level.ini").Select(r => (r.Id, r.ClientKey, Fields: string.Join('|', r.Fields))).ToArray();
        if (!before.SequenceEqual(after)) throw new InvalidOperationException("Semantic rename changed resource values or row identities.");
        foreach (var source in ClientSemanticFieldNames.Current.Select(f => f.Source).Distinct())
        {
            var migrated = catalog.GetAll(source);
            if (!migrated.Select(r => (r.Id, r.ClientKey, Value: string.Join('|', r.Fields)))
                .SequenceEqual(itemBefore[source]))
                throw new InvalidOperationException("Item migration changed original fields: " + source);
        }
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var sql = db.CreateCommand();
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE meaning_status='confirmed' AND sql_column GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 0) throw new InvalidOperationException("Confirmed columns remain anonymous.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table IN ('C_Item.ini','C_ItemMall.ini') AND source_column=2 AND sql_column='icon_reference_raw' AND meaning_status='confirmed';";
            if ((long)sql.ExecuteScalar()! != 2) throw new InvalidOperationException("Shared item icon semantics were not migrated together.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_ItemMallEnchant.ini' AND meaning_status='confirmed' AND (source_column BETWEEN 10 AND 37 OR source_column=42) AND sql_column NOT GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 29) throw new InvalidOperationException("Shared mall effect command columns were not migrated together.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_ItemCombo.ini' AND source_column BETWEEN 17 AND 20 AND meaning_status='unverified' AND sql_column GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 4) throw new InvalidOperationException("Opaque additional combo fields were named by guesswork.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Parameter.ini' AND source_column=3 AND meaning_status='unverified' AND sql_column='field_003';";
            if ((long)sql.ExecuteScalar()! != 1) throw new InvalidOperationException("A text layout alone was promoted to parameter business semantics.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_DropItem.ini' AND source_column IN (3,4,5,6,7,8,9,11) AND meaning_status='unverified' AND sql_column GLOB 'field_[0-9]*';";
            if ((long)sql.ExecuteScalar()! != 8) throw new InvalidOperationException("Opaque drop headers or skipped fields were named by guesswork.");
            sql.CommandText = "SELECT count(*) FROM field_dictionary WHERE source_table='C_Spell.ini' AND source_column=3 AND sql_column='cast_preparation_action_id_raw' AND meaning_status='confirmed';";
            if ((long)sql.ExecuteScalar()! != 1) throw new InvalidOperationException("Confirmed preparation action mapping was not published.");
            // Force a later conflict: an earlier rename must roll back with it.
            // Spell refresh now repairs stale semantic status from sample-bound
            // evidence; corrupting that status alone is no longer a conflict.
            sql.CommandText = "ALTER TABLE data_level RENAME COLUMN normal_experience_threshold_raw TO field_002; " +
                "UPDATE field_dictionary SET sql_column='field_002' WHERE source_table='C_Level.ini' AND source_column=2; " +
                "ALTER TABLE text_spell_cn RENAME COLUMN name TO conflicting_name; " +
                "UPDATE field_dictionary SET sql_column='conflicting_name' WHERE source_table='T_Spell_cn.ini' AND source_column=2;";
            sql.ExecuteNonQuery();
        }
        try { ClientSemanticFieldNames.Refresh(path, Game, Index); throw new InvalidOperationException("Conflicting mapping was renamed."); }
        catch (InvalidDataException) { }
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var sql = db.CreateCommand();
            sql.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_table='C_Level.ini' AND source_column=2;";
            if ((string?)sql.ExecuteScalar() != "field_002") throw new InvalidOperationException("Partial DDL escaped rollback.");
        }
        try { ClientSemanticFieldNames.Refresh(path, new string('0', 64), Index); throw new InvalidOperationException("Wrong sample was accepted."); }
        catch (InvalidDataException) { }
        temporary.Complete();
        return Task.CompletedTask;
    }
}
