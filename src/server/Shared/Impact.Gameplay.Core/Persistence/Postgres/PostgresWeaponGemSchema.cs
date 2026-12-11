namespace Impact.Server.Persistence.Postgres;

public static class PostgresWeaponGemSchema
{
    // Explicit stopped-writer upgrade. No gameplay/startup DDL or data rewrite.
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Weapon gem inventory requires the PostgreSQL business target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE inventory_containers DROP CONSTRAINT inventory_containers_kind_check;
            ALTER TABLE inventory_containers ADD CONSTRAINT inventory_containers_kind_check CHECK(kind IN (0,1,2,4,5));
            COMMENT ON COLUMN inventory_containers.kind IS 'Server ownership kind: 0 bag, 1 ordinary equipment, 2 weapon gem; native gem wire cache is separate.';
            """;
        command.ExecuteNonQuery(); tx.Commit();
    }
}
