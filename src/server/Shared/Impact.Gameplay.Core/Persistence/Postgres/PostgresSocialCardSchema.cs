namespace Impact.Server.Persistence.Postgres;

public static class PostgresSocialCardSchema
{
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres) throw new ArgumentException("Cards and guardians require the selected business PG target.");
        PostgresRuntimeSchema.RequireReady(target);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS account_card_state(
              account_id BIGINT PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,state_json JSONB NOT NULL);
            CREATE TABLE IF NOT EXISTS guardian_members(character_id BIGINT PRIMARY KEY REFERENCES characters(id) ON DELETE CASCADE);
            CREATE TABLE IF NOT EXISTS guardian_links(
              character_low BIGINT NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
              character_high BIGINT NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
              inviter BIGINT NOT NULL REFERENCES characters(id),accepted BOOLEAN NOT NULL,
              expires_utc_ms BIGINT NOT NULL CHECK(expires_utc_ms>=0),bond BIGINT NOT NULL CHECK(bond BETWEEN 0 AND 4294967295),
              PRIMARY KEY(character_low,character_high),CHECK(character_low<character_high),CHECK(inviter IN(character_low,character_high)));
            CREATE INDEX IF NOT EXISTS guardian_links_high_idx ON guardian_links(character_high);
            """;
        command.ExecuteNonQuery(); tx.Commit();
    }
}
