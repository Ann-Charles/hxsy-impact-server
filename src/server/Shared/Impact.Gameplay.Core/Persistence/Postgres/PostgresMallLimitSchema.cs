namespace Impact.Server.Persistence.Postgres;

public static class PostgresMallLimitSchema
{
    // Narrow explicit additive upgrade, no imports, backups, full-schema audit or runtime restart.
    public static void Install(BusinessRuntimeSettings databases)
    {
        if (!databases.Business.IsPostgres || !databases.Mall.IsPostgres ||
            !ReferenceEquals(databases.Business.Pool, databases.Mall.Pool))
            throw new ArgumentException("商城限购升级要求共用PG业务/商城连接池。");
        using var db = BusinessDatabase.Open(databases.Business); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(current_database() || ':mall-limits:' || @schema,0));";
        command.Parameters.AddWithValue("@schema", databases.Mall.Schema!); command.ExecuteScalar();
        command.Parameters.Clear();
        command.CommandText = $"SET LOCAL search_path TO \"{databases.Mall.Schema}\",pg_catalog;";
        command.ExecuteNonQuery();
        command.CommandText = "SELECT coalesce((SELECT value_json::text FROM mall_configuration WHERE section='purchase-limits-schema-version'),'0');";
        var version = Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        if (version > 1) throw new InvalidDataException("Mall purchase-limit schema is newer than this provider.");
        if (version == 1) { tx.Commit(); return; }
        command.CommandText = Resource("mall-limits-config.sql"); command.ExecuteNonQuery();
        command.CommandText = $"SET LOCAL search_path TO \"{databases.Business.Schema}\",pg_catalog;"; command.ExecuteNonQuery();
        command.CommandText = Resource("mall-limits-business.sql"); command.ExecuteNonQuery();
        // Only descriptions for the four new tables; no all-schema inspection.
        PostgresSchemaComments.InstallMallLimits(db, tx, databases.Business.Schema!, databases.Mall.Schema!);
        MarkInstalled(db, tx, databases.Mall.Schema!);
        tx.Commit();
    }

    internal static void MarkInstalled(BusinessConnection db, BusinessTransaction tx, string schema)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = $"INSERT INTO \"{schema}\".mall_configuration VALUES('purchase-limits-schema-version','1'::jsonb);";
        command.ExecuteNonQuery();
    }

    internal static void InstallCompatibility(BusinessConnection db, BusinessTransaction tx, bool mall)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = Resource(mall ? "mall-limits-config.sql" : "mall-limits-business.sql");
        if (!db.IsPostgres) command.CommandText = command.CommandText.Replace("BIGINT", "INTEGER", StringComparison.Ordinal);
        command.ExecuteNonQuery();
    }
    private static string Resource(string name)
    {
        using var stream = typeof(PostgresMallLimitSchema).Assembly.GetManifestResourceStream("Impact.Server.Persistence.Postgres.Schema." + name)
            ?? throw new InvalidDataException("Missing mall limit schema resource: " + name);
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    }
}
