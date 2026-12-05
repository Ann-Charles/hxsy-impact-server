using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record GmOfflineMapMoveSelection(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long AccountId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long CharacterId,
    ushort MapClientId, uint EntryNodeId = 0);
public sealed record GmOfflineMapMoveApply(Guid RequestId, GmOfflineMapMoveSelection Selection,
    string PlanHash, string Reason);
public sealed record GmOfflineMapMoveDestination(ushort MapClientId, string SceneKey,
    long InstanceId, uint EntryNodeId, uint PositionKindCode, int EntrySourceRow, ScenePoint Position,
    string SceneSourceSha256, string[] EntryRawFields, SceneMapPlayerEffectPlan EntryEffects,
    string Policy);
public sealed record GmOfflineMapMoveRelease(Guid OperationId, Guid ProducerGameInstanceId,
    long OwnerEpoch, long ExpectedAssetVersion, long LastCommittedSequence,
    string CanonicalPayloadHash, long ConfirmedUtcMs);
public sealed record GmOfflineMapMovePreview(GmOfflineMapMoveSelection Selection, long AssetVersion,
    long OwnerEpoch, long LastSavedSequence, long LastConfirmedSequence, CharacterLocation? Before,
    GmOfflineMapMoveDestination Destination, GmOfflineMapMoveRelease? Release,
    string PreservedAssetsSha256, string[] Blockers, string PlanHash);
public sealed record GmOfflineMapMoveResult(Guid RequestId, GmOfflineMapMovePreview Plan,
    long AssetVersion, long OwnerEpoch, CharacterLocation Location, string CommittedUtc, bool Replayed = false);

// An explicit offline administrative move. Only location and asset_version
// change. This does not manufacture a Map observation, quest transfer, live
// actor or a new owner/release confirmation. Instance0 is the existing shared
// local map namespace; selecting a position is an explicit administrative policy.
public sealed partial class GmOfflineMapMoveStore(BusinessDatabaseTarget target, ClientResourceCatalog resources)
{
    public static void Validate(GmOfflineMapMoveSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.AccountId <= 0 || selection.CharacterId <= 0 || selection.MapClientId == 0)
            throw new ArgumentException("An actual account, character and canonical destination map are required.");
    }

    public GmOfflineMapMovePreview Preview(GmOfflineMapMoveSelection selection)
    {
        Validate(selection);
        if (target.Archive is { } remote)
            return remote.Invoke<GmOfflineMapMovePreview>(ArchiveBusinessOperation.GmOfflineMapMovePreview,
                selection, selection.AccountId, selection.CharacterId);
        RequireLocalTarget();
        using var db = BusinessDatabase.OpenForCharacter(target, selection.CharacterId, readOnly: true);
        using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        var preview = Build(db, tx, selection, write: false);
        tx.Commit(); return preview;
    }

    private GmOfflineMapMovePreview Build(BusinessConnection db, BusinessTransaction tx,
        GmOfflineMapMoveSelection selection, bool write)
    {
        BusinessDatabase.RequireOwner(db, tx, selection.AccountId, selection.CharacterId);
        long version, epoch, leaseUntil, saved, confirmed; string? token; Guid? game;
        using (var read = Command(db, tx, selection.CharacterId, """
            SELECT asset_version,owner_epoch,owner_token,owner_lease_until_utc_ms,
                owner_game_instance_id,archive_saved_sequence,archive_confirmed_sequence
            FROM character_asset_state WHERE character_id=@character
            """ + (write ? " FOR UPDATE;" : ";")))
        using (var row = read.ExecuteReader())
        {
            if (!row.Read()) throw new InvalidDataException("The retained character has no initialized asset state.");
            version = row.GetInt64(0); epoch = row.GetInt64(1);
            token = row.IsDBNull(2) ? null : row.GetString(2); leaseUntil = row.GetInt64(3);
            game = row.IsDBNull(4) ? null : row.GetFieldValue<Guid>(4);
            saved = row.GetInt64(5); confirmed = row.GetInt64(6);
        }
        var blockers = new List<string>();
        if (token is not null || leaseUntil != 0) blockers.Add("owner-not-normally-released");
        if (epoch <= 0 || game is null || game == Guid.Empty) blockers.Add("current-released-owner-identity-unavailable");
        if (saved < 0 || confirmed < 0 || saved != confirmed) blockers.Add("saved-prefix-not-fully-confirmed");
        var release = game is { } producer && epoch > 0
            ? ReadRelease(db, tx, selection, version, epoch, saved, producer) : null;
        if (release is null) blockers.Add("current-epoch-confirmed-release-root-unavailable");
        using (var unresolved = Command(db, tx, selection.CharacterId, """
            SELECT EXISTS(SELECT 1 FROM archive_business_operations
                WHERE request_json->>'accountId'=@account AND request_json->>'characterId'=@role
                  AND confirmed_utc_ms IS NULL
                  AND COALESCE(result_json->>'status','') <> 'Rejected');
            """))
        {
            unresolved.Parameters.AddWithValue("@account", selection.AccountId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            unresolved.Parameters.AddWithValue("@role", selection.CharacterId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (Convert.ToBoolean(unresolved.ExecuteScalar())) blockers.Add("unconfirmed-archive-role-root");
        }
        var before = ReadLocation(db, tx, selection.CharacterId);
        var quests = CharacterQuestAssetStore.Load(db, tx, selection.AccountId, selection.CharacterId);
        if (quests.SceneTransfers.Any(value => !value.Completed)) blockers.Add("uncompleted-scene-transfer");
        if (quests.PendingClientTrigger is not null) blockers.Add("pending-client-scene-trigger");
        var owned = new CharacterAssetReadContext(db, tx, selection.AccountId, selection.CharacterId);
        var preserved = Hash(new { profile = owned.Profile, inventory = owned.Inventory, quests });
        var destination = ResolveDestination(selection);
        if (before is not null && before.MapClientId == destination.MapClientId
            && before.SceneKey == destination.SceneKey && before.InstanceId == destination.InstanceId
            && before.Position == destination.Position) blockers.Add("already-at-exact-destination");
        var result = new GmOfflineMapMovePreview(selection, version, epoch, saved, confirmed, before,
            destination, release, preserved, blockers.ToArray(), "");
        return result with { PlanHash = Hash(new { preview = result, resources.GameSha256, resources.PackageIndexSha256 }) };
    }

    private GmOfflineMapMoveDestination ResolveDestination(GmOfflineMapMoveSelection selection)
    {
        var maps = new ClientSceneCatalog(resources)
            .GetMapReferences().Where(value => value.MapClientId == selection.MapClientId).ToArray();
        if (maps.Length != 1 || resources.GetSceneForMap(selection.MapClientId) != maps[0].SceneKey)
            throw new InvalidDataException("The destination has no unique canonical map/scene binding.");
        var scene = maps[0].SceneKey;
        var source = resources.GetSourceInfo(scene + ".ini")
            ?? throw new InvalidDataException("The canonical destination scene source is unavailable.");
        var positions = new ClientScenePositionCatalog(resources).Get(scene);
        var entry = selection.EntryNodeId == 0
            ? new ClientSceneEntryCatalog(resources).Resolve(selection.MapClientId, scene)
            : positions.Positions.Where(value => value.Id == selection.EntryNodeId)
                .Select(value => new LocalSceneEntryPoint(value.Id, value.Position,
                    "explicit canonical position selected by authenticated offline administration")
                    { PositionKindCode = value.KindCode }).SingleOrDefault()
              ?? throw new InvalidDataException("The explicit destination entry node is missing, ambiguous or unqualified.");
        var row = resources.GetSceneSection(scene, "position").SingleOrDefault(value => value.ClientId == entry.NodeId)
            ?? throw new InvalidDataException("The selected entry lost its exact original scene position row.");
        var point = positions.Positions.Single(value => value.Id == entry.NodeId);
        if (row.SourceRow != point.SourceRow || entry.Position != point.Position)
            throw new InvalidDataException("The selected entry differs from the canonical qualified position.");
        var programs = new CurrentSkillEffectCatalog(resources);
        var effects = ClientMapPlayerEffectCatalog.Qualify(new ClientMapPlayerEffectCatalog(resources)
            .Get(selection.MapClientId), programs.Programs.Get);
        return new(selection.MapClientId, scene, 0, entry.NodeId, entry.PositionKindCode, row.SourceRow,
            point.Position, source.Sha256, row.Fields.ToArray(), effects,
            selection.EntryNodeId == 0 ? entry.Provenance : "explicit qualified canonical position; shared instance0; administrative local policy");
    }

    private static GmOfflineMapMoveRelease? ReadRelease(BusinessConnection db, BusinessTransaction tx,
        GmOfflineMapMoveSelection selection, long version, long epoch, long sequence, Guid game)
    {
        using var read = Command(db, tx, selection.CharacterId, """
            SELECT operation_id,payload_sha256,request_json::text,result_json::text,confirmed_utc_ms
            FROM archive_business_operations WHERE operation_kind='cold/ReleaseOwner'
                AND producer_game_instance_id=@game
                AND request_json->>'accountId'=@account AND request_json->>'characterId'=@role
                AND request_json->'arguments'->'owner'->>'ownerEpoch'=@epoch
                AND confirmed_utc_ms IS NOT NULL
            ORDER BY committed_utc_ms DESC,operation_id;
            """);
        read.Parameters.AddWithValue("@game", game);
        read.Parameters.AddWithValue("@account", selection.AccountId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        read.Parameters.AddWithValue("@role", selection.CharacterId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        read.Parameters.AddWithValue("@epoch", epoch.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var rows = read.ExecuteReader();
        while (rows.Read())
        {
            using var originalDocument = JsonDocument.Parse(rows.GetString(2));
            using var resultDocument = JsonDocument.Parse(rows.GetString(3));
            var original = ArchiveJson.Deserialize<ArchivePersistenceCall>(originalDocument.RootElement);
            var result = ArchiveJson.Deserialize<ArchivePersistenceResult>(resultDocument.RootElement);
            var request = ArchiveJson.Deserialize<ArchiveOwnerRequest>(original.Arguments);
            if (original.Kind != ArchivePersistenceCallKind.ReleaseOwner || original.Mode != ArchivePersistenceCallMode.Execute
                || original.AccountId != selection.AccountId
                || original.CharacterId != selection.CharacterId || original.ProducerGameInstanceId != game
                || original.OperationId != rows.GetFieldValue<Guid>(0) || original.CanonicalPayloadHash != rows.GetString(1)
                || ArchivePersistenceCallIdentity.Hash(original) != rows.GetString(1)
                || result.Kind != original.Kind || result.OperationId != original.OperationId
                || result.CanonicalPayloadHash != original.CanonicalPayloadHash
                || result.Status != ArchivePersistenceCallStatus.Confirmed
                || request.Action != ArchiveOwnerAction.Release || request.Owner is null
                || request.Owner.AccountId != selection.AccountId
                || request.Owner.CharacterId != selection.CharacterId || request.Owner.OwnerEpoch != epoch
                || string.IsNullOrWhiteSpace(request.Owner.OwnerToken) || request.Owner.OwnerToken.Length > 128
                || request.Owner.OwnerToken.Any(char.IsControl) || rows.GetInt64(4) <= 0
                || request.ExpectedAssetVersion < 0 || request.ExpectedAssetVersion > version
                || request.LastCommittedSequence != sequence)
                throw new InvalidDataException("The retained confirmed release root changed its original owner/hash/watermarks.");
            // Cold Confirm intentionally clears Result. This is the persisted
            // fixed release confirmation, not a reconstructed OwnerReceipt or
            // a newly issued release. Current offline state is gated separately.
            return new(original.OperationId, game, epoch, request.ExpectedAssetVersion,
                sequence, original.CanonicalPayloadHash, rows.GetInt64(4));
        }
        return null;
    }

    private static CharacterLocation? ReadLocation(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var read = Command(db, tx, character, """
            SELECT map_client_id,scene_key,instance_id,position_x,position_y,updated_utc_ms
            FROM character_locations WHERE character_id=@character;
            """);
        using var rows = read.ExecuteReader();
        if (!rows.Read()) return null;
        var value = new CharacterLocation(checked((ushort)rows.GetInt32(0)), rows.GetString(1), rows.GetInt64(2),
            new((float)rows.GetDouble(3), (float)rows.GetDouble(4)), rows.GetInt64(5));
        value.Validate(); return value;
    }

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(value)))).ToLowerInvariant();
    private void RequireLocalTarget()
    {
        if (!target.IsPostgres || target.Archive is not null || target.RuntimePublicationEnabled)
            throw new InvalidOperationException("Offline map move storage requires the Archive-local persistence-only PG target.");
    }
    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    {
        var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql;
        command.Parameters.AddWithValue("@character", character); return command;
    }
}
