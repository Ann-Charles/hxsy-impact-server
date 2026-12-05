using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public static partial class CharacterQuestAssetStore
{
    internal static void InstallSceneEventSources(BusinessConnection db, BusinessTransaction tx)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS character_scene_event_sources(
                character_id bigint NOT NULL REFERENCES characters(id),source_id text NOT NULL,
                map_id bigint NOT NULL,event_id bigint NOT NULL,source_sequence bigint NOT NULL,due_utc_ms bigint NOT NULL,
                PRIMARY KEY(character_id,source_id),CHECK(source_sequence>=0),CHECK(due_utc_ms>=0));
            CREATE INDEX IF NOT EXISTS ix_character_scene_event_sources_dispatch
                ON character_scene_event_sources(character_id,map_id,due_utc_ms,source_sequence,source_id);
            CREATE TABLE IF NOT EXISTS character_scene_event_retirements(
                character_id bigint NOT NULL REFERENCES characters(id),retirement_id text NOT NULL,map_id bigint NOT NULL,
                actor_id bigint NOT NULL,lease_token text NOT NULL,last_source_sequence bigint NOT NULL,
                source_count integer NOT NULL,source_hash text NOT NULL,captured_utc_ms bigint NOT NULL,
                queued_source_count integer NOT NULL,queued_source_hash text NOT NULL,
                PRIMARY KEY(character_id,retirement_id),CHECK(last_source_sequence>=0),CHECK(source_count>=0),
                CHECK(queued_source_count>=0),CHECK(captured_utc_ms>=0));
            CREATE INDEX IF NOT EXISTS ix_character_scene_event_retirements_recent
                ON character_scene_event_retirements(character_id,captured_utc_ms DESC);
            INSERT INTO character_scene_event_sources(character_id,source_id,map_id,event_id,source_sequence,due_utc_ms)
                SELECT g.character_id,g.origin_identity,g.map_id,g.root_event_id,0,p.due_utc_ms
                FROM character_scene_event_progress g JOIN character_scene_event_pending p
                    ON p.character_id=g.character_id AND p.run_id=g.run_id
                WHERE g.origin_kind=4 AND g.completed=0 AND g.step_sequence=0 AND g.cursor_event_id IS NULL
                    AND g.queue_sequence=1 AND p.queue_sequence=1 AND p.event_id=g.root_event_id
                    AND NOT EXISTS(SELECT 1 FROM character_scene_event_pending another
                        WHERE another.character_id=g.character_id AND another.run_id=g.run_id AND another.queue_sequence<>1)
                ON CONFLICT(character_id,source_id) DO NOTHING;
            DELETE FROM character_scene_event_progress
                WHERE origin_kind=4 AND completed=0 AND step_sequence=0 AND cursor_event_id IS NULL AND queue_sequence=1
                    AND EXISTS(SELECT 1 FROM character_scene_event_sources s JOIN character_scene_event_pending p
                        ON p.character_id=s.character_id
                        WHERE p.run_id=character_scene_event_progress.run_id AND p.queue_sequence=1
                            AND s.character_id=character_scene_event_progress.character_id AND s.due_utc_ms=p.due_utc_ms
                            AND s.source_id=character_scene_event_progress.origin_identity
                            AND s.map_id=character_scene_event_progress.map_id AND s.event_id=character_scene_event_progress.root_event_id)
                    AND NOT EXISTS(SELECT 1 FROM character_scene_event_pending p
                        WHERE p.character_id=character_scene_event_progress.character_id
                            AND p.run_id=character_scene_event_progress.run_id AND p.queue_sequence<>1);
            """;
        command.ExecuteNonQuery();
    }

    private static IReadOnlyList<CharacterSceneEventPending> LoadSceneEventSources(BusinessConnection db,
        BusinessTransaction tx, long character)
    {
        using var command = Command(db, tx, character, "SELECT source_id,map_id,event_id,source_sequence,due_utc_ms FROM character_scene_event_sources WHERE character_id=@character ORDER BY due_utc_ms,source_sequence,source_id;");
        using var rows = command.ExecuteReader(); var result = new List<CharacterSceneEventPending>();
        while (rows.Read()) result.Add(new(Guid.ParseExact(rows.GetString(0), "N"), checked((uint)rows.GetInt64(1)),
            checked((uint)rows.GetInt64(2)), rows.GetInt64(3), rows.GetInt64(4)));
        return result;
    }

    private static IReadOnlyList<CharacterSceneEventRetirementReceipt> LoadSceneEventRetirement(BusinessConnection db,
        BusinessTransaction tx, long character)
    {
        // Completed history is durable receipt metadata. Load only the latest
        // proof as the saved baseline; normal ACK retires its memory copy.
        using var command = Command(db, tx, character, "SELECT retirement_id,map_id,actor_id,lease_token,last_source_sequence,source_count,source_hash,captured_utc_ms,queued_source_count,queued_source_hash FROM character_scene_event_retirements WHERE character_id=@character ORDER BY captured_utc_ms DESC,retirement_id DESC LIMIT 1;");
        using var rows = command.ExecuteReader();
        return rows.Read() ? [new(Guid.ParseExact(rows.GetString(0), "N"), checked((uint)rows.GetInt64(1)),
            new ScenePlayerLease(checked((uint)rows.GetInt64(2)), Guid.ParseExact(rows.GetString(3), "N")),
            rows.GetInt64(4), rows.GetInt32(5), rows.GetString(6), rows.GetInt64(7))
            { QueuedSourceCount = rows.GetInt32(8), QueuedSourceHash = rows.GetString(9) }] : [];
    }

    private static void SaveSceneEventSources(BusinessConnection db, BusinessTransaction tx, long character,
        CharacterQuestAssetState before, CharacterQuestAssetState after)
    {
        before = before.NormalizeScenePendingSources(); after = after.NormalizeScenePendingSources();
        var original = before.PendingSceneEvents.ToDictionary(value => value.SourceId);
        var current = after.PendingSceneEvents.ToDictionary(value => value.SourceId);
        foreach (var chunk in original.Keys.Except(current.Keys).Chunk(128))
        {
            using var remove = Command(db, tx, character, "DELETE FROM character_scene_event_sources WHERE character_id=@character AND source_id IN("
                + string.Join(',', chunk.Select((_, index) => "@source" + index)) + ");");
            for (var index = 0; index < chunk.Length; index++) remove.Parameters.AddWithValue("@source" + index, chunk[index].ToString("N"));
            if (remove.ExecuteNonQuery() != chunk.Length) throw new InvalidDataException("A fixed queued scene source disappeared before its asset batch.");
        }
        foreach (var source in after.PendingSceneEvents)
            if (original.TryGetValue(source.SourceId, out var previous) && previous != source)
                throw new InvalidDataException("Original compact scene source changed before persistence.");
        foreach (var chunk in after.PendingSceneEvents.Where(value => !original.ContainsKey(value.SourceId)).Chunk(128))
        {
            using var insert = Command(db, tx, character, "INSERT INTO character_scene_event_sources(character_id,source_id,map_id,event_id,source_sequence,due_utc_ms) VALUES "
                + string.Join(',', chunk.Select((_, index) => $"(@character,@source{index},@map{index},@event{index},@sequence{index},@due{index})"))
                + " ON CONFLICT(character_id,source_id) DO UPDATE SET source_id=excluded.source_id WHERE character_scene_event_sources.map_id=excluded.map_id AND character_scene_event_sources.event_id=excluded.event_id AND character_scene_event_sources.source_sequence=excluded.source_sequence AND character_scene_event_sources.due_utc_ms=excluded.due_utc_ms;");
            for (var index = 0; index < chunk.Length; index++)
            {
                var source = chunk[index];
                insert.Parameters.AddWithValue("@source" + index, source.SourceId.ToString("N")); insert.Parameters.AddWithValue("@map" + index, (long)source.MapId);
                insert.Parameters.AddWithValue("@event" + index, (long)source.EventId); insert.Parameters.AddWithValue("@sequence" + index, source.SourceSequence);
                insert.Parameters.AddWithValue("@due" + index, source.DueUtcMs);
            }
            if (insert.ExecuteNonQuery() != chunk.Length) throw new InvalidDataException("Compact scene producer replay changed its fixed source.");
        }
        var priorReceipts = before.SceneEventRetirements.ToDictionary(value => value.RetirementId);
        foreach (var receipt in after.SceneEventRetirements)
        {
            if (priorReceipts.TryGetValue(receipt.RetirementId, out var previous))
            {
                if (previous != receipt) throw new InvalidDataException("Scene retirement receipt changed within its fixed root.");
                continue;
            }
            using var write = Command(db, tx, character, """
                INSERT INTO character_scene_event_retirements(character_id,retirement_id,map_id,actor_id,lease_token,
                    last_source_sequence,source_count,source_hash,captured_utc_ms,queued_source_count,queued_source_hash)
                VALUES(@character,@root,@map,@actor,@lease,@sequence,@count,@hash,@captured,@queued,@queued_hash)
                ON CONFLICT(character_id,retirement_id) DO UPDATE SET retirement_id=excluded.retirement_id
                WHERE character_scene_event_retirements.map_id=excluded.map_id AND character_scene_event_retirements.actor_id=excluded.actor_id
                    AND character_scene_event_retirements.lease_token=excluded.lease_token
                    AND character_scene_event_retirements.last_source_sequence=excluded.last_source_sequence
                    AND character_scene_event_retirements.source_count=excluded.source_count AND character_scene_event_retirements.source_hash=excluded.source_hash
                    AND character_scene_event_retirements.captured_utc_ms=excluded.captured_utc_ms
                    AND character_scene_event_retirements.queued_source_count=excluded.queued_source_count
                    AND character_scene_event_retirements.queued_source_hash=excluded.queued_source_hash;
                """);
            write.Parameters.AddWithValue("@root", receipt.RetirementId.ToString("N")); write.Parameters.AddWithValue("@map", (long)receipt.MapId);
            write.Parameters.AddWithValue("@actor", (long)receipt.Owner.ActorId); write.Parameters.AddWithValue("@lease", receipt.Owner.Token.ToString("N"));
            write.Parameters.AddWithValue("@sequence", receipt.LastSourceSequence); write.Parameters.AddWithValue("@count", receipt.SourceCount);
            write.Parameters.AddWithValue("@hash", receipt.SourceHash); write.Parameters.AddWithValue("@captured", receipt.CapturedUtcMs);
            write.Parameters.AddWithValue("@queued", receipt.QueuedSourceCount); write.Parameters.AddWithValue("@queued_hash", receipt.QueuedSourceHash);
            if (write.ExecuteNonQuery() != 1) throw new InvalidDataException("Scene retirement replay differs from its committed proof.");
        }
    }
}
