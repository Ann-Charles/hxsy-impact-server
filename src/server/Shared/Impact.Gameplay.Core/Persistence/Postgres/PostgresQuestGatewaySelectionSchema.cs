namespace Impact.Server.Persistence.Postgres;

public static class PostgresQuestGatewaySelectionSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Quest gateway selection upgrade requires PostgreSQL.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "LOCK TABLE character_asset_state IN SHARE ROW EXCLUSIVE MODE;";
        command.ExecuteNonQuery();
        command.CommandText = """
            SELECT character_id FROM character_asset_state WHERE owner_token IS NOT NULL
                AND owner_lease_until_utc_ms>(extract(epoch FROM clock_timestamp())*1000)::bigint LIMIT 1;
            """;
        if (command.ExecuteScalar() is { } active)
            throw new InvalidDataException($"Character {active} has an active writer; stop and release it before upgrading gateway selection.");
        Create(db, tx); tx.Commit();
    }
    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE character_scene_event_progress ADD COLUMN IF NOT EXISTS native_gateway_selection text;
            DO $migration$
            BEGIN
                IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='character_scene_event_progress'::regclass
                    AND conname='character_scene_gateway_selection_object') THEN
                    ALTER TABLE character_scene_event_progress ADD CONSTRAINT character_scene_gateway_selection_object
                        CHECK(native_gateway_selection IS NULL OR jsonb_typeof(native_gateway_selection::jsonb)='object');
                END IF;
            END $migration$;
            COMMENT ON COLUMN character_scene_event_progress.native_gateway_selection IS '原生区域确认保留值：规范gateway、原选Node、activationKind和满足角色条件的根分支；随同一场景进度资产批持久化，NULL表示非确认来源。';
            """;
        command.ExecuteNonQuery();
    }
}
