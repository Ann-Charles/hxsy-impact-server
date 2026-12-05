using System.Security.Cryptography;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

// HP and its acknowledgement identity commit in one caller-owned transaction.
// One latest receipt per checkpoint incarnation; another incarnation never
// overwrites a retired owner's unresolved receipt.
internal static class CharacterHealthCheckpointReceiptStore
{
    internal const string Schema = """
        CREATE TABLE IF NOT EXISTS character_health_checkpoint_receipts(
            character_id BIGINT NOT NULL REFERENCES characters(id) ON DELETE CASCADE,
            checkpoint_incarnation TEXT NOT NULL CHECK(length(checkpoint_incarnation)=32),
            operation_id TEXT NOT NULL CHECK(length(operation_id)=32),
            persistence_epoch BIGINT NOT NULL CHECK(persistence_epoch>=0),
            revision BIGINT NOT NULL CHECK(revision>=0),
            fingerprint TEXT NOT NULL CHECK(length(fingerprint)=64),
            committed_hp BIGINT NOT NULL CHECK(committed_hp BETWEEN 0 AND 4294967295),
            PRIMARY KEY(character_id,checkpoint_incarnation));
        """;

    internal static string Fingerprint(PlayerHealthCheckpoint.PendingHealth value, PlayerRuntimeHealth health,
        PlayerCombatCacheSnapshot? cache) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Format = 1, value.Owner.AccountId, value.Owner.CharacterId, value.Owner.Incarnation,
            value.OperationId, value.PersistenceEpoch, value.Revision, value.PersistedHp, Health = health, Cache = cache
        })));

    internal static bool HasCommitted(BusinessConnection db, BusinessTransaction tx,
        PlayerHealthCheckpoint.PendingHealth value, string fingerprint)
        => HasCommitted(db, tx, value.Owner.CharacterId, Fixed(value, fingerprint));

    internal static ArchiveFinalHealthValue Fixed(PlayerHealthCheckpoint.PendingHealth value, string fingerprint)
        => new(value.Owner.Incarnation, value.OperationId, value.PersistenceEpoch, value.Revision, value.Health.CurrentHp, fingerprint);

    internal static bool HasCommitted(BusinessConnection db, BusinessTransaction tx, long character, ArchiveFinalHealthValue value)
    {
        using var command = Command(db, tx, character, value);
        command.CommandText = """
            SELECT persistence_epoch,revision,fingerprint,committed_hp FROM character_health_checkpoint_receipts
            WHERE character_id=@character AND checkpoint_incarnation=@incarnation AND operation_id=@operation;
            """;
        using var row = command.ExecuteReader();
        if (!row.Read()) return false;
        if (row.GetInt64(0) != value.PersistenceEpoch || row.GetInt64(1) != value.Revision
            || row.GetString(2) != value.Fingerprint || row.GetInt64(3) != value.CurrentHp)
            throw new InvalidDataException("HP checkpoint operation identity has a different durable payload.");
        return true;
    }

    internal static void Record(BusinessConnection db, BusinessTransaction tx,
        PlayerHealthCheckpoint.PendingHealth value, string fingerprint)
        => Record(db, tx, value.Owner.CharacterId, Fixed(value, fingerprint));

    internal static void Record(BusinessConnection db, BusinessTransaction tx, long character, ArchiveFinalHealthValue value)
    {
        using var command = Command(db, tx, character, value);
        command.CommandText = """
            INSERT INTO character_health_checkpoint_receipts(character_id,checkpoint_incarnation,operation_id,
                persistence_epoch,revision,fingerprint,committed_hp)
            VALUES(@character,@incarnation,@operation,@epoch,@revision,@fingerprint,@hp)
            ON CONFLICT(character_id,checkpoint_incarnation) DO UPDATE SET
                operation_id=excluded.operation_id,persistence_epoch=excluded.persistence_epoch,
                revision=excluded.revision,fingerprint=excluded.fingerprint,committed_hp=excluded.committed_hp
            WHERE character_health_checkpoint_receipts.persistence_epoch<excluded.persistence_epoch
                OR (character_health_checkpoint_receipts.persistence_epoch=excluded.persistence_epoch
                    AND character_health_checkpoint_receipts.revision<excluded.revision);
            """;
        command.Parameters.AddWithValue("@epoch", value.PersistenceEpoch);
        command.Parameters.AddWithValue("@revision", value.Revision);
        command.Parameters.AddWithValue("@fingerprint", value.Fingerprint);
        command.Parameters.AddWithValue("@hp", (long)value.CurrentHp);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidDataException("HP checkpoint receipt is newer than the attempted observation.");
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, ArchiveFinalHealthValue value)
    {
        if (value.OperationId == Guid.Empty) throw new InvalidDataException("HP checkpoint operation identity is missing.");
        var command = db.CreateCommand(); command.Transaction = tx;
        command.Parameters.AddWithValue("@character", character);
        command.Parameters.AddWithValue("@incarnation", value.Incarnation.ToString("N"));
        command.Parameters.AddWithValue("@operation", value.OperationId.ToString("N"));
        return command;
    }
}
