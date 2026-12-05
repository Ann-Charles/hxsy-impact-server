using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record SceneTransferReceipt(long Id, ushort MapId, uint AreaId, uint EntryEventId, long InstanceId)
{ public Guid MemoryIdentity { get; init; } }
public sealed record SceneTransferMemoryProposal(CharacterLocation Location, CharacterQuestAssetState Quests,
    QuestSceneTransferAsset Transfer);

// Destination/checkpoint and arrival outbox share the caller's transaction.
// Publication failures never repeat acceptance or its inventory/currency effects.
public sealed class SceneTransferStore(BusinessDatabaseTarget databasePath)
{
    internal const string Schema = """
        CREATE TABLE character_scene_transfers (
            id INTEGER PRIMARY KEY,
            character_id INTEGER NOT NULL REFERENCES characters(id),
            map_id INTEGER NOT NULL,
            area_id INTEGER NOT NULL,
            entry_event_id INTEGER NOT NULL,
            instance_id INTEGER NOT NULL CHECK(instance_id>=0),
            arrived INTEGER NOT NULL DEFAULT 0 CHECK(arrived IN(0,1)),
            source_token TEXT,
            completed INTEGER NOT NULL DEFAULT 0 CHECK(completed IN (0,1))
        );
        CREATE INDEX ix_scene_transfer_pending ON character_scene_transfers(character_id,completed);
        CREATE UNIQUE INDEX ix_scene_transfer_source_token ON character_scene_transfers(character_id,source_token) WHERE source_token IS NOT NULL;
        """;

    public static void Register(QuestTransactionalEffects effects, ClientQuestSceneEventCatalog scenes)
    {
        effects.Register(QuestNativeEffects.Transport, e => e.Arguments.Count == 2
            && uint.TryParse(e.Arguments[0], out var map) && uint.TryParse(e.Arguments[1], out var area)
            ? Validate(scenes, map, area) : "Malformed task transport.",
            (db, tx, character, e) => Commit(db, tx, character, scenes, QuestNativeRules.U(e.Arguments[0]), QuestNativeRules.U(e.Arguments[1]), character));
        effects.RegisterMemory(QuestNativeEffects.Transport, (context, effect) =>
            PlanMemory(context, scenes, QuestNativeRules.U(effect.Arguments[0]), QuestNativeRules.U(effect.Arguments[1]), context.CharacterId));
    }

    internal static void PlanMemory(QuestMemoryEffectsContext context, ClientQuestSceneEventCatalog scenes,
        uint map, uint area, long instanceId = 0, Guid? sourceIdentity = null, long? capturedUtcMs = null)
    {
        if (Validate(scenes, map, area) is { } error) throw new InvalidDataException(error);
        var destination = scenes.Transports.Get(map, area).Destination!;
        // Modern task effects retain the exact Map input root/time, including
        // planning delays. Compatibility callers without a captured source keep
        // their existing local fallback; Map-originated callers never resample.
        var planned = PlanFixedMemory(context.Quests, sourceIdentity ?? context.SourceIdentity ?? Guid.NewGuid(), destination, instanceId,
            capturedUtcMs ?? context.CapturedUtcMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        context.Location = planned.Location; context.Quests = planned.Quests;
    }

    // The current Map qualifies the canonical destination before a new common
    // proposal. This planner fixes its root, position and time together with
    // task/inventory changes, and performs no scene load or database access.
    public static SceneTransferMemoryProposal PlanFixedMemory(CharacterQuestAssetState quests, Guid sourceIdentity,
        SceneTransportDestination destination, long instanceId, long capturedUtcMs)
    {
        if (sourceIdentity == Guid.Empty || instanceId < 0 || capturedUtcMs < 0
            || destination.AreaId == 0 && destination.EntryEventId != 0)
            throw new InvalidDataException("Scene transfer requires an original root, valid explicit instance and fixed destination time.");
        var location = new CharacterLocation(destination.MapId, destination.SceneKey, instanceId,
            destination.Position, capturedUtcMs);
        location.Validate();
        var transfer = new QuestSceneTransferAsset(sourceIdentity, destination.MapId, destination.AreaId,
            destination.EntryEventId, instanceId) { Destination = location };
        var prior = quests.SceneTransfers.SingleOrDefault(value => value.Identity == sourceIdentity);
        if (prior is not null)
        {
            if (prior.MapId != transfer.MapId || prior.AreaId != transfer.AreaId || prior.EntryEventId != transfer.EntryEventId
                || prior.InstanceId != transfer.InstanceId || prior.Destination != location)
                throw new InvalidDataException("Original scene transfer root changed its fixed destination.");
            return new(location, quests, prior);
        }
        if (quests.SceneTransfers.Any(value => !value.Completed))
            throw new InvalidDataException("An earlier scene arrival is still pending.");
        return new(location, quests with { SceneTransfers = [.. quests.SceneTransfers, transfer] }, transfer);
    }

    public static string? Validate(ClientQuestSceneEventCatalog scenes, uint map, uint area)
    {
        var result = scenes.Transports.Get(map, area);
        if (result.Destination is not { } d) return result.Diagnostic;
        return d.EntryEventId == 0 ? null : scenes.GetForMap(map, d.EntryEventId).Diagnostic;
    }

    internal static void Commit(BusinessConnection db, BusinessTransaction tx, long character,
        ClientQuestSceneEventCatalog scenes, uint map, uint area, long instanceId = 0)
    {
        if (Validate(scenes, map, area) is { } error) throw new InvalidDataException(error);
        var destination = scenes.Transports.Get(map, area).Destination!;
        using var pending = db.CreateCommand(); pending.Transaction = tx;
        pending.CommandText = "SELECT count(*) FROM character_scene_transfers WHERE character_id=@c AND completed=0;";
        pending.Parameters.AddWithValue("@c", character);
        if ((long)pending.ExecuteScalar()! != 0) throw new InvalidDataException("An earlier scene arrival is still pending.");
        // Explicit local mission admission policy: acceptance gets a character
        // instance. Ordinary scene transport returns to the shared destination.
        // No inference from an unverified Node flag or per-mission special case.
        if (!CharacterLocationStore.Save(db, tx, character, new(destination.MapId, destination.SceneKey, instanceId,
            destination.Position, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())))
            throw new InvalidDataException("Task transport checkpoint superseded.");
        using var save = db.CreateCommand(); save.Transaction = tx;
        save.CommandText = "INSERT INTO character_scene_transfers(character_id,map_id,area_id,entry_event_id,instance_id) VALUES(@c,@map,@area,@event,@instance);";
        save.Parameters.AddWithValue("@c", character); save.Parameters.AddWithValue("@map", destination.MapId);
        save.Parameters.AddWithValue("@area", (long)area); save.Parameters.AddWithValue("@event", (long)destination.EntryEventId);
        save.Parameters.AddWithValue("@instance", instanceId);
        save.ExecuteNonQuery();
        tx.RecordPendingSceneEvents(character, PendingSceneEventKinds.Arrival);
    }

    public SceneTransferReceipt? Pending(long account, long character)
    {
        if (databasePath.Assets is { } assets)
        {
            if (!assets.TryRead(account, character, out var state)) throw new CharacterAssetUnavailableException("Scene transfer owner is not ready.");
            var root = state!.Quests.SceneTransfers.SingleOrDefault(t => !t.Completed);
            return root is null ? null : new(root.PersistedId, root.MapId, root.AreaId, root.EntryEventId, root.InstanceId) { MemoryIdentity = root.Identity };
        }
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT id,map_id,area_id,entry_event_id,instance_id FROM character_scene_transfers WHERE character_id=@c AND completed=0 ORDER BY id LIMIT 1;";
        read.Parameters.AddWithValue("@c", character); using var rows = read.ExecuteReader();
        return rows.Read() ? new(rows.GetInt64(0), checked((ushort)rows.GetInt64(1)),
            checked((uint)rows.GetInt64(2)), checked((uint)rows.GetInt64(3)), rows.GetInt64(4)) : null;
    }

    public void Complete(long account, long character, long receipt)
    {
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var save = db.CreateCommand(); save.Transaction = tx;
        save.CommandText = "UPDATE character_scene_transfers SET completed=1,arrived=1 WHERE character_id=@c AND id=@id;";
        save.Parameters.AddWithValue("@c", character); save.Parameters.AddWithValue("@id", receipt);
        save.ExecuteNonQuery(); tx.Commit();
    }

    public void Complete(long account, long character, SceneTransferReceipt root)
    {
        if (databasePath.Assets is not { } assets) { Complete(account, character, root.Id); return; }
        assets.Mutate(account, character, source =>
        {
            var tasks = source.State.Quests; var prior = tasks.SceneTransfers.SingleOrDefault(t => t.Identity == root.MemoryIdentity);
            if (prior is null) throw new InvalidDataException("Scene transfer root identity is missing.");
            return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
            { Changed = !prior.Completed || !prior.Arrived, Quests = tasks with { SceneTransfers = tasks.SceneTransfers.Select(t => t == prior ? t with { Completed = true, Arrived = true } : t).ToArray() } };
        });
    }
}
