namespace Impact.Server.Persistence.Postgres;

public static class PostgresQuestClientTriggerSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Quest client-trigger upgrade requires PostgreSQL.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "LOCK TABLE character_asset_state IN SHARE ROW EXCLUSIVE MODE;"; command.ExecuteNonQuery();
        command.CommandText = """
            SELECT character_id FROM character_asset_state WHERE owner_token IS NOT NULL
                AND owner_lease_until_utc_ms>(extract(epoch FROM clock_timestamp())*1000)::bigint LIMIT 1;
            """;
        if (command.ExecuteScalar() is { } active)
            throw new InvalidDataException($"Character {active} has an active writer; release it before upgrading client-trigger outboxes.");
        Create(db, tx); tx.Commit();
    }

    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE character_asset_state ADD COLUMN IF NOT EXISTS pending_client_trigger text;
            DO $migration$
            BEGIN
                IF NOT EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='character_asset_state'::regclass
                    AND conname='character_asset_client_trigger_object') THEN
                    ALTER TABLE character_asset_state ADD CONSTRAINT character_asset_client_trigger_object
                        CHECK(pending_client_trigger IS NULL OR jsonb_typeof(pending_client_trigger::jsonb)='object');
                END IF;
            END $migration$;
            COMMENT ON COLUMN character_asset_state.pending_client_trigger IS '待客户端电影结束回报的单槽任务事件来源：原登记共同根、图游标、回调事件、原token及电影；同角色资产事务写入/消费，重登同场景仅恢复该电影及登记，切图撤回。';
            """;
        command.ExecuteNonQuery();
    }
}
