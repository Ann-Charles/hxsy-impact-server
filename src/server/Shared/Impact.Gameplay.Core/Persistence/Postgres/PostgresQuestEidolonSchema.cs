namespace Impact.Server.Persistence.Postgres;

public static class PostgresQuestEidolonSchema
{
    // Explicit stopped-writer upgrade. Zero means a non-key acquisition;
    // the original quest grant source remains in the character reward ledger.
    public static void Install(BusinessDatabaseTarget target)
    {
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "LOCK TABLE character_asset_state IN SHARE ROW EXCLUSIVE MODE;";
        cmd.ExecuteNonQuery();
        cmd.CommandText = """
            SELECT character_id FROM character_asset_state WHERE owner_token IS NOT NULL
                AND owner_lease_until_utc_ms>(extract(epoch FROM clock_timestamp())*1000)::bigint LIMIT 1;
            """;
        // Match the existing profile upgrade's active-lease fence. Historical
        // expired tokens are retained as evidence, never cleared for this DDL.
        if (cmd.ExecuteScalar() is { } active) throw new InvalidDataException($"Character {active} has an active writer; stop and release it before upgrading quest Eidolon sources.");
        cmd.CommandText = """
            ALTER TABLE account_eidolons ADD COLUMN IF NOT EXISTS experience bigint NOT NULL DEFAULT 0 CHECK(experience BETWEEN 0 AND 4294967295);
            ALTER TABLE account_eidolons ADD COLUMN IF NOT EXISTS growth_version bigint NOT NULL DEFAULT 0 CHECK(growth_version>=0);
            DO $migration$
            DECLARE constraint_name text;
            BEGIN
                IF EXISTS(SELECT 1 FROM pg_constraint WHERE conrelid='account_eidolons'::regclass
                    AND conname='account_eidolons_acquisition_source_range') THEN RETURN; END IF;
                FOR constraint_name IN SELECT conname FROM pg_constraint
                    WHERE conrelid='account_eidolons'::regclass AND contype='c'
                    AND pg_get_constraintdef(oid) LIKE '%source_key_id%'
                LOOP EXECUTE format('ALTER TABLE account_eidolons DROP CONSTRAINT %I',constraint_name); END LOOP;
                ALTER TABLE account_eidolons ADD CONSTRAINT account_eidolons_acquisition_source_range
                    CHECK(source_key_id BETWEEN 0 AND 4294967295);
                COMMENT ON COLUMN account_eidolons.source_key_id IS 'Original key item acquisition; zero denotes a non-item quest reward, whose source ledger is retained in the character profile';
            END $migration$;
            """;
        cmd.ExecuteNonQuery(); tx.Commit();
    }
}
