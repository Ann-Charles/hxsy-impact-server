using Microsoft.Data.Sqlite;
using Impact.Server.Domain;

internal static class MigrationTestSupport
{
    internal const string DropRuntimeConfigurationSql = """
        DROP TRIGGER IF EXISTS server_config_strengthening_settings_INSERT;
        DROP TRIGGER IF EXISTS server_config_strengthening_settings_UPDATE;
        DROP TRIGGER IF EXISTS server_config_strengthening_settings_DELETE;
        DROP TRIGGER IF EXISTS server_config_strengthening_levels_INSERT;
        DROP TRIGGER IF EXISTS server_config_strengthening_levels_UPDATE;
        DROP TRIGGER IF EXISTS server_config_strengthening_levels_DELETE;
        DROP TABLE IF EXISTS server_runtime_settings;
        DROP TABLE IF EXISTS server_config_audit;
        DROP TABLE IF EXISTS experience_reward_audit;
        DROP TABLE IF EXISTS server_config_revision;
        """;
    internal const string DropModulesAfterVersion11Sql = DropRuntimeConfigurationSql + "\n" + """
        DROP TABLE IF EXISTS character_scene_transfers;
        DROP TABLE IF EXISTS character_scene_buffs;
        DROP TABLE IF EXISTS character_item_scene_events;
        DROP TABLE IF EXISTS character_quest_scene_events;
        DROP TABLE IF EXISTS gm_item_grants;
        DROP VIEW IF EXISTS character_currency_summary;
        DROP TABLE IF EXISTS character_currency_balances;
        DROP TABLE IF EXISTS ground_treasures;
        DROP TABLE IF EXISTS monster_reward_receipts;
        DROP TABLE IF EXISTS character_quest_objectives;
        DROP TABLE IF EXISTS character_quest_event_receipts;
        """;

    internal static void RemoveModulesAfterVersion11(SqliteConnection connection)
    {
        CharacterProfileTestSupport.RestoreLegacyLayout(connection);
        using var command = connection.CreateCommand();
        command.CommandText = DropModulesAfterVersion11Sql;
        command.ExecuteNonQuery();
        // Current fixtures may also contain schema14 generated currency projections.
        // Restore their true old layout before asking Initialize to replay migrations.
        command.CommandText = "SELECT name FROM pragma_table_xinfo('character_progress') WHERE hidden=2;";
        var projected = new HashSet<string>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader())
            while (reader.Read()) projected.Add(reader.GetString(0));
        foreach (var currency in CurrentCurrencies.Definitions)
        {
            if (!projected.Contains(currency.FieldName)) continue;
            command.CommandText = $"ALTER TABLE character_progress DROP COLUMN {currency.FieldName};";
            command.ExecuteNonQuery();
        }
    }

    // Legacy fixtures start as current DBs. Remove every later module before lowering
    // user_version so a migration test exercises a real old layout, not duplicate CREATEs.
    internal static void RemoveModulesAfterVersion6(SqliteConnection connection)
    {
        RemoveModulesAfterVersion11(connection);
        using var command = connection.CreateCommand();
        command.CommandText = """
            DROP TABLE character_hotbar_slots;
            DROP TABLE character_locations;
            DROP TABLE eidolon_pending_washes;
            DROP TABLE eidolon_active_leases;
            DROP TABLE character_eidolon_team;
            DROP TABLE eidolon_guardians;
            DROP TABLE account_eidolons;
            DROP TABLE strengthening_operations;
            DROP TABLE character_strengthening_initialization;
            DROP TABLE strengthening_settings;
            DROP TABLE strengthening_levels;
            DROP TABLE strengthening_config_revision;
            ALTER TABLE inventory_items DROP COLUMN strength_level;
            ALTER TABLE inventory_items DROP COLUMN strength_potential;
            ALTER TABLE inventory_items DROP COLUMN strength_multiplier;
            ALTER TABLE inventory_items DROP COLUMN quality_code;
            ALTER TABLE inventory_items DROP COLUMN attribute_quality;
            ALTER TABLE inventory_items DROP COLUMN quality_combo0;
            ALTER TABLE inventory_items DROP COLUMN quality_combo1;
            ALTER TABLE inventory_items DROP COLUMN quality_combo2;
            ALTER TABLE inventory_items DROP COLUMN quality_combo3;
            """;
        command.ExecuteNonQuery();
    }
}
