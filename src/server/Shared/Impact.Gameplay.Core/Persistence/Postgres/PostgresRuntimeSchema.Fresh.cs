namespace Impact.Server.Persistence.Postgres;

public static partial class PostgresRuntimeSchema
{
    // Offline initialization is separate from historical SQLite migration and ordinary startup.
    // Both schemas, their initial policies, and both readiness records commit together.
    public static async Task InitializeFreshAsync(PostgresDatabaseOptions options, string businessSchema, string mallSchema)
    {
        if (options.Database is "postgres" or "template0" or "template1")
            throw new ArgumentException("Create a dedicated application database before initialization.");
        ValidateFreshSchema(businessSchema);
        ValidateFreshSchema(mallSchema);
        if (businessSchema == mallSchema) throw new ArgumentException("Business and mall schemas must have different names.");

        await using var target = BusinessDatabaseTarget.Postgres(options, businessSchema);
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        RequireUnusedDatabase(db, tx);

        CreateEmptySchema(db, tx, businessSchema, mall: false);
        PostgresCharacterAssetSchema.Install(db, tx, businessSchema);
        PostgresSchemaComments.Install(db, tx, businessSchema);
        PostgresArchiveSchema.InstallBusiness(db, tx);
        GmQuestRetestStore.Install(db, tx);
        GmOfflineMapMoveStore.Install(db, tx);
        ServerRuntimeConfiguration.InitializeDefaults(db, tx);
        StrengtheningConfiguration.InitializeDefaults(db, tx);
        _ = StrengtheningConfiguration.Load(db, tx);

        CreateEmptySchema(db, tx, mallSchema, mall: true);
        PostgresArchiveSchema.InstallOperations(db, tx);
        ItemMallManagementStore.InitializeMetadata(db, tx);
        ItemMallManagementStore.InitializeConfigurationRows(db, tx);
        PostgresMallLimitSchema.MarkInstalled(db, tx, mallSchema);

        MarkFreshReady(db, tx, businessSchema);
        MarkFreshReady(db, tx, mallSchema);
        tx.Commit();
    }

    private static void ValidateFreshSchema(string schema)
    {
        PostgresDatabaseOptions.ValidateSchema(schema);
        if (schema.StartsWith("pg_", StringComparison.Ordinal) || schema is "public" or "information_schema")
            throw new ArgumentException("Choose a dedicated business/mall schema name outside PostgreSQL's built-in schemas.");
    }

    private static void RequireUnusedDatabase(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            SELECT pg_catalog.pg_advisory_xact_lock(
                pg_catalog.hashtextextended(pg_catalog.current_database() || ':hxsy:init-empty', 0));
            """;
        command.ExecuteNonQuery();
        command.CommandText = """
            SELECT EXISTS(SELECT 1 FROM pg_catalog.pg_namespace
                WHERE nspname NOT IN ('information_schema','public') AND pg_catalog.left(nspname,3)<>'pg_')
                OR EXISTS(SELECT 1 FROM pg_catalog.pg_depend dependency
                    JOIN pg_catalog.pg_namespace schema ON schema.oid=dependency.refobjid
                    WHERE schema.nspname='public' AND dependency.refclassid='pg_catalog.pg_namespace'::regclass)
                OR EXISTS(SELECT 1 FROM pg_catalog.pg_extension WHERE extname<>'plpgsql');
            """;
        if (command.ExecuteScalar() is not (false or 0L))
            throw new InvalidOperationException("PG initialization requires a dedicated unused database. Existing schemas or objects were left untouched.");
    }

    private static void MarkFreshReady(BusinessConnection db, BusinessTransaction tx, string schema)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = $"UPDATE \"{schema}\".runtime_migration SET status='ready',migrated_at=CURRENT_TIMESTAMP WHERE singleton=1 AND status='empty';";
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidDataException("Fresh PG schema readiness marker changed unexpectedly.");
    }
}
