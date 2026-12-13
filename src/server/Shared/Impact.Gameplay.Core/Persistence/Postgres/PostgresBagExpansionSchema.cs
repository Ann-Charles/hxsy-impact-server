namespace Impact.Server.Persistence.Postgres;

public static class PostgresBagExpansionSchema
{
    // Explicit administrative upgrade, never invoked by login or gameplay.
    // No item quantities, instance identities, slots or old containers are rewritten.
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Bag expansion requires the selected PG business target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            ALTER TABLE inventory_containers DROP CONSTRAINT inventory_containers_kind_check;
            ALTER TABLE inventory_containers ADD CONSTRAINT inventory_containers_kind_check CHECK(kind IN (0,1,2,4,5));
            COMMENT ON COLUMN inventory_containers.kind IS '0 ordinary bag, 1 equipment, 2 weapon gem ownership, 5 ordinary bag attachment slots; bank attachment groups are not enabled.';
            """;
        command.ExecuteNonQuery(); tx.Commit();
    }
}
