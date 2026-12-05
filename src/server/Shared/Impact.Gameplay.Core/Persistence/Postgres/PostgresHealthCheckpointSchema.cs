namespace Impact.Server.Persistence.Postgres;

// Narrow additive schema installation, invoked explicitly before deploying the
// checkpoint receipt consumer. Game startup only checks this prerequisite.
public static class PostgresHealthCheckpointSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("HP checkpoint receipts require a PostgreSQL business target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':health-checkpoints:' || current_schema(),0));";
        command.ExecuteScalar();
        Create(db, tx);
        command.CommandText = Comments(); command.ExecuteNonQuery();
        tx.Commit();
    }

    internal static void Create(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = db.IsPostgres ? CharacterHealthCheckpointReceiptStore.Schema
            : CharacterHealthCheckpointReceiptStore.Schema.Replace("BIGINT", "INTEGER", StringComparison.Ordinal);
        command.ExecuteNonQuery();
    }

    internal static void RequireReady(BusinessDatabaseTarget target)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT to_regclass('character_health_checkpoint_receipts') IS NOT NULL;";
        if (Convert.ToInt64(command.ExecuteScalar()) != 1)
            throw new InvalidDataException("HP checkpoint receipt schema is missing. Run server:health-checkpoints:upgrade before deploying this server; no unsafe HP fallback is available.");
        command.CommandText = "SELECT character_id,checkpoint_incarnation,operation_id,persistence_epoch,revision,fingerprint,committed_hp FROM character_health_checkpoint_receipts LIMIT 0;";
        using var reader = command.ExecuteReader();
    }

    private static string Comments()
    {
        using var stream = typeof(PostgresHealthCheckpointSchema).Assembly.GetManifestResourceStream(
            "Impact.Server.Persistence.Postgres.Schema.comments-health-checkpoints.sql")
            ?? throw new InvalidDataException("HP checkpoint schema comments resource is missing.");
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
}
