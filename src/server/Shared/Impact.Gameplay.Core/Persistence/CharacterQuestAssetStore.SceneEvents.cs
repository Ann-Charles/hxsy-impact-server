using Impact.Map.Runtime;
using Impact.Server.Domain.Quests;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public static partial class CharacterQuestAssetStore
{
    internal static string? EncodeNativeGatewaySelection(SceneGatewaySelection? selection)
        => selection is null ? null : System.Text.Encoding.UTF8.GetString(ArchiveJson.Canonicalize(ArchiveJson.ToElement(selection)));
    internal static SceneGatewaySelection DecodeNativeGatewaySelection(string value)
    {
        using var document = System.Text.Json.JsonDocument.Parse(value);
        return ArchiveJson.DeserializeValue<SceneGatewaySelection>(document.RootElement);
    }
    private static Guid LegacyQuestSceneIdentity(long character, long row)
        => new(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"legacy-quest-scene/{character}/{row}"))).AsSpan(0, 16));

    internal static void InstallSceneEventProgress(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS character_scene_event_progress(
                character_id bigint NOT NULL REFERENCES characters(id),run_id text NOT NULL,
                origin_kind integer NOT NULL,origin_identity text NOT NULL,
                mission_id bigint NOT NULL,phase integer NOT NULL,source_slot integer NOT NULL,
                map_id bigint NOT NULL,root_event_id bigint NOT NULL,start_npc bigint NOT NULL,
                delay_seconds bigint NOT NULL,step_sequence bigint NOT NULL,queue_sequence bigint NOT NULL,
                cursor_event_id bigint,cursor_branch integer,cursor_action integer,cursor_accepted integer,
                completed integer NOT NULL DEFAULT 0 CHECK(completed IN(0,1)),
                termination integer NOT NULL DEFAULT 0 CHECK(termination IN(0,1,2)),native_gateway_selection text,
                PRIMARY KEY(character_id,run_id),CHECK(step_sequence>=0),CHECK(queue_sequence>=0));
            CREATE TABLE IF NOT EXISTS character_scene_event_pending(
                character_id bigint NOT NULL,run_id text NOT NULL,queue_sequence bigint NOT NULL,
                event_id bigint NOT NULL,due_utc_ms bigint NOT NULL,
                PRIMARY KEY(character_id,run_id,queue_sequence),
                FOREIGN KEY(character_id,run_id) REFERENCES character_scene_event_progress(character_id,run_id)
                    ON DELETE CASCADE,CHECK(queue_sequence>0),CHECK(due_utc_ms>=0));
            CREATE INDEX IF NOT EXISTS ix_character_scene_event_progress_pending
                ON character_scene_event_progress(character_id,run_id) WHERE completed=0;
            """;
        command.ExecuteNonQuery();
        if (db.IsPostgres)
        {
            Postgres.PostgresQuestGatewaySelectionSchema.Create(db, tx);
            Postgres.PostgresQuestClientTriggerSchema.Create(db, tx);
        }
        else
        {
            command.CommandText = "PRAGMA table_info(character_scene_event_progress);";
            var found = false;
            using (var columns = command.ExecuteReader())
                while (columns.Read()) found |= columns.GetString(1) == "native_gateway_selection";
            if (!found)
            { command.CommandText = "ALTER TABLE character_scene_event_progress ADD COLUMN native_gateway_selection text;"; command.ExecuteNonQuery(); }
            command.CommandText = "PRAGMA table_info(character_asset_state);"; found = false;
            using (var columns = command.ExecuteReader())
                while (columns.Read()) found |= columns.GetString(1) == "pending_client_trigger";
            if (!found)
            { command.CommandText = "ALTER TABLE character_asset_state ADD COLUMN pending_client_trigger text;"; command.ExecuteNonQuery(); }
        }
    }

    private static IReadOnlyList<CharacterSceneEventAssetProgress> LoadSceneEventProgress(
        BusinessConnection db, BusinessTransaction tx, long character)
    {
        var queue = new Dictionary<Guid, List<MapSceneEventScheduled>>();
        using (var command = Command(db, tx, character, "SELECT p.run_id,p.event_id,p.due_utc_ms,p.queue_sequence FROM character_scene_event_pending p JOIN character_scene_event_progress g ON g.character_id=p.character_id AND g.run_id=p.run_id WHERE p.character_id=@character AND g.completed=0 ORDER BY p.due_utc_ms,p.queue_sequence;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read())
            {
                var run = Guid.ParseExact(rows.GetString(0), "N");
                if (!queue.TryGetValue(run, out var pending)) queue[run] = pending = [];
                pending.Add(new(checked((uint)rows.GetInt64(1)), rows.GetInt64(2), rows.GetInt64(3)));
            }
        var result = new List<CharacterSceneEventAssetProgress>();
        using (var command = Command(db, tx, character, "SELECT run_id,origin_kind,origin_identity,mission_id,phase,source_slot,map_id,root_event_id,start_npc,delay_seconds,step_sequence,queue_sequence,cursor_event_id,cursor_branch,cursor_action,cursor_accepted,termination,native_gateway_selection FROM character_scene_event_progress WHERE character_id=@character AND completed=0 ORDER BY run_id;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read())
            {
                var run = Guid.ParseExact(rows.GetString(0), "N");
                var kind = (MapSceneEventOriginKind)rows.GetInt32(1);
                var origin = new MapSceneEventOrigin(run, kind, checked((uint)rows.GetInt64(6)),
                    checked((uint)rows.GetInt64(7)), checked((uint)rows.GetInt64(8)), checked((uint)rows.GetInt64(9)))
                {
                    OriginIdentity = Guid.ParseExact(rows.GetString(2), "N"),
                    NativeGatewaySelection = rows.IsDBNull(17) ? null : DecodeNativeGatewaySelection(rows.GetString(17)),
                    QuestKey = kind == MapSceneEventOriginKind.Quest
                        ? new(checked((uint)rows.GetInt64(3)), (QuestPhase)rows.GetInt32(4), rows.GetInt32(5)) : null
                };
                var cursor = rows.IsDBNull(12) ? null : new MapSceneEventCursor(checked((uint)rows.GetInt64(12)),
                    rows.GetInt32(13), rows.GetInt32(14), rows.IsDBNull(15) ? null : rows.GetInt32(15) != 0);
                result.Add(new(origin, new(rows.GetInt64(10), rows.GetInt64(11), queue.GetValueOrDefault(run) ?? [], cursor, false)
                    { Termination = (MapSceneEventTermination)rows.GetInt32(16) }));
            }
        return result;
    }

    private static void SaveSceneEventProgress(BusinessConnection db, BusinessTransaction tx, long character,
        IReadOnlyList<CharacterSceneEventAssetProgress> before, IReadOnlyList<CharacterSceneEventAssetProgress> after)
    {
        var original = before.ToDictionary(value => value.Origin.RunId);
        foreach (var current in after)
        {
            var prior = original.GetValueOrDefault(current.Origin.RunId);
            if (prior is not null && prior.Progress.StepSequence == current.Progress.StepSequence)
            {
                if (prior.Origin != current.Origin || prior.Progress.QueueSequence != current.Progress.QueueSequence
                    || prior.Progress.Cursor != current.Progress.Cursor || prior.Progress.Completed != current.Progress.Completed
                    || prior.Progress.Termination != current.Progress.Termination
                    || !prior.Progress.Pending.SequenceEqual(current.Progress.Pending))
                    throw new InvalidDataException("Scene graph replay changed a previously fixed saved step.");
                continue;
            }
            var origin = current.Origin; var progress = current.Progress; var cursor = progress.Cursor;
            using var write = Command(db, tx, character, """
                INSERT INTO character_scene_event_progress(character_id,run_id,origin_kind,origin_identity,
                    mission_id,phase,source_slot,map_id,root_event_id,start_npc,delay_seconds,step_sequence,queue_sequence,
                    cursor_event_id,cursor_branch,cursor_action,cursor_accepted,completed,termination,native_gateway_selection)
                VALUES(@character,@run,@kind,@origin,@mission,@phase,@slot,@map,@root,@npc,@delay,@step,@queue,
                    @event,@branch,@action,@accepted,@completed,@termination,@native)
                ON CONFLICT(character_id,run_id) DO UPDATE SET step_sequence=excluded.step_sequence,
                    queue_sequence=excluded.queue_sequence,cursor_event_id=excluded.cursor_event_id,
                    cursor_branch=excluded.cursor_branch,cursor_action=excluded.cursor_action,
                    cursor_accepted=excluded.cursor_accepted,completed=excluded.completed,termination=excluded.termination
                WHERE character_scene_event_progress.origin_kind=excluded.origin_kind
                    AND character_scene_event_progress.origin_identity=excluded.origin_identity
                    AND character_scene_event_progress.mission_id=excluded.mission_id
                    AND character_scene_event_progress.phase=excluded.phase
                    AND character_scene_event_progress.source_slot=excluded.source_slot
                    AND character_scene_event_progress.map_id=excluded.map_id
                    AND character_scene_event_progress.root_event_id=excluded.root_event_id
                    AND character_scene_event_progress.start_npc=excluded.start_npc
                    AND character_scene_event_progress.delay_seconds=excluded.delay_seconds
                    AND COALESCE(character_scene_event_progress.native_gateway_selection,'')=COALESCE(excluded.native_gateway_selection,'')
                    AND character_scene_event_progress.step_sequence<excluded.step_sequence
                    AND character_scene_event_progress.completed=0;
                """);
            write.Parameters.AddWithValue("@run", origin.RunId.ToString("N"));
            write.Parameters.AddWithValue("@kind", (int)origin.Kind); write.Parameters.AddWithValue("@origin", origin.OriginIdentity.ToString("N"));
            write.Parameters.AddWithValue("@mission", (long)(origin.QuestKey?.MissionId ?? 0));
            write.Parameters.AddWithValue("@phase", origin.QuestKey is { } key ? (int)key.Phase : 0);
            write.Parameters.AddWithValue("@slot", origin.QuestKey?.SourceSlot ?? 0);
            write.Parameters.AddWithValue("@map", (long)origin.MapId); write.Parameters.AddWithValue("@root", (long)origin.RootEventId);
            write.Parameters.AddWithValue("@npc", (long)origin.StartNpc); write.Parameters.AddWithValue("@delay", (long)origin.DelaySeconds);
            write.Parameters.AddWithValue("@step", progress.StepSequence); write.Parameters.AddWithValue("@queue", progress.QueueSequence);
            write.Parameters.AddWithValue("@event", cursor is null ? DBNull.Value : (long)cursor.EventId);
            write.Parameters.AddWithValue("@branch", cursor is null ? DBNull.Value : cursor.BranchIndex);
            write.Parameters.AddWithValue("@action", cursor is null ? DBNull.Value : cursor.ActionIndex);
            write.Parameters.AddWithValue("@accepted", cursor?.BranchAccepted is { } accepted ? accepted ? 1 : 0 : DBNull.Value);
            write.Parameters.AddWithValue("@completed", progress.Completed ? 1 : 0);
            write.Parameters.AddWithValue("@termination", (int)progress.Termination);
            write.Parameters.AddWithValue("@native", (object?)EncodeNativeGatewaySelection(origin.NativeGatewaySelection) ?? DBNull.Value);
            if (write.ExecuteNonQuery() != 1)
            {
                Console.Error.WriteLine($"SaveSceneEventProgress mismatch: character={character}; run={origin.RunId:N}; kind={origin.Kind}; map={origin.MapId}; root={origin.RootEventId}; step={progress.StepSequence}; completed={progress.Completed}; priorStep={prior?.Progress.StepSequence.ToString() ?? "null"}; priorCompleted={prior?.Progress.Completed.ToString() ?? "null"}");
                throw new InvalidDataException("Scene graph saved origin or progress differs from its owner.");
            }
            var pendingBefore = (prior?.Progress.Pending ?? []).ToDictionary(value => value.Sequence);
            var pendingAfter = progress.Pending.ToDictionary(value => value.Sequence);
            foreach (var removed in pendingBefore.Keys.Except(pendingAfter.Keys))
            {
                using var clear = Command(db, tx, character, "DELETE FROM character_scene_event_pending WHERE character_id=@character AND run_id=@run AND queue_sequence=@queue;");
                clear.Parameters.AddWithValue("@run", origin.RunId.ToString("N")); clear.Parameters.AddWithValue("@queue", removed);
                if (clear.ExecuteNonQuery() != 1) throw new InvalidDataException("Original scene callback disappeared before its asset batch.");
            }
            foreach (var item in progress.Pending)
            {
                if (pendingBefore.TryGetValue(item.Sequence, out var saved))
                {
                    if (saved != item) throw new InvalidDataException("Scene graph callback changed its original fixed deadline.");
                    continue;
                }
                using var insert = Command(db, tx, character, "INSERT INTO character_scene_event_pending(character_id,run_id,queue_sequence,event_id,due_utc_ms) VALUES(@character,@run,@queue,@event,@due);");
                insert.Parameters.AddWithValue("@run", origin.RunId.ToString("N")); insert.Parameters.AddWithValue("@queue", item.Sequence);
                insert.Parameters.AddWithValue("@event", (long)item.EventId); insert.Parameters.AddWithValue("@due", item.DueUtcMs);
                insert.ExecuteNonQuery();
            }
        }
    }
}
