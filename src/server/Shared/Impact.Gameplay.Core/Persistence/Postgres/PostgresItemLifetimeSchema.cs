namespace Impact.Server.Persistence.Postgres;

// Explicit additive schema command; gameplay and Archive startup only verify.
public static class PostgresItemLifetimeSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Item lifetime schema requires PostgreSQL.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':item-lifetimes:' || current_schema(),0));";
        command.ExecuteScalar(); Create(db, tx); tx.Commit();
    }

    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = ItemLifetimePersistence.Schema; command.ExecuteNonQuery();
        if (!db.IsPostgres) return;
        command.CommandText = """
            COMMENT ON TABLE inventory_item_lifetimes IS '背包实例绝对期限；仅由公共资产事务持久化，不从登录或使用时重置';
            COMMENT ON COLUMN inventory_item_lifetimes.instance_id IS '背包实例原始标识，随实例删除级联清理';
            COMMENT ON COLUMN inventory_item_lifetimes.character_id IS '角色资产所有者，与实例联合外键核对';
            COMMENT ON COLUMN inventory_item_lifetimes.expires_utc_seconds IS 'UTC Unix秒绝对截止，Impact DataItem可选位5';
            """;
        command.ExecuteNonQuery();
        command.CommandText = "SELECT CASE WHEN to_regprocedure('advance_character_asset_version()') IS NULL THEN 0 ELSE 1 END;";
        if (Convert.ToInt64(command.ExecuteScalar()) == 1)
        {
            command.CommandText = """
                DROP TRIGGER IF EXISTS character_asset_version ON inventory_item_lifetimes;
                CREATE TRIGGER character_asset_version AFTER INSERT OR UPDATE OR DELETE ON inventory_item_lifetimes
                    FOR EACH ROW EXECUTE FUNCTION advance_character_asset_version();
                """;
            command.ExecuteNonQuery();
        }
    }

    internal static void RequireReady(BusinessDatabaseTarget target)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT instance_id,character_id,expires_utc_seconds FROM inventory_item_lifetimes LIMIT 0;";
        using var reader = command.ExecuteReader();
    }
}
