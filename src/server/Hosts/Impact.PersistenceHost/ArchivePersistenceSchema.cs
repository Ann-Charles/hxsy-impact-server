using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;

namespace Impact.PersistenceHost;

// Only the explicitly requested upgrade calls Install. Starting Archive never
// creates tables or rewrites existing receipt identities.
public static class ArchivePersistenceSchema
{
    public const int Revision = 1;
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Archive persistence requires PostgreSQL.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        PostgresArchiveSchema.InstallBusiness(db, tx);
        tx.Commit();
    }

    public static void RequireReady(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new InvalidDataException("Archive cannot fall back to a local SQLite business target.");
        if (!Impact.Server.Persistence.Postgres.PostgresCharacterAssetSchema.IsInstalled(target))
            throw new InvalidDataException("Apply the explicit PG character asset upgrade before enabling Archive persistence.");
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT count(*) FROM information_schema.columns
            WHERE table_schema=current_schema() AND
                ((table_name='character_asset_state' AND column_name IN
                    ('owner_game_instance_id','archive_saved_sequence','archive_confirmed_sequence'))
                OR (table_name='character_asset_batches' AND column_name IN
                    ('request_identity_json','payload_sha256','producer_game_instance_id','first_sequence',
                     'payload_schema_version','canonicalization_version','confirmed_utc_ms')));
            """;
        if (Convert.ToInt32(command.ExecuteScalar()) != 10)
            throw new InvalidDataException("Apply the explicit Archive receipt/owner schema upgrade before enabling persistence.");
        RequireOperationsReady(target);
    }
    public static void InstallOperations(BusinessDatabaseTarget target)
    {
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        PostgresArchiveSchema.InstallOperations(db, tx);
        tx.Commit();
    }
    public static void RequireOperationsReady(BusinessDatabaseTarget target)
    {
        using var db=BusinessDatabase.Open(target,readOnly:true);using var command=db.CreateCommand();
        command.CommandText="SELECT count(*) FROM information_schema.columns WHERE table_schema=current_schema() AND table_name='archive_business_operations' AND column_name IN ('operation_id','operation_kind','payload_sha256','request_json','result_json','producer_game_instance_id','committed_utc_ms','confirmed_utc_ms');";
        if(Convert.ToInt32(command.ExecuteScalar())!=8)throw new InvalidDataException("Apply the explicit Archive business receipt upgrade.");
    }
}
