namespace Impact.Server.Persistence.Postgres;

internal static class PostgresArchiveSchema
{
    internal static void InstallBusiness(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE character_asset_state ADD COLUMN IF NOT EXISTS owner_game_instance_id uuid;
            ALTER TABLE character_asset_state ADD COLUMN IF NOT EXISTS archive_saved_sequence bigint NOT NULL DEFAULT 0;
            ALTER TABLE character_asset_state ADD COLUMN IF NOT EXISTS archive_confirmed_sequence bigint NOT NULL DEFAULT 0;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS request_identity_json jsonb;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS payload_sha256 text;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS producer_game_instance_id uuid;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS first_sequence bigint;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS payload_schema_version integer;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS canonicalization_version integer;
            ALTER TABLE character_asset_batches ADD COLUMN IF NOT EXISTS confirmed_utc_ms bigint;
            CREATE INDEX IF NOT EXISTS character_asset_batches_confirmation
                ON character_asset_batches(character_id,owner_epoch,producer_game_instance_id,last_sequence)
                WHERE payload_sha256 IS NOT NULL;
            COMMENT ON COLUMN character_asset_state.owner_game_instance_id IS 'Archive登记的原Game运行归属；不替代token/epoch';
            COMMENT ON COLUMN character_asset_state.archive_saved_sequence IS '当前Game归属已持久化的连续固定资产前缀';
            COMMENT ON COLUMN character_asset_state.archive_confirmed_sequence IS '当前Game明确应用Committed并确认的连续前缀；只据此裁剪';
            COMMENT ON COLUMN character_asset_batches.request_identity_json IS '固定原请求完整值身份；传输Correlation/session不进入此身份';
            COMMENT ON COLUMN character_asset_batches.payload_sha256 IS '版本化规范载荷SHA256；同batch不同内容永远不能复写';
            COMMENT ON COLUMN character_asset_batches.producer_game_instance_id IS '固定原请求生产Game；恢复调用者不得改写';
            COMMENT ON COLUMN character_asset_batches.first_sequence IS '固定提交前缀首序号';
            COMMENT ON COLUMN character_asset_batches.payload_schema_version IS '固定结果载荷版本';
            COMMENT ON COLUMN character_asset_batches.canonicalization_version IS '规范JSON/hash语义版本';
            COMMENT ON COLUMN character_asset_batches.confirmed_utc_ms IS 'Game应用Committed后的明确确认时间；NULL回执不得裁剪';
            """;
        command.ExecuteNonQuery();
        InstallOperations(db, tx);
    }

    internal static void InstallOperations(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS archive_business_operations(
                operation_id uuid PRIMARY KEY,operation_kind text NOT NULL,payload_sha256 text NOT NULL,
                request_json jsonb NOT NULL,result_json jsonb NOT NULL,producer_game_instance_id uuid NOT NULL,
                committed_utc_ms bigint NOT NULL,confirmed_utc_ms bigint);
            CREATE INDEX IF NOT EXISTS archive_business_operations_unconfirmed
                ON archive_business_operations(producer_game_instance_id,committed_utc_ms) WHERE confirmed_utc_ms IS NULL;
            """;
        command.ExecuteNonQuery();
    }
}
