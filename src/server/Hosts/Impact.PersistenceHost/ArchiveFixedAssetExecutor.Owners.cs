using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.Postgres;

namespace Impact.PersistenceHost;

internal sealed partial class ArchiveFixedAssetExecutor
{
    internal ArchiveCharacterLoadResponse Load(Guid game, ArchiveCharacterLoadRequest request)
    {
        ValidateLoad(request);
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, request.AccountId, request.CharacterId);
        using (var ensure = db.CreateCommand())
        {
            ensure.Transaction = tx; ensure.CommandText = "INSERT INTO character_asset_state(character_id) VALUES(@character) ON CONFLICT DO NOTHING;";
            ensure.Parameters.AddWithValue("@character", request.CharacterId); ensure.ExecuteNonQuery();
        }
        var state = ReadState(db, tx, request.CharacterId)!;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var same = state.Game == game && state.Token == request.OwnerToken;
        if (!same && state.Token is not null && state.Until > now)
            throw new ArchiveProtocolException(ArchiveFailureCode.Busy, "Another Game/token still owns this character; load cannot steal an active lease.");
        var epoch = same ? state.Epoch : checked(state.Epoch + 1);
        var sequence = same ? state.SavedSequence : 0;
        var until = checked(now + LeaseMilliseconds);
        using (var acquire = db.CreateCommand())
        {
            acquire.Transaction = tx;
            acquire.CommandText = """
                UPDATE character_asset_state SET owner_token=@token,owner_epoch=@epoch,owner_game_instance_id=@game,
                    owner_lease_until_utc_ms=@until,archive_saved_sequence=@saved,
                    archive_confirmed_sequence=CASE WHEN @same<>0 THEN archive_confirmed_sequence ELSE 0 END
                WHERE character_id=@character;
                """;
            acquire.Parameters.AddWithValue("@character", request.CharacterId); acquire.Parameters.AddWithValue("@token", request.OwnerToken);
            acquire.Parameters.AddWithValue("@epoch", epoch); acquire.Parameters.AddWithValue("@game", game);
            acquire.Parameters.AddWithValue("@until", until); acquire.Parameters.AddWithValue("@saved", sequence);
            acquire.Parameters.AddWithValue("@same", same); acquire.ExecuteNonQuery();
        }
        PostgresCharacterAssetPersistence.Authorize(db, tx, request.CharacterId, request.OwnerToken);
        if (request.SessionInitialization is { } initialization)
        {
            if (!ArchiveBusinessUnitOfWork.Uses(db))
                throw new InvalidOperationException("Owned session initialization requires the original fixed cold transaction.");
            if (!ArchiveSessionInitializationOperations.TryExecute(ArchiveBusinessOperation.SessionInitialize, target,
                initialization, request.AccountId, request.CharacterId, out _))
                throw new InvalidDataException("Cold initialization has no installed Archive executor.");
            // Initialization can create containers/profile and advance the
            // asset version. The returned snapshot must carry that real version.
            state = ReadState(db, tx, request.CharacterId)!;
        }
        var snapshot = PostgresCharacterAssetPersistence.ReadOwnedSnapshot(db, tx, request.AccountId, request.CharacterId,
            state.Version, epoch, request.ReserveCount, until);
        var result = new ArchiveCharacterLoadResponse(ArchiveDomainJson.Encode(snapshot), state.Version, epoch, until, sequence);
        tx.Commit(); return result;
    }

    internal ArchiveReserveIdentifiersResponse Reserve(Guid game, ArchiveReserveIdentifiersRequest request)
    {
        ValidateOwner(request.Owner);
        if (request.ItemCount < 0 || request.ItemCount > 65536 || request.GroundCount < 0 || request.GroundCount > 65536
            || request.ItemCount + request.GroundCount == 0)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "ID ranges require a bounded positive total.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, request.Owner.AccountId, request.Owner.CharacterId);
        if (!Owns(ReadState(db, tx, request.Owner.CharacterId), request.Owner, game))
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized, "ID allocation requires the exact active Game/token/epoch.");
        var items = PostgresCharacterAssetPersistence.Reserve(db, tx, request.ItemCount);
        var ground = PostgresCharacterAssetPersistence.ReserveGround(db, tx, request.GroundCount);
        tx.Commit(); return new(items, ground);
    }

    internal ArchiveOwnerReceipt Owner(Guid game, ArchiveOwnerRequest request)
    {
        ValidateOwner(request.Owner);
        if (request.ExpectedAssetVersion < 0 || request.LastCommittedSequence < 0 || !Enum.IsDefined(request.Action))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Owner request has invalid watermarks or action.");
        using var db = BusinessDatabase.Open(target, workClass: PostgresWorkClass.Lease); using var tx = db.BeginTransaction();
        BusinessDatabase.RequireOwner(db, tx, request.Owner.AccountId, request.Owner.CharacterId);
        if (request.Action == ArchiveOwnerAction.Renew) return RenewOwner(game, request, db, tx);
        var state = ReadState(db, tx, request.Owner.CharacterId);
        if (!Owns(state, request.Owner, game, requireLease: false))
            return new(request.Owner, ArchiveOwnerStatus.OwnerLost, Diagnostic: "Game/token/epoch ownership differs at the common PG serial point.");
        var owned = state!;
        if (request.Action == ArchiveOwnerAction.Resolve)
        { tx.Commit(); return OwnedReceipt(request, owned, ArchiveOwnerStatus.Granted); }
        if (request.Action is ArchiveOwnerAction.Resume or ArchiveOwnerAction.Release
            && (owned.Version != request.ExpectedAssetVersion || owned.SavedSequence != request.LastCommittedSequence))
            return new(request.Owner, ArchiveOwnerStatus.Rejected, owned.Version, owned.SavedSequence, owned.Until,
                "Resolve any unknown fixed batches before changing this owner lease.");
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (request.Action == ArchiveOwnerAction.Release)
        {
            using var release = db.CreateCommand(); release.Transaction = tx;
            release.CommandText = "UPDATE character_asset_state SET owner_token=NULL,owner_lease_until_utc_ms=0 WHERE character_id=@character;";
            release.Parameters.AddWithValue("@character", request.Owner.CharacterId); release.ExecuteNonQuery(); tx.Commit();
            return new(request.Owner, ArchiveOwnerStatus.Released, owned.Version, owned.SavedSequence, 0);
        }
        if (request.Action == ArchiveOwnerAction.Acquire)
            return new(request.Owner, ArchiveOwnerStatus.Rejected, Diagnostic: "Acquire and cold load share CharacterLoad; this action cannot issue a hidden second owner.");
        // Resume an Archive restart uses the same retained Game identity and
        // exact durable baseline. A different Game must cold-acquire a new epoch.
        ExtendLease(db, tx, request.Owner.CharacterId, now); tx.Commit();
        return new(request.Owner, ArchiveOwnerStatus.Granted,
            owned.Version, owned.SavedSequence, checked(now + LeaseMilliseconds));
    }

    private static ArchiveOwnerReceipt RenewOwner(Guid game, ArchiveOwnerRequest request, BusinessConnection db, BusinessTransaction tx)
    {
        using var read = db.CreateCommand(); read.Transaction = tx;
        // A skipped lock is Busy only while the last committed owner is still
        // this exact live Game/token/epoch. Absence or a different/expired owner
        // is OwnerLost; this read never invents a lease or waits for A's row.
        read.CommandText = """
            WITH locked AS MATERIALIZED (
                SELECT asset_version,owner_epoch,owner_token,owner_lease_until_utc_ms,owner_game_instance_id,
                    archive_saved_sequence,archive_confirmed_sequence
                FROM character_asset_state WHERE character_id=@character FOR UPDATE SKIP LOCKED
            )
            SELECT *,1 AS acquired FROM locked
            UNION ALL
            SELECT asset_version,owner_epoch,owner_token,owner_lease_until_utc_ms,owner_game_instance_id,
                archive_saved_sequence,archive_confirmed_sequence,0 AS acquired
            FROM character_asset_state WHERE character_id=@character AND NOT EXISTS(SELECT 1 FROM locked);
            """;
        read.Parameters.AddWithValue("@character", request.Owner.CharacterId);
        OwnerState? state; bool acquired;
        using (var rows = read.ExecuteReader())
        {
            if (!rows.Read()) { state = null; acquired = false; }
            else
            {
                state = new(rows.GetInt64(0), rows.GetInt64(1), rows.IsDBNull(2) ? null : rows.GetString(2), rows.GetInt64(3),
                    rows.IsDBNull(4) ? null : rows.GetFieldValue<Guid>(4), rows.GetInt64(5), rows.GetInt64(6));
                acquired = rows.GetInt32(7) == 1;
            }
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!Owns(state, request.Owner, game, requireLease: false) || state!.Until <= now)
            return new(request.Owner, ArchiveOwnerStatus.OwnerLost, Diagnostic: "The exact committed owner is absent, replaced or expired; renewal cannot revive it.");
        var owned = state!;
        if (!acquired)
        {
            tx.Commit();
            return new(request.Owner, ArchiveOwnerStatus.Busy, owned.Version, owned.SavedSequence, owned.Until,
                "This live owner row is locked; only this role retries renewal.");
        }
        ExtendLease(db, tx, request.Owner.CharacterId, now); tx.Commit();
        return new(request.Owner, ArchiveOwnerStatus.Renewed, owned.Version, owned.SavedSequence, checked(now + LeaseMilliseconds));
    }

    private static ArchiveOwnerReceipt OwnedReceipt(ArchiveOwnerRequest request, OwnerState state, ArchiveOwnerStatus status)
        => new(request.Owner, status, state.Version, state.SavedSequence, state.Until);
    internal static void ValidateOwner(ArchiveOwnerIdentity owner)
    {
        if (owner is null || owner.AccountId <= 0 || owner.CharacterId <= 0 || owner.OwnerEpoch <= 0
            || string.IsNullOrWhiteSpace(owner.OwnerToken) || owner.OwnerToken.Length > 128 || owner.OwnerToken.Any(char.IsControl))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "An actual bounded account/character/token/epoch is required.");
    }
    internal static void ValidateLoad(ArchiveCharacterLoadRequest request)
    {
        if (request.AccountId <= 0 || request.CharacterId <= 0 || string.IsNullOrWhiteSpace(request.OwnerToken)
            || request.OwnerToken.Length > 128 || request.OwnerToken.Any(char.IsControl)
            || request.ReserveCount < 0 || request.ReserveCount > 65536)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Cold load requires actual ownership and bounded ID reservation.");
        if (request.SessionInitialization is { } initialization
            && (initialization.ValueKind != System.Text.Json.JsonValueKind.Object || initialization.GetRawText().Length > 1024 * 1024))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Cold initialization requires bounded fixed object values.");
    }
}
