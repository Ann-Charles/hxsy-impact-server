namespace Impact.Server.Persistence.Postgres;

public static class PostgresCostumeSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Costume schema upgrade requires the PostgreSQL business target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':costumes:' || current_schema(),0));";
        command.ExecuteScalar(); Create(db, tx); HydrateProfileView(db, tx);
        using var stream = typeof(PostgresCostumeSchema).Assembly.GetManifestResourceStream(
            "Impact.Server.Persistence.Postgres.Schema.comments-costume.sql")
            ?? throw new InvalidDataException("PG costume schema comments resource is missing.");
        using var reader = new StreamReader(stream);
        command.CommandText = reader.ReadToEnd();
        command.ExecuteNonQuery(); tx.Commit();
    }
    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        var sql = FashionAbilityPersistence.Schema + ItemEnchantmentPersistence.Schema;
        command.CommandText = db.IsPostgres ? sql : sql.Replace("BIGINT", "INTEGER", StringComparison.Ordinal);
        command.ExecuteNonQuery();
        InstallOwnerTriggers(db, tx);
    }
    internal static void InstallOwnerTriggers(BusinessConnection db, BusinessTransaction tx)
    {
        if (!db.IsPostgres) return;
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT CASE WHEN to_regprocedure('advance_character_asset_version()') IS NULL THEN 0 ELSE 1 END;";
        if (Convert.ToInt64(cmd.ExecuteScalar()) != 1) return;
        foreach (var table in new[] { "character_fashion_state", "character_fashion_abilities", "inventory_enchantments" })
        {
            cmd.CommandText = $"SELECT CASE WHEN to_regclass('{table}') IS NULL THEN 0 ELSE 1 END;";
            if (Convert.ToInt64(cmd.ExecuteScalar()) != 1) continue;
            cmd.CommandText = $"DROP TRIGGER IF EXISTS character_asset_version ON {table}; CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON {table} FOR EACH ROW EXECUTE FUNCTION advance_character_asset_version();";
            cmd.ExecuteNonQuery();
        }
    }
    internal static void RequireReady(BusinessDatabaseTarget target)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT selected_preset,switch_ready_utc_ms FROM character_fashion_state LIMIT 0;";
        using (command.ExecuteReader()) { }
        command.CommandText = "SELECT preset,part,tier,combo_id,pending_combo_id FROM character_fashion_abilities LIMIT 0;";
        using (command.ExecuteReader()) { }
        command.CommandText = "SELECT slot,template_id,combo0,combo1 FROM inventory_enchantments LIMIT 0;";
        using (command.ExecuteReader()) { }
    }

    internal static void HydrateProfileView(BusinessConnection db, BusinessTransaction tx)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = db.IsPostgres
            ? "SELECT pg_get_viewdef(oid,true) FROM pg_class WHERE oid=to_regclass('character_profile_snapshots') AND relkind='v';"
            : "SELECT sql FROM sqlite_master WHERE type='view' AND name='character_profile_snapshots';";
        if (cmd.ExecuteScalar() is not string definition || definition.Contains("character_fashion_abilities", StringComparison.Ordinal)) return;
        var select = db.IsPostgres ? definition.Trim().TrimEnd(';') : definition[(definition.IndexOf(" AS", StringComparison.OrdinalIgnoreCase) + 3)..].Trim().TrimEnd(';');
        string state = db.IsPostgres ? """
            jsonb_build_object('SelectedPreset',COALESCE((SELECT selected_preset FROM character_fashion_state WHERE character_id=b.character_id),0),
            'SwitchReadyUtcMs',COALESCE((SELECT switch_ready_utc_ms FROM character_fashion_state WHERE character_id=b.character_id),0),
            'Entries',COALESCE((SELECT jsonb_agg(jsonb_build_object('Preset',preset,'Part',part,'Tier',tier,'ComboId',combo_id,
            'PendingComboId',pending_combo_id) ORDER BY preset,part,tier) FROM character_fashion_abilities WHERE character_id=b.character_id),'[]'::jsonb))
            """ : """
            json_object('SelectedPreset',COALESCE((SELECT selected_preset FROM character_fashion_state WHERE character_id=b.character_id),0),
            'SwitchReadyUtcMs',COALESCE((SELECT switch_ready_utc_ms FROM character_fashion_state WHERE character_id=b.character_id),0),
            'Entries',json(COALESCE((SELECT json_group_array(json_object('Preset',preset,'Part',part,'Tier',tier,'ComboId',combo_id,
            'PendingComboId',pending_combo_id)) FROM (SELECT * FROM character_fashion_abilities WHERE character_id=b.character_id ORDER BY preset,part,tier)),'[]')))
            """;
        cmd.CommandText = db.IsPostgres ? $"CREATE OR REPLACE VIEW character_profile_snapshots AS SELECT b.character_id,jsonb_set(b.profile_json,'{{FashionAbilities}}',{state}) AS profile_json FROM ({select}) b;"
            : $"DROP VIEW character_profile_snapshots; CREATE VIEW character_profile_snapshots AS SELECT b.character_id,json_set(b.profile_json,'$.FashionAbilities',json({state})) AS profile_json FROM ({select}) b;";
        cmd.ExecuteNonQuery();
    }
}
