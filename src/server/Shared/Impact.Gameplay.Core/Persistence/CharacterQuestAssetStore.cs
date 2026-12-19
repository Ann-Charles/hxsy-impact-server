using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

// Caller owns role authorization/version, batch receipt and transaction commit.
// Never opens a connection or publishes game state.
public static partial class CharacterQuestAssetStore
{
    public static CharacterQuestAssetState Load(BusinessConnection db, BusinessTransaction tx, long account, long character)
    {
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var progress = new Dictionary<uint, QuestProgress>();
        using (var command = Command(db, tx, character, "SELECT mission_id,status,revision FROM character_quests WHERE character_id=@character;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read())
            {
                var mission = checked((uint)rows.GetInt64(0));
                progress.Add(mission, new(mission, (QuestStatus)rows.GetInt32(1), rows.GetInt64(2)));
            }
        var objectives = new Dictionary<QuestObjectiveKey, long>();
        using (var command = Command(db, tx, character, "SELECT mission_id,source_slot,count FROM character_quest_objectives WHERE character_id=@character;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read()) objectives.Add(new(checked((uint)rows.GetInt64(0)), rows.GetInt32(1)), rows.GetInt64(2));
        // Historical durable receipts remain in PG. The bounded cache serves
        // the current authoritative event producer; it is not client authority.
        var receipts = new Dictionary<QuestEventReceiptKey, uint>();
        using (var command = Command(db, tx, character, "SELECT event_kind,source_id,template_id FROM character_quest_event_receipts WHERE character_id=@character ORDER BY source_id DESC LIMIT 512;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read()) receipts.Add(new((QuestObjectiveEventKind)rows.GetInt32(0), Guid.ParseExact(rows.GetString(1), "N")), checked((uint)rows.GetInt64(2)));
        var sceneEvents = new Dictionary<QuestSceneEventKey, QuestSceneAssetEvent>();
        using (var command = Command(db, tx, character, "SELECT id,mission_id,phase,slot,start_npc,event_id,delay_seconds,source_token FROM character_quest_scene_events WHERE character_id=@character AND completed=0;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read())
            {
                var key = new QuestSceneEventKey(checked((uint)rows.GetInt64(1)), (QuestPhase)rows.GetInt32(2), rows.GetInt32(3));
                var identity = rows.IsDBNull(7) ? LegacyQuestSceneIdentity(character, rows.GetInt64(0)) : Guid.ParseExact(rows.GetString(7), "N");
                sceneEvents.Add(key, new(key, checked((uint)rows.GetInt64(4)), checked((uint)rows.GetInt64(5)), checked((uint)rows.GetInt64(6)), rows.GetInt64(0))
                    { SourceIdentity = identity });
            }
        var transfers = new List<QuestSceneTransferAsset>();
        using (var command = Command(db, tx, character, "SELECT id,map_id,area_id,entry_event_id,instance_id,source_token,arrived FROM character_scene_transfers WHERE character_id=@character AND completed=0 ORDER BY id;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read()) transfers.Add(new(rows.IsDBNull(5) ? LegacyOutboxIdentity("transfer", character, rows.GetInt64(0)) : Guid.ParseExact(rows.GetString(5), "N"), checked((ushort)rows.GetInt64(1)), checked((uint)rows.GetInt64(2)), checked((uint)rows.GetInt64(3)), rows.GetInt64(4), rows.GetInt64(0))
                { Arrived = rows.GetBoolean(6) });
        var bars = HotbarStore.Read(db, tx, character);
        var items = new List<QuestItemSceneAsset>();
        using (var command = Command(db, tx, character, "SELECT id,item_id,map_id,event_id,source_token FROM character_item_scene_events WHERE character_id=@character AND completed=0 ORDER BY id;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read()) items.Add(new(rows.IsDBNull(4) ? LegacyOutboxIdentity("item-event", character, rows.GetInt64(0)) : Guid.ParseExact(rows.GetString(4), "N"), checked((uint)rows.GetInt64(1)), checked((uint)rows.GetInt64(2)), checked((uint)rows.GetInt64(3)), rows.GetInt64(0)));
        var buffs = new Dictionary<uint, QuestPersistentSceneBuff>();
        using (var command = Command(db, tx, character, "SELECT effect_id,level,stack,expires_utc_ms,restore_without_once FROM character_scene_buffs WHERE character_id=@character;"))
        using (var rows = command.ExecuteReader())
            while (rows.Read()) buffs.Add(checked((uint)rows.GetInt64(0)), new(checked((ushort)rows.GetInt64(1)), checked((ushort)rows.GetInt64(2)), rows.GetInt64(3), rows.GetBoolean(4)));
        return (new CharacterQuestAssetState
        {
            Progress = progress, Objectives = objectives, EventReceipts = receipts, ReceiptOrder = receipts.Keys.ToArray(),
            SceneEvents = sceneEvents, SceneTransfers = transfers, ItemSceneEvents = items, SceneBuffs = buffs, HasHotbars = bars.Count != 0,
            SceneEventProgress = LoadSceneEventProgress(db, tx, character),
            CompletedSceneSources = LoadCompletedSceneSources(db, tx, character),
            PendingSceneEvents = LoadSceneEventSources(db, tx, character),
            PendingClientTrigger = LoadPendingClientTrigger(db, tx, character),
            SceneEventRetirements = LoadSceneEventRetirement(db, tx, character),
            Hotbars = bars.Count == 0 ? CharacterQuestAssetState.Empty.Hotbars : bars
        }).Freeze();
    }

    private static IReadOnlyList<CompletedSceneEventSource> LoadCompletedSceneSources(BusinessConnection db, BusinessTransaction tx, long character)
    {
        using var query = Command(db, tx, character, "SELECT DISTINCT map_id,root_event_id,step_sequence FROM character_scene_event_progress WHERE character_id=@character AND origin_kind=@kind AND completed=1 AND termination=0 AND map_id>0 AND root_event_id>0 AND step_sequence>0 ORDER BY map_id,root_event_id,step_sequence;");
        query.Parameters.AddWithValue("@kind", (int)Impact.Map.Runtime.MapSceneEventOriginKind.Runtime);
        using var rows = query.ExecuteReader(); var values = new List<CompletedSceneEventSource>();
        while (rows.Read())
        {
            if (values.Count >= CharacterQuestAssetState.MaximumTerminalSceneGraphs) throw new InvalidDataException("Completed scene evidence exceeds the role source budget.");
            values.Add(new(checked((uint)rows.GetInt64(0)), checked((uint)rows.GetInt64(1)), rows.GetInt64(2)));
        }
        return values.AsReadOnly();
    }

    public static void Save(BusinessConnection db, BusinessTransaction tx, long character,
        CharacterQuestAssetState before, CharacterQuestAssetState after)
    {
        if (tx.Connection != db || tx.ReadOnly) throw new InvalidOperationException("Task assets require their caller's writable transaction.");
        foreach (var mission in before.Progress.Keys.Except(after.Progress.Keys))
        { using var command = Command(db, tx, character, "DELETE FROM character_quests WHERE character_id=@character AND mission_id=@mission;"); command.Parameters.AddWithValue("@mission", (long)mission); command.ExecuteNonQuery(); }
        foreach (var (mission, task) in after.Progress)
            if (before.Progress.GetValueOrDefault(mission) != task) QuestStore.Write(db, tx, character, task);
        foreach (var key in before.Objectives.Keys.Except(after.Objectives.Keys).Where(k => after.Progress.ContainsKey(k.MissionId)))
        { using var command = ObjectiveCommand(db, tx, character, key, "DELETE FROM character_quest_objectives WHERE character_id=@character AND mission_id=@mission AND source_slot=@slot;"); command.ExecuteNonQuery(); }
        foreach (var (key, count) in after.Objectives)
            if (!before.Objectives.TryGetValue(key, out var prior) || prior != count)
            {
                using var command = ObjectiveCommand(db, tx, character, key, "INSERT INTO character_quest_objectives(character_id,mission_id,source_slot,count) VALUES(@character,@mission,@slot,@count) ON CONFLICT(character_id,mission_id,source_slot) DO UPDATE SET count=excluded.count;");
                command.Parameters.AddWithValue("@count", count); command.ExecuteNonQuery();
            }
        foreach (var (key, template) in after.EventReceipts)
            if (!before.EventReceipts.ContainsKey(key))
            {
                using var command = Command(db, tx, character, "INSERT INTO character_quest_event_receipts(character_id,event_kind,source_id,template_id) VALUES(@character,@kind,@source,@template) ON CONFLICT DO NOTHING;");
                command.Parameters.AddWithValue("@kind", (int)key.Kind); command.Parameters.AddWithValue("@source", key.SourceId.ToString("N")); command.Parameters.AddWithValue("@template", (long)template);
                if (command.ExecuteNonQuery() == 0)
                {
                    command.CommandText = "SELECT template_id FROM character_quest_event_receipts WHERE character_id=@character AND event_kind=@kind AND source_id=@source;";
                    if (Convert.ToInt64(command.ExecuteScalar()) != template) throw new InvalidDataException("Task event replay identity differs.");
                    throw new CharacterAssetVersionConflictException("An already persisted task source cannot authorize another asset batch.");
                }
            }
        // A role may abandon then reaccept before its async prefix is saved.
        // Retire only exact captured old incarnations before the existing
        // guarded upsert installs the new one. No extra connection or Flush.
        foreach (var retired in after.RetiredQuestSceneSources)
        {
            using var retire = Command(db, tx, character, """
                UPDATE character_quest_scene_events SET completed=1
                WHERE character_id=@character AND mission_id=@mission AND phase=@phase AND slot=@slot
                    AND start_npc=@npc AND event_id=@event AND delay_seconds=@delay
                    AND (source_token=@source OR (source_token IS NULL AND id=@id));
                """);
            retire.Parameters.AddWithValue("@mission", (long)retired.Key.MissionId);
            retire.Parameters.AddWithValue("@phase", (int)retired.Key.Phase); retire.Parameters.AddWithValue("@slot", retired.Key.SourceSlot);
            retire.Parameters.AddWithValue("@npc", (long)retired.StartNpc); retire.Parameters.AddWithValue("@event", (long)retired.EventId);
            retire.Parameters.AddWithValue("@delay", (long)retired.DelaySeconds); retire.Parameters.AddWithValue("@id", retired.PersistedId);
            retire.Parameters.AddWithValue("@source", retired.SourceIdentity.ToString("N"));
            // Zero is valid when this old root was created and retired in the
            // same not-yet-saved prefix. A foreign live source still fails the
            // original upsert identity guard below.
            retire.ExecuteNonQuery();
        }
        foreach (var (key, root) in after.SceneEvents)
            if (before.SceneEvents.GetValueOrDefault(key) != root)
            {
                using var command = Command(db, tx, character, "INSERT INTO character_quest_scene_events(character_id,mission_id,phase,slot,start_npc,event_id,delay_seconds,completed,source_token) VALUES(@character,@mission,@phase,@slot,@npc,@event,@delay,@completed,@source) ON CONFLICT(character_id,mission_id,phase,slot) DO UPDATE SET completed=excluded.completed,source_token=excluded.source_token WHERE character_quest_scene_events.start_npc=excluded.start_npc AND character_quest_scene_events.event_id=excluded.event_id AND character_quest_scene_events.delay_seconds=excluded.delay_seconds AND (character_quest_scene_events.source_token IS NULL OR character_quest_scene_events.source_token=excluded.source_token OR character_quest_scene_events.completed=1);");
                command.Parameters.AddWithValue("@mission", (long)key.MissionId); command.Parameters.AddWithValue("@phase", (int)key.Phase); command.Parameters.AddWithValue("@slot", key.SourceSlot);
                command.Parameters.AddWithValue("@npc", (long)root.StartNpc); command.Parameters.AddWithValue("@event", (long)root.EventId); command.Parameters.AddWithValue("@delay", (long)root.DelaySeconds); command.Parameters.AddWithValue("@completed", root.Completed ? 1 : 0);
                command.Parameters.AddWithValue("@source", root.SourceIdentity == Guid.Empty ? DBNull.Value : root.SourceIdentity.ToString("N"));
                if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Task scene root differs from its source identity.");
            }
        // Completed outboxes may leave the active memory view after ACK. That
        // is retirement, never an instruction to delete their durable history.
        foreach (var transfer in after.SceneTransfers)
        {
            var previous = before.SceneTransfers.SingleOrDefault(t => t.Identity == transfer.Identity);
            if (previous == transfer) continue;
            using var command = Command(db, tx, character, previous is null
                ? "INSERT INTO character_scene_transfers(character_id,map_id,area_id,entry_event_id,instance_id,completed,source_token,arrived) VALUES(@character,@map,@area,@event,@instance,@completed,@source,@arrived);"
                : transfer.PersistedId > 0 ? "UPDATE character_scene_transfers SET completed=@completed,arrived=@arrived,source_token=@source WHERE character_id=@character AND id=@id AND (source_token IS NULL OR source_token=@source);"
                : "UPDATE character_scene_transfers SET completed=@completed,arrived=@arrived WHERE character_id=@character AND source_token=@source;");
            command.Parameters.AddWithValue("@map", transfer.MapId); command.Parameters.AddWithValue("@area", (long)transfer.AreaId); command.Parameters.AddWithValue("@event", (long)transfer.EntryEventId);
            command.Parameters.AddWithValue("@instance", transfer.InstanceId); command.Parameters.AddWithValue("@id", transfer.PersistedId); command.Parameters.AddWithValue("@completed", transfer.Completed ? 1 : 0);
            command.Parameters.AddWithValue("@source", transfer.Identity.ToString("N"));
            command.Parameters.AddWithValue("@arrived", transfer.Arrived ? 1 : 0);
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Task transfer outbox identity differs.");
        }
        for (ushort bar = 0; bar < HotbarPackets.BarCount; bar++)
            for (ushort slot = 0; slot < HotbarPackets.SlotsPerBar; slot++)
                if (after.HasHotbars && (!before.HasHotbars || before.Hotbars[bar][slot] != after.Hotbars[bar][slot]))
                    HotbarStore.Save(db, tx, character, new(bar, slot, after.Hotbars[bar][slot]));
        foreach (var effect in before.SceneBuffs.Keys.Except(after.SceneBuffs.Keys))
            ItemUseStore.RemoveSceneBuff(db, tx, character, effect);
        foreach (var (effect, buff) in after.SceneBuffs)
            if (before.SceneBuffs.GetValueOrDefault(effect) != buff)
            {
                using var command = Command(db, tx, character, "INSERT INTO character_scene_buffs(character_id,effect_id,level,stack,expires_utc_ms,restore_without_once) VALUES(@character,@effect,@level,@stack,@expires,@restore) ON CONFLICT(character_id,effect_id) DO UPDATE SET level=excluded.level,stack=excluded.stack,expires_utc_ms=excluded.expires_utc_ms,restore_without_once=excluded.restore_without_once;");
                command.Parameters.AddWithValue("@effect", (long)effect); command.Parameters.AddWithValue("@level", (int)buff.Level); command.Parameters.AddWithValue("@stack", (int)buff.Stack);
                command.Parameters.AddWithValue("@expires", buff.ExpiresUtcMs); command.Parameters.AddWithValue("@restore", buff.RestoreWithoutOnce ? 1 : 0); command.ExecuteNonQuery();
            }
        foreach (var root in after.ItemSceneEvents)
        {
            var prior = before.ItemSceneEvents.SingleOrDefault(r => r.Identity == root.Identity);
            if (prior == root) continue;
            using var command = Command(db, tx, character, prior is null
                ? "INSERT INTO character_item_scene_events(character_id,item_id,map_id,event_id,completed,source_token) VALUES(@character,@item,@map,@event,@completed,@source);"
                : root.PersistedId > 0 ? "UPDATE character_item_scene_events SET completed=@completed,source_token=@source WHERE character_id=@character AND id=@id AND (source_token IS NULL OR source_token=@source);"
                : "UPDATE character_item_scene_events SET completed=@completed WHERE character_id=@character AND source_token=@source;");
            command.Parameters.AddWithValue("@id", root.PersistedId); command.Parameters.AddWithValue("@item", (long)root.ItemId); command.Parameters.AddWithValue("@map", (long)root.MapId);
            command.Parameters.AddWithValue("@event", (long)root.EventId); command.Parameters.AddWithValue("@completed", root.Completed ? 1 : 0);
            command.Parameters.AddWithValue("@source", root.Identity.ToString("N"));
            if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Item scene outbox identity differs.");
        }
        foreach (var audit in after.PendingExperienceAudits)
            if (!before.PendingExperienceAudits.Any(a => a.Id == audit.Id))
                CharacterExperienceStore.AuditReward(db, tx, character, "quest", audit.Original, audit.Awarded, audit.PolicyRevision);
        SaveSceneEventProgress(db, tx, character, before.SceneEventProgress, after.SceneEventProgress);
        SaveSceneEventSources(db, tx, character, before, after);
        SavePendingClientTrigger(db, tx, character, before.PendingClientTrigger, after.PendingClientTrigger);
    }

    private static BusinessCommand ObjectiveCommand(BusinessConnection db, BusinessTransaction tx, long character, QuestObjectiveKey key, string sql)
    { var command = Command(db, tx, character, sql); command.Parameters.AddWithValue("@mission", (long)key.MissionId); command.Parameters.AddWithValue("@slot", key.SourceSlot); return command; }
    private static Guid LegacyOutboxIdentity(string kind, long character, long row)
    {
        if (character <= 0 || row <= 0) throw new InvalidDataException("A legacy outbox requires its original owned persisted row.");
        var fixedSource = FormattableString.Invariant($"impact/legacy-outbox/v1/{kind}/{character}/{row}");
        return new(SHA256.HashData(Encoding.UTF8.GetBytes(fixedSource)).AsSpan(0, 16));
    }

    private static BusinessCommand Command(BusinessConnection db, BusinessTransaction tx, long character, string sql)
    { var command = db.CreateCommand(); command.Transaction = tx; command.CommandText = sql; command.Parameters.AddWithValue("@character", character); return command; }

    // Explicit compatibility schema upgrade. Never invoked by a load, a
    // proposal or a save. PG installation belongs to its common schema owner.
    public static void InstallOutboxIdentities(BusinessConnection db, BusinessTransaction tx)
    {
        if (db.Target?.IsPostgres == true) throw new InvalidOperationException("Use the common PG asset schema installer.");
        foreach (var table in new[] { "character_item_scene_events", "character_scene_transfers", "character_quest_scene_events" })
        {
            bool exists;
            using (var read = db.CreateCommand())
            {
                read.Transaction = tx; read.CommandText = $"PRAGMA table_info({table});";
                using var rows = read.ExecuteReader(); exists = false;
                while (rows.Read()) if (rows.GetString(1) == "source_token") exists = true;
            }
            using var upgrade = db.CreateCommand(); upgrade.Transaction = tx;
            if (!exists) { upgrade.CommandText = $"ALTER TABLE {table} ADD COLUMN source_token TEXT;"; upgrade.ExecuteNonQuery(); }
            upgrade.CommandText = $"CREATE UNIQUE INDEX IF NOT EXISTS ix_{table}_source_token ON {table}(character_id,source_token) WHERE source_token IS NOT NULL;";
            upgrade.ExecuteNonQuery();
        }
        bool hasArrived;
        using (var read = db.CreateCommand())
        {
            read.Transaction = tx; read.CommandText = "PRAGMA table_info(character_scene_transfers);";
            using var rows = read.ExecuteReader(); hasArrived = false;
            while (rows.Read()) if (rows.GetString(1) == "arrived") hasArrived = true;
        }
        if (!hasArrived)
        {
            using var upgrade = db.CreateCommand(); upgrade.Transaction = tx;
            upgrade.CommandText = "ALTER TABLE character_scene_transfers ADD COLUMN arrived INTEGER NOT NULL DEFAULT 0 CHECK(arrived IN(0,1));";
            upgrade.ExecuteNonQuery();
        }
        InstallSceneEventProgress(db, tx);
    }
}
