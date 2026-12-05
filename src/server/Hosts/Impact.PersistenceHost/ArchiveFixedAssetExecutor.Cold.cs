using System.Text;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;

namespace Impact.PersistenceHost;

internal sealed partial class ArchiveFixedAssetExecutor
{
    internal ArchivePersistenceResult Cold(Guid caller, ArchivePersistenceCall call)
    {
        ArchivePersistenceCallIdentity.Validate(call, caller);
        if (call.Kind == ArchivePersistenceCallKind.CharacterLoad)
        {
            var request = ArchiveJson.Deserialize<ArchiveCharacterLoadRequest>(call.Arguments); ValidateLoad(request);
            if (request.AccountId != call.AccountId || request.CharacterId != call.CharacterId)
                throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Cold load changed its declared original role.");
        }
        else if (call.Kind == ArchivePersistenceCallKind.ReleaseOwner)
        {
            var request = ArchiveJson.Deserialize<ArchiveOwnerRequest>(call.Arguments); ValidateOwner(request.Owner);
            if (request.Action != ArchiveOwnerAction.Release || request.Owner.AccountId != call.AccountId
                || request.Owner.CharacterId != call.CharacterId)
                throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Fixed release changed its declared original owner or action.");
        }
        else
        {
            var request = ArchiveJson.Deserialize<ArchiveReserveIdentifiersRequest>(call.Arguments); ValidateOwner(request.Owner);
            if (request.Owner.AccountId != call.AccountId || request.Owner.CharacterId != call.CharacterId)
                throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Cold ID allocation changed its declared original role.");
        }
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        // Serialize the durable root before its receipt lookup or any fresh
        // Execute role lock. NotStarted is impossible while the original
        // same-root transaction can still commit.
        using (var serial = db.CreateCommand())
        {
            serial.Transaction = tx; serial.CommandText = "SELECT pg_advisory_xact_lock(@key);";
            serial.Parameters.AddWithValue("@key", BitConverter.ToInt64(call.OperationId.ToByteArray())); serial.ExecuteScalar();
        }
        var prior = ReadCold(db, tx, call);
        if (prior is not null)
        {
            if (call.Mode == ArchivePersistenceCallMode.Confirm && prior.Status == ArchivePersistenceCallStatus.Committed)
            {
                // The fixed identity remains as a compact durable tombstone.
                // Never delete it by age and allow an old Load/Reserve to run.
                prior = prior with { Status = ArchivePersistenceCallStatus.Confirmed, Result = ArchiveJson.ToElement(new { }) };
                using var confirm = db.CreateCommand(); confirm.Transaction = tx;
                confirm.CommandText = "UPDATE archive_business_operations SET confirmed_utc_ms=coalesce(confirmed_utc_ms,@now),result_json=@result::jsonb WHERE operation_id=@id;";
                confirm.Parameters.AddWithValue("@id", call.OperationId); confirm.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                confirm.Parameters.AddWithValue("@result", ArchiveJson.ToElement(prior).GetRawText()); confirm.ExecuteNonQuery();
            }
            tx.Commit(); return prior;
        }
        if (call.Mode != ArchivePersistenceCallMode.Execute)
        { tx.Commit(); return ColdResult(call, ArchivePersistenceCallStatus.NotStarted); }
        // A committed fixed receipt outlives both its released owner and the
        // character row. Resolve/Confirm must observe that exact durable root
        // before consulting mutable gameplay rows. Only a fresh Execute may
        // acquire the actual character and perform its original side effect.
        BusinessDatabase.RequireOwner(db, tx, call.AccountId, call.CharacterId);
        using (var capacity = db.CreateCommand())
        {
            capacity.Transaction = tx;
            capacity.CommandText = "SELECT count(*) FROM archive_business_operations WHERE operation_kind LIKE 'cold/%' AND producer_game_instance_id=@game AND confirmed_utc_ms IS NULL;";
            capacity.Parameters.AddWithValue("@game", call.ProducerGameInstanceId);
            if (Convert.ToInt64(capacity.ExecuteScalar()) >= 1024)
                throw new ArchiveProtocolException(ArchiveFailureCode.Busy, "Cold unconfirmed fixed-result capacity requires original application confirmation.");
        }
        object value;
        using (ArchiveBusinessUnitOfWork.Enter(db, tx))
        {
            // Existing Load/Reserve borrow this transaction and release only
            // their savepoint. Their side effects and this receipt commit once.
            value = call.Kind switch
            {
                ArchivePersistenceCallKind.CharacterLoad => Load(caller, ArchiveJson.Deserialize<ArchiveCharacterLoadRequest>(call.Arguments)),
                ArchivePersistenceCallKind.ReserveIdentifiers => Reserve(caller, ArchiveJson.Deserialize<ArchiveReserveIdentifiersRequest>(call.Arguments)),
                ArchivePersistenceCallKind.ReleaseOwner => Owner(caller, ArchiveJson.Deserialize<ArchiveOwnerRequest>(call.Arguments)),
                _ => throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "Unknown fixed operation.")
            };
        }
        var result = ColdResult(call, ArchivePersistenceCallStatus.Committed, ArchiveJson.ToElement(value));
        using (var insert = db.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = "INSERT INTO archive_business_operations(operation_id,operation_kind,payload_sha256,request_json,result_json,producer_game_instance_id,committed_utc_ms) VALUES(@id,@kind,@hash,@request::jsonb,@result::jsonb,@game,@now);";
            insert.Parameters.AddWithValue("@id", call.OperationId); insert.Parameters.AddWithValue("@kind", "cold/" + call.Kind);
            insert.Parameters.AddWithValue("@hash", call.CanonicalPayloadHash); insert.Parameters.AddWithValue("@request", ArchiveJson.ToElement(call with { Mode = ArchivePersistenceCallMode.Execute }).GetRawText());
            insert.Parameters.AddWithValue("@result", ArchiveJson.ToElement(result).GetRawText()); insert.Parameters.AddWithValue("@game", call.ProducerGameInstanceId);
            insert.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()); insert.ExecuteNonQuery();
        }
        tx.Commit(); return result;
    }
    private static ArchivePersistenceResult ColdResult(ArchivePersistenceCall call, ArchivePersistenceCallStatus status, System.Text.Json.JsonElement? value = null)
        => new(call.Kind, value ?? ArchiveJson.ToElement(new { }))
        { OperationId = call.OperationId, CanonicalPayloadHash = call.CanonicalPayloadHash, Status = status };
    private static ArchivePersistenceResult? ReadCold(BusinessConnection db, BusinessTransaction tx, ArchivePersistenceCall call)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT operation_kind,payload_sha256,request_json::text,result_json::text,producer_game_instance_id FROM archive_business_operations WHERE operation_id=@id;";
        read.Parameters.AddWithValue("@id", call.OperationId); using var row = read.ExecuteReader();
        if (!row.Read()) return null;
        if (row.GetString(0) != "cold/" + call.Kind || row.GetString(1) != call.CanonicalPayloadHash
            || row.GetFieldValue<Guid>(4) != call.ProducerGameInstanceId)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Cold root already names another original producer, operation or body.");
        var original = ArchiveJson.Deserialize<ArchivePersistenceCall>(ArchiveJson.Parse(Encoding.UTF8.GetBytes(row.GetString(2))));
        if (original.AccountId != call.AccountId || original.CharacterId != call.CharacterId
            || ArchivePersistenceCallIdentity.Hash(original) != call.CanonicalPayloadHash)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Cold receipt changed its original role or request.");
        return ArchiveJson.Deserialize<ArchivePersistenceResult>(ArchiveJson.Parse(Encoding.UTF8.GetBytes(row.GetString(3))));
    }
}
