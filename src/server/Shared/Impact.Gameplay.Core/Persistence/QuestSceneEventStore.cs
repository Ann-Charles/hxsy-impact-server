using System.Globalization;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence.ClientData;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record QuestSceneEventRoot(long Id, uint MissionId, uint StartNpc, uint EventId, uint DelaySeconds)
{ public QuestSceneEventKey? MemoryKey { get; init; } }

// Task activation and its projection outbox commit together. Reconnecting restarts
// unfinished control/presentation/transport roots on the new authenticated lease;
// reward or inventory actions are deliberately outside this replayable family.
public sealed class QuestSceneEventStore(BusinessDatabaseTarget databasePath)
{
    internal BusinessDatabaseTarget DatabaseTarget => databasePath;
    internal const string Schema = """
        CREATE TABLE character_quest_scene_events (
            id INTEGER PRIMARY KEY,
            character_id INTEGER NOT NULL REFERENCES characters(id),
            mission_id INTEGER NOT NULL,
            phase INTEGER NOT NULL,
            slot INTEGER NOT NULL,
            start_npc INTEGER NOT NULL,
            event_id INTEGER NOT NULL,
            delay_seconds INTEGER NOT NULL CHECK(delay_seconds BETWEEN 0 AND 3600),
            completed INTEGER NOT NULL DEFAULT 0 CHECK(completed IN (0,1)),
            UNIQUE(character_id,mission_id,phase,slot)
        );
        """;

    public static void Register(QuestTransactionalEffects effects, ClientQuestCatalog missions, ClientQuestSceneEventCatalog scenes)
    {
        string? Validate(QuestEffect effect)
        {
            if (effect.Arguments.Count != 6 || effect.Arguments.Any(a => !uint.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                || effect.Arguments[5] != "0" || uint.Parse(effect.Arguments[4], CultureInfo.InvariantCulture) > 3600)
                return "Malformed task scene event root.";
            var definition = missions.Get(uint.Parse(effect.Arguments[0], CultureInfo.InvariantCulture));
            var phase = (QuestPhase)uint.Parse(effect.Arguments[1], CultureInfo.InvariantCulture);
            return definition is null ? "Missing current mission source." : scenes.GetQuestRoot(definition.Id,
                phase, int.Parse(effect.Arguments[2]), ClientQuestSceneEventCatalog.OriginNpc(definition, phase),
                uint.Parse(effect.Arguments[3], CultureInfo.InvariantCulture)).Diagnostic;
        }
        effects.Register(QuestNativeEffects.SceneEvent, Validate, (db, tx, character, effect) =>
        {
            var n = effect.Arguments.Select(a => uint.Parse(a, CultureInfo.InvariantCulture)).ToArray();
            var mission = missions.Get(n[0])!;
            var originNpc = ClientQuestSceneEventCatalog.OriginNpc(mission, (QuestPhase)n[1]);
            using var insert = db.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO character_quest_scene_events(character_id,mission_id,phase,slot,start_npc,event_id,delay_seconds)
                VALUES(@character,@mission,@phase,@slot,@npc,@event,@delay);
                """;
            insert.Parameters.AddWithValue("@character", character); insert.Parameters.AddWithValue("@mission", (long)n[0]);
            insert.Parameters.AddWithValue("@phase", n[1]); insert.Parameters.AddWithValue("@slot", n[2]);
            insert.Parameters.AddWithValue("@npc", (long)originNpc); insert.Parameters.AddWithValue("@event", (long)n[3]);
            insert.Parameters.AddWithValue("@delay", n[4]); insert.ExecuteNonQuery();
            tx.RecordPendingSceneEvents(character, PendingSceneEventKinds.Quest);
        });
        effects.RegisterMemory(QuestNativeEffects.SceneEvent, (context, effect) =>
        {
            var n = effect.Arguments.Select(a => uint.Parse(a, CultureInfo.InvariantCulture)).ToArray();
            var key = new QuestSceneEventKey(n[0], (QuestPhase)n[1], checked((int)n[2]));
            var roots = context.Quests.SceneEvents.ToDictionary();
            if (roots.TryGetValue(key, out var previous) && !previous.Completed)
                throw new InvalidDataException("Task scene root already exists.");
            var originNpc = ClientQuestSceneEventCatalog.OriginNpc(missions.Get(n[0])!, key.Phase);
            roots[key] = new(key, originNpc, n[3], n[4]) { SourceIdentity = Guid.NewGuid() };
            context.Quests = context.Quests with { SceneEvents = roots };
        });
    }

    public IReadOnlyList<QuestSceneEventRoot> Pending(long account, long character)
    {
        if (databasePath.Assets is { } assets)
        {
            if (!assets.TryRead(account, character, out var state)) throw new CharacterAssetUnavailableException("Task scene owner is not ready.");
            return state!.Quests.SceneEvents.Values.Where(r => !r.Completed).Select(r => new QuestSceneEventRoot(r.PersistedId,
                r.Key.MissionId, r.StartNpc, r.EventId, r.DelaySeconds) { MemoryKey = r.Key }).ToArray();
        }
        if (databasePath.Archive is { } remote)
            return remote.Invoke<QuestSceneEventRoot[]>(ArchiveBusinessOperation.QuestEventRead, new { }, account, character);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var read = db.CreateCommand(); read.Transaction = tx;
        read.CommandText = "SELECT id,mission_id,start_npc,event_id,delay_seconds FROM character_quest_scene_events WHERE character_id=@character AND completed=0 ORDER BY id;";
        read.Parameters.AddWithValue("@character", character);
        using var rows = read.ExecuteReader(); var result = new List<QuestSceneEventRoot>();
        while (rows.Read()) result.Add(new(rows.GetInt64(0), checked((uint)rows.GetInt64(1)), checked((uint)rows.GetInt64(2)),
            checked((uint)rows.GetInt64(3)), checked((uint)rows.GetInt64(4))));
        return result.AsReadOnly();
    }

    public void Complete(long account, long character, long id)
    {
        if (databasePath.Archive is { } remote)
        { remote.Invoke(ArchiveBusinessOperation.QuestEventComplete, new { id }, account, character); return; }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var update = db.CreateCommand(); update.Transaction = tx;
        update.CommandText = "UPDATE character_quest_scene_events SET completed=1 WHERE character_id=@character AND id=@id AND completed=0;";
        update.Parameters.AddWithValue("@character", character); update.Parameters.AddWithValue("@id", id);
        update.ExecuteNonQuery(); tx.Commit();
    }

    public void Complete(long account, long character, QuestSceneEventRoot root)
    {
        if (databasePath.Assets is not { } assets) { Complete(account, character, root.Id); return; }
        assets.Mutate(account, character, source =>
        {
            var tasks = source.State.Quests;
            if (root.MemoryKey is not { } key || !tasks.SceneEvents.TryGetValue(key, out var prior)) throw new InvalidDataException("Task scene root identity is missing.");
            var next = tasks.SceneEvents.ToDictionary(); next[key] = prior with { Completed = true };
            return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
            { Changed = !prior.Completed, Quests = tasks with { SceneEvents = next } };
        });
    }
}
