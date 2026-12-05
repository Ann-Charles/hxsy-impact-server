using System.Text;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.Postgres;

namespace Impact.PersistenceHost;

// There is no mutable character cache here. Every request applies its retained
// fixed values under the same PG ownership serial point and common transaction.
internal sealed partial class ArchiveFixedAssetExecutor(BusinessDatabaseTarget target,
    long receiptRetentionMilliseconds = 24L * 60 * 60 * 1000)
{
    private const int LeaseMilliseconds = 60000;
    private sealed record OwnerState(long Version, long Epoch, string? Token, long Until, Guid? Game,
        long SavedSequence, long ConfirmedSequence);

    internal ArchiveReceipt Save(Guid caller, ArchiveSubmitBatch request)
    {
        var retained = FrozenArchiveRequest.Validate(request);
        if (caller != request.Identity.ProducerGameInstanceId)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "A recovered producer's request must first be resolved, not resubmitted by another Game.");
        if (request.Identity.OperationKind != ArchiveOperationKind.SnapshotBatch)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "This fixed executor accepts snapshot batches; final HP uses its explicit final checkpoint operation.");
        var batch = ArchiveDomainJson.Decode<CharacterAssetBatch>(request.FixedResults);
        RequireBatchIdentity(request.Identity, batch);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, batch.AccountId, batch.CharacterId);
        if (ReadReceipt(db, tx, request.Identity, retained.CanonicalPayloadHash) is { } prior)
        { tx.Commit(); return prior; }
        var state = ReadState(db, tx, batch.CharacterId);
        if (!Owns(state, request.Identity.Owner, caller)) return Receipt(request, ArchiveReceiptStatus.OwnerLost, "The fixed batch no longer has its original Game/token/epoch lease.");
        if (state!.Version != batch.ExpectedVersion || request.Identity.FirstSequence != checked(state.SavedSequence + 1))
            return Receipt(request, ArchiveReceiptStatus.Conflict, "Expected version or contiguous saved prefix differs; never replan the retained batch.");
        PostgresCharacterAssetPersistence.Authorize(db, tx, batch.CharacterId, batch.OwnerToken);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        ExtendLease(db, tx, batch.CharacterId, now);
        var version = PostgresCharacterAssetPersistence.ApplyFixedBatch(db, tx, batch);
        using var record = db.CreateCommand(); record.Transaction = tx;
        record.CommandText = """
            UPDATE character_asset_state SET archive_saved_sequence=@sequence WHERE character_id=@character;
            INSERT INTO character_asset_batches(batch_id,character_id,owner_epoch,last_sequence,asset_version,saved_utc_ms,
                request_identity_json,payload_sha256,producer_game_instance_id,first_sequence,payload_schema_version,canonicalization_version)
            VALUES(@id,@character,@epoch,@sequence,@version,@now,@identity::jsonb,@hash,@game,@first,@payloadVersion,@canonicalVersion);
            """;
        record.Parameters.AddWithValue("@id", batch.Id); record.Parameters.AddWithValue("@character", batch.CharacterId);
        record.Parameters.AddWithValue("@epoch", batch.OwnerEpoch); record.Parameters.AddWithValue("@sequence", batch.LastSequence);
        record.Parameters.AddWithValue("@version", version); record.Parameters.AddWithValue("@now", now);
        record.Parameters.AddWithValue("@identity", ArchiveJson.ToElement(request.Identity).GetRawText());
        record.Parameters.AddWithValue("@hash", retained.CanonicalPayloadHash);
        record.Parameters.AddWithValue("@game", request.Identity.ProducerGameInstanceId);
        record.Parameters.AddWithValue("@first", request.Identity.FirstSequence);
        record.Parameters.AddWithValue("@payloadVersion", request.Identity.PayloadSchemaVersion);
        record.Parameters.AddWithValue("@canonicalVersion", request.Identity.CanonicalizationVersion);
        record.ExecuteNonQuery(); tx.Commit();
        return new(request.Identity, retained.CanonicalPayloadHash, ArchiveReceiptStatus.Committed, version, batch.LastSequence);
    }

    internal ArchiveReceipt Resolve(ArchiveResolveReceipt request)
    {
        ArchiveValidation.ValidateIdentity(request.Identity); ArchiveValidation.RequireSha256(request.CanonicalPayloadHash);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        // The same character row lock is also held by Save. A previous PG
        // backend still capable of committing prevents a false NotStarted.
        BusinessDatabase.RequireOwner(db, tx, request.Identity.Owner.AccountId, request.Identity.Owner.CharacterId);
        if (ReadReceipt(db, tx, request.Identity, request.CanonicalPayloadHash) is { } prior)
        { tx.Commit(); return prior; }
        var state = ReadState(db, tx, request.Identity.Owner.CharacterId);
        if (state is null || state.Game != request.Identity.ProducerGameInstanceId
            || state.Epoch != request.Identity.Owner.OwnerEpoch || state.Token != request.Identity.Owner.OwnerToken)
            return new(request.Identity, request.CanonicalPayloadHash, ArchiveReceiptStatus.OwnerLost,
                Diagnostic: "The receipt is absent at the ownership serial point and the original owner has been fenced.");
        if (state.SavedSequence >= request.Identity.LastSequence || state.ConfirmedSequence >= request.Identity.FirstSequence)
            return new(request.Identity, request.CanonicalPayloadHash, ArchiveReceiptStatus.Conflict,
                Diagnostic: "This old prefix was processed or confirmed/pruned; receipt absence never authorizes replay.");
        if (state.Version != request.Identity.ExpectedAssetVersion
            || request.Identity.FirstSequence != checked(state.SavedSequence + 1))
            return new(request.Identity, request.CanonicalPayloadHash, ArchiveReceiptStatus.Conflict,
                Diagnostic: "The original request has no receipt and its expected durable baseline changed.");
        tx.Commit();
        return new(request.Identity, request.CanonicalPayloadHash, ArchiveReceiptStatus.NotStarted,
            Diagnostic: "No original transaction can still commit after this common ownership serial point.");
    }

    internal ArchiveConfirmedReceipt Confirm(Guid caller, ArchiveConfirmReceipt request)
    {
        ArchiveValidation.ValidateIdentity(request.Identity); ArchiveValidation.RequireSha256(request.CanonicalPayloadHash);
        if (caller != request.Identity.ProducerGameInstanceId || request.LastSequence != request.Identity.LastSequence)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "Receipt confirmation must come from its original Game and exact prefix.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, request.Identity.Owner.AccountId, request.Identity.Owner.CharacterId);
        var state = ReadState(db, tx, request.Identity.Owner.CharacterId);
        var prior = ReadReceipt(db, tx, request.Identity, request.CanonicalPayloadHash)
            ?? throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "The exact confirmation receipt is not retained; old prefixes cannot be re-executed.");
        if (!Owns(state, request.Identity.Owner, caller, requireLease: false)
            || prior.AssetVersion != request.AssetVersion || prior.LastSequence != request.LastSequence
            || state!.SavedSequence < request.LastSequence)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Confirmation identity, version or saved prefix differs.");
        var confirmed = Math.Max(state.ConfirmedSequence, request.LastSequence);
        using var update = db.CreateCommand(); update.Transaction = tx;
        update.CommandText = """
            UPDATE character_asset_state SET archive_confirmed_sequence=@confirmed WHERE character_id=@character;
            UPDATE character_asset_batches SET confirmed_utc_ms=COALESCE(confirmed_utc_ms,@now)
            WHERE character_id=@character AND owner_epoch=@epoch AND producer_game_instance_id=@game
                AND last_sequence<=@confirmed AND payload_sha256 IS NOT NULL;
            DELETE FROM character_asset_batches WHERE character_id=@character AND owner_epoch=@epoch
                AND producer_game_instance_id=@game AND confirmed_utc_ms IS NOT NULL AND last_sequence<@confirmed
                AND confirmed_utc_ms<@retainedSince;
            """;
        update.Parameters.AddWithValue("@character", request.Identity.Owner.CharacterId);
        update.Parameters.AddWithValue("@epoch", request.Identity.Owner.OwnerEpoch);
        update.Parameters.AddWithValue("@game", caller); update.Parameters.AddWithValue("@confirmed", confirmed);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        update.Parameters.AddWithValue("@now", now); update.Parameters.AddWithValue("@retainedSince", checked(now - receiptRetentionMilliseconds));
        update.ExecuteNonQuery(); tx.Commit();
        return new(request.Identity, request.CanonicalPayloadHash, confirmed);
    }

    private static ArchiveReceipt? ReadReceipt(BusinessConnection db, BusinessTransaction tx,
        ArchiveRequestIdentity identity, string hash)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT character_id,request_identity_json::text,payload_sha256,asset_version,last_sequence FROM character_asset_batches WHERE batch_id=@id;";
        var batchId = identity.BatchId ?? throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "Snapshot receipt requires its fixed BatchId.");
        read.Parameters.AddWithValue("@id", batchId);
        using var rows = read.ExecuteReader(); if (!rows.Read()) return null;
        if (rows.GetInt64(0) != identity.Owner.CharacterId || rows.IsDBNull(1) || rows.IsDBNull(2))
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "Batch identity belongs to another owner or a legacy receipt without a semantic hash.");
        var stored = ArchiveJson.Deserialize<ArchiveRequestIdentity>(ArchiveJson.Parse(Encoding.UTF8.GetBytes(rows.GetString(1))));
        if (stored != identity)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "A stable BatchId cannot change its fixed producer/owner/request identity.");
        ArchiveRequestHash.RequireSameHash(batchId, rows.GetString(2), hash);
        if (rows.GetInt64(4) != identity.LastSequence)
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict, "The retained receipt's prefix does not match its identity.");
        return new(identity, hash, ArchiveReceiptStatus.Committed, rows.GetInt64(3), rows.GetInt64(4));
    }

    private static OwnerState? ReadState(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT asset_version,owner_epoch,owner_token,owner_lease_until_utc_ms,owner_game_instance_id,archive_saved_sequence,archive_confirmed_sequence FROM character_asset_state WHERE character_id=@character FOR UPDATE;";
        read.Parameters.AddWithValue("@character", character); using var rows = read.ExecuteReader();
        if (!rows.Read()) return null;
        return new(rows.GetInt64(0), rows.GetInt64(1), rows.IsDBNull(2) ? null : rows.GetString(2), rows.GetInt64(3),
            rows.IsDBNull(4) ? null : rows.GetFieldValue<Guid>(4), rows.GetInt64(5), rows.GetInt64(6));
    }
    private static bool Owns(OwnerState? state, ArchiveOwnerIdentity owner, Guid game, bool requireLease = true)
        => state is not null && state.Game == game && state.Epoch == owner.OwnerEpoch && state.Token == owner.OwnerToken
            && (!requireLease || state.Until > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    private static void ExtendLease(BusinessConnection db, BusinessTransaction tx, long character, long now)
    {
        using var update = db.CreateCommand(); update.Transaction = tx;
        update.CommandText = "UPDATE character_asset_state SET owner_lease_until_utc_ms=@until WHERE character_id=@character;";
        update.Parameters.AddWithValue("@character", character); update.Parameters.AddWithValue("@until", checked(now + LeaseMilliseconds));
        update.ExecuteNonQuery();
    }
    private static ArchiveReceipt Receipt(ArchiveSubmitBatch request, ArchiveReceiptStatus status, string diagnostic)
        => new(request.Identity, request.CanonicalPayloadHash, status, Diagnostic: diagnostic);
    private static void RequireBatchIdentity(ArchiveRequestIdentity identity, CharacterAssetBatch batch)
    {
        if (batch.Id != identity.BatchId || batch.AccountId != identity.Owner.AccountId || batch.CharacterId != identity.Owner.CharacterId
            || batch.OwnerToken != identity.Owner.OwnerToken || batch.OwnerEpoch != identity.Owner.OwnerEpoch
            || batch.ExpectedVersion != identity.ExpectedAssetVersion || batch.LastSequence != identity.LastSequence
            || batch.Before is null || batch.After is null || batch.BeforeRecovery is null || batch.AfterRecovery is null
            || batch.BeforeQuests is null || batch.AfterQuests is null || batch.Deaths is null || batch.GroundAdded is null
            || batch.GroundRemoved is null || batch.StrengtheningOperations is null)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Fixed batch identity or required snapshot values differ from its validated semantic request.");
        if ((batch.BeforeProfile is null) != (batch.AfterProfile is null)
            || batch.BeforeProfile is { } before && before.ExtendedProperties.GetValueOrDefault((ushort)1) != batch.BeforeGold
            || batch.AfterProfile is { } after && after.ExtendedProperties.GetValueOrDefault((ushort)1) != batch.AfterGold
            || batch.GroundAdded.Concat(batch.GroundRemoved).Any(t => t.OwnerCharacterId != batch.CharacterId
                || t.ActorId <= MonsterRewardStore.FirstTreasureId || t.Item.CharacterId != batch.CharacterId
                || !float.IsFinite(t.Position.X) || !float.IsFinite(t.Position.Y) || string.IsNullOrWhiteSpace(t.Scene.MapId)))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Fixed currency or owned ground-source values are inconsistent with the exact character batch.");
    }
}
