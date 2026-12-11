namespace Impact.Server.Persistence.Postgres;

public static class PostgresBankSchema
{
    // Explicit stopped-writer administrative upgrade. Existing containers and items are retained.
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Bank requires the selected PG business target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE inventory_containers DROP CONSTRAINT inventory_containers_kind_check;
            ALTER TABLE inventory_containers ADD CONSTRAINT inventory_containers_kind_check CHECK(kind IN (0,1,2,4,5));
            COMMENT ON COLUMN inventory_containers.kind IS '0 bag, 1 equipment, 2 weapon gem ownership, 4 character bank, 5 ordinary bag attachments; account kind12/13 are stored separately by account_bank_state.';
            CREATE TABLE IF NOT EXISTS account_bank_state(
                account_id BIGINT PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
                version BIGINT NOT NULL CHECK(version>=0),
                snapshot_json JSONB NOT NULL);
            """;
        command.ExecuteNonQuery(); tx.Commit();
    }
}
