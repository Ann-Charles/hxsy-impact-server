using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed partial class GmOfflineMapMoveStore
{
    // Explicit schema installation, never a Preview/Apply/login side effect.
    public static void Install(BusinessDatabaseTarget target)
    {
        if (!target.IsPostgres || target.Archive is not null)
            throw new InvalidOperationException("Install the offline map move receipt table on the Archive-local PG target.");
        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
        Install(db, tx);
        tx.Commit();
    }

    internal static void Install(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS gm_offline_map_moves(
                request_id uuid PRIMARY KEY,account_id bigint NOT NULL REFERENCES accounts(id),
                character_id bigint NOT NULL REFERENCES characters(id),fingerprint text NOT NULL,
                result_json jsonb NOT NULL,committed_utc_ms bigint NOT NULL);
            COMMENT ON TABLE gm_offline_map_moves IS 'Explicit Game-authorized offline location move request/hash/result; no quest or asset reset';
            """;
        command.ExecuteNonQuery();
    }

    public GmOfflineMapMoveResult Apply(GmOfflineMapMoveApply request)
    {
        ArgumentNullException.ThrowIfNull(request); Validate(request.Selection);
        if (request.RequestId == Guid.Empty || request.PlanHash is not { Length: 64 }
            || !request.PlanHash.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Length > 200 || request.Reason.Any(char.IsControl))
            throw new ArgumentException("Apply requires the exact preview hash, stable request ID and bounded reason.");
        if (target.Archive is { } remote)
            return remote.Invoke<GmOfflineMapMoveResult>(ArchiveBusinessOperation.GmOfflineMapMoveApply,
                request, request.Selection.AccountId, request.Selection.CharacterId);
        RequireLocalTarget();
        var fingerprint = Hash(request); var character = request.Selection.CharacterId;
        using var db = BusinessDatabase.OpenForCharacter(target, character); using var tx = db.BeginTransaction();
        // Same stable-request pattern as QuestRetest. The outer closed Archive
        // executor still owns the one physical commit and its Committed receipt.
        using (var gate = db.CreateCommand())
        {
            gate.Transaction = tx; gate.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(@request,0));";
            gate.Parameters.AddWithValue("@request", "gm-offline-map-move:" + request.RequestId); gate.ExecuteScalar();
        }
        BusinessDatabase.RequireOwner(db, tx, request.Selection.AccountId, character);
        using (var read = Command(db, tx, character, "SELECT fingerprint,result_json::text FROM gm_offline_map_moves WHERE request_id=@request;"))
        {
            read.Parameters.AddWithValue("@request", request.RequestId);
            using var row = read.ExecuteReader();
            if (row.Read())
            {
                if (row.GetString(0) != fingerprint) throw new InvalidDataException("A fixed request ID cannot change its parameters.");
                using var storedDocument = JsonDocument.Parse(row.GetString(1));
                var replay = ArchiveDomainJson.Decode<GmOfflineMapMoveResult>(storedDocument.RootElement);
                row.Close(); tx.Commit(); return replay with { Replayed = true };
            }
        }
        var plan = Build(db, tx, request.Selection, write: true);
        if (plan.Blockers.Length != 0) throw new InvalidDataException(string.Join(';', plan.Blockers));
        if (!string.Equals(plan.PlanHash, request.PlanHash, StringComparison.Ordinal))
            throw new InvalidDataException("The preview's role, source, release, destination or assets changed; preview again.");
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var timestamp = Math.Max(now, checked((plan.Before?.UpdatedUtcMs ?? -1) + 1));
        var location = new CharacterLocation(plan.Destination.MapClientId, plan.Destination.SceneKey,
            plan.Destination.InstanceId, plan.Destination.Position, timestamp);
        long version;
        using (var fence = Command(db, tx, character, """
            UPDATE character_asset_state SET asset_version=asset_version+1
            WHERE character_id=@character AND asset_version=@version AND owner_epoch=@epoch
                AND owner_token IS NULL AND owner_lease_until_utc_ms=0
                AND archive_saved_sequence=@sequence AND archive_confirmed_sequence=@sequence
            RETURNING asset_version;
            """))
        {
            fence.Parameters.AddWithValue("@version", plan.AssetVersion); fence.Parameters.AddWithValue("@epoch", plan.OwnerEpoch);
            fence.Parameters.AddWithValue("@sequence", plan.LastSavedSequence);
            version = Convert.ToInt64(fence.ExecuteScalar()
                ?? throw new InvalidDataException("The original offline owner/version/prefix fence changed."));
        }
        if (!CharacterLocationStore.Save(db, tx, character, location))
            throw new InvalidDataException("A newer location superseded the preview; the complete move is rolled back.");
        var after = new CharacterAssetReadContext(db, tx, request.Selection.AccountId, character);
        if (plan.PreservedAssetsSha256 != Hash(new { profile = after.Profile, inventory = after.Inventory,
            quests = CharacterQuestAssetStore.Load(db, tx, request.Selection.AccountId, character) }))
            throw new InvalidDataException("The location-only move changed another retained role asset.");
        var result = new GmOfflineMapMoveResult(request.RequestId, plan, version, plan.OwnerEpoch,
            location, DateTimeOffset.UtcNow.ToString("O"));
        using (var record = Command(db, tx, character, """
            INSERT INTO gm_offline_map_moves(request_id,account_id,character_id,fingerprint,result_json,committed_utc_ms)
            VALUES(@request,@account,@character,@hash,@result::jsonb,@now);
            """))
        {
            record.Parameters.AddWithValue("@request", request.RequestId); record.Parameters.AddWithValue("@account", request.Selection.AccountId);
            record.Parameters.AddWithValue("@hash", fingerprint); record.Parameters.AddWithValue("@result", ArchiveDomainJson.Encode(result).GetRawText());
            record.Parameters.AddWithValue("@now", now); record.ExecuteNonQuery();
        }
        tx.Commit(); return result;
    }
}
