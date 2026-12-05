using Impact.Server.Domain;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record ItemSceneEventReceipt(long Id, uint MapId, uint EventId)
{ public Guid MemoryIdentity { get; init; } }
public sealed record SelfEventItemUseResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, long InstanceId)
{ public QuestEventCommit? QuestCredit { get; init; } }

public sealed partial class ItemUseStore
{
    internal BusinessDatabaseTarget DatabaseTarget => databasePath;
    internal const string SceneEventSchema = """
        CREATE TABLE character_item_scene_events (
            id INTEGER PRIMARY KEY,
            character_id INTEGER NOT NULL REFERENCES characters(id),
            item_id INTEGER NOT NULL,
            map_id INTEGER NOT NULL,
            event_id INTEGER NOT NULL,
            source_token TEXT,
            completed INTEGER NOT NULL DEFAULT 0 CHECK(completed IN (0,1))
        );
        CREATE INDEX ix_item_scene_pending ON character_item_scene_events(character_id,completed);
        CREATE UNIQUE INDEX ix_item_scene_source_token ON character_item_scene_events(character_id,source_token) WHERE source_token IS NOT NULL;
        """;

    internal const string SceneBuffSchema = """
        CREATE TABLE character_scene_buffs (
            character_id INTEGER NOT NULL REFERENCES characters(id),
            effect_id INTEGER NOT NULL,
            level INTEGER NOT NULL,
            expires_utc_ms INTEGER NOT NULL,
            PRIMARY KEY(character_id,effect_id)
        );
        """;

    public SelfEventItemDefinition? SelfEventItem(uint id) => plans?.Invoke(id, ItemUseRequestKind.Normal).SelfEvent;

    // Finite self Buff intents survive a consumed item's completed event outbox.
    // Store absolute expiry, never restart the full duration on reconnect.
    public void SaveSceneBuff(long account, long character, ScenePlayerBuff buff, long now)
    {
        if (databasePath.Assets is not null)
        {
            MutateSceneMemory(account, character, state =>
            {
                var buffs = state.SceneBuffs.ToDictionary();
                buffs[buff.EffectId] = new(buff.Level, 1, checked(now + buff.DurationTenths * 100L), false);
                return state with { SceneBuffs = buffs };
            });
            return;
        }
        if (databasePath.Archive is { } archive)
        { archive.Invoke(ArchiveBusinessOperation.SceneBuffSave, new { rows = new[] { new ArchiveSceneBuffValue(buff.EffectId, buff.Level, 1, checked(now + buff.DurationTenths * 100L), false) } }, account, character); return; }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var save = Command(db, tx, character, """
            INSERT INTO character_scene_buffs(character_id,effect_id,level,expires_utc_ms) VALUES(@character,@effect,@level,@expires)
            ON CONFLICT(character_id,effect_id) DO UPDATE SET level=excluded.level,expires_utc_ms=excluded.expires_utc_ms,stack=1,restore_without_once=0;
            """);
        save.Parameters.AddWithValue("@effect", (long)buff.EffectId); save.Parameters.AddWithValue("@level", (int)buff.Level);
        save.Parameters.AddWithValue("@expires", checked(now + buff.DurationTenths * 100L));
        save.ExecuteNonQuery(); tx.Commit();
    }

    public IReadOnlyList<ScenePlayerBuff> ReadSceneBuffs(long account, long character, long now)
    {
        if (ReadSceneMemory(account, character) is { } state)
            return state.Quests.SceneBuffs.Where(p => p.Value.ExpiresUtcMs > now).Select(p =>
            {
                var remaining = p.Value.ExpiresUtcMs == long.MaxValue ? -2 : (p.Value.ExpiresUtcMs - now) / 100;
                return (Buff: new ScenePlayerBuff(p.Key, p.Value.Level, checked((int)remaining))
                { Stack = p.Value.Stack, RestoreWithoutOnce = p.Value.RestoreWithoutOnce }, Remaining: remaining);
            }).Where(p => p.Remaining > 0 || p.Remaining == -2).Select(p => p.Buff).ToArray();
        if (databasePath.Archive is { } archive)
            return archive.Invoke<ScenePlayerBuff[]>(ArchiveBusinessOperation.SceneEffectsRead, new { now }, account, character);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var read = Command(db, tx, character, "SELECT effect_id,level,expires_utc_ms,stack,restore_without_once FROM character_scene_buffs WHERE character_id=@character AND expires_utc_ms>@now;");
        read.Parameters.AddWithValue("@now", now);
        using var rows = read.ExecuteReader(); var result = new List<ScenePlayerBuff>();
        while (rows.Read())
        {
            var remaining = rows.GetInt64(2) == long.MaxValue ? -2 : (rows.GetInt64(2) - now) / 100;
            if (remaining > 0 || remaining == -2) result.Add(new(checked((uint)rows.GetInt64(0)), checked((ushort)rows.GetInt64(1)), checked((int)remaining))
                { Stack = checked((ushort)rows.GetInt64(3)), RestoreWithoutOnce = rows.GetBoolean(4) });
        }
        return result.AsReadOnly();
    }

    public void RemoveSceneBuff(long account, long character, uint effect)
    {
        if (databasePath.Archive is { } archive && databasePath.Assets is null)
        { archive.Invoke(ArchiveBusinessOperation.SceneBuffRemove, new { effect }, account, character); return; }
        if (databasePath.Assets is not null)
        {
            MutateSceneMemory(account, character, state => state.SceneBuffs.ContainsKey(effect)
                ? state with { SceneBuffs = state.SceneBuffs.Where(p => p.Key != effect).ToDictionary() } : state);
            return;
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        RemoveSceneBuff(db, tx, character, effect); tx.Commit();
    }

    internal static void RemoveSceneBuff(BusinessConnection db,
        BusinessTransaction tx, long character, uint effect)
    {
        using var remove = Command(db, tx, character, "DELETE FROM character_scene_buffs WHERE character_id=@character AND effect_id=@effect;");
        remove.Parameters.AddWithValue("@effect", (long)effect); remove.ExecuteNonQuery();
    }

    // Start validates without changing inventory. Completion repeats all checks
    // against the captured instance in the same transaction as its event outbox.
    public SelfEventItemUseResult UseSelfEventItem(long account, long character, InventorySlot source,
        uint id, long now, SharedSceneActor actor, uint map, ClientQuestSceneEventCatalog? scenes,
        long? expectedInstance = null, Func<SceneEventCondition, bool>? liveCondition = null,
        IReadOnlyList<ItemSceneEventReference>? emittedEvents = null, CandidateEffectBatchResult? effects = null, TimeSpan effectNow = default)
    {
        if (databasePath.IsArchive && databasePath.Assets is null)
            return ArchiveMemoryOperation.Run(databasePath, account, character, () => UseSelfEventItem(account, character, source,
                id, now, actor, map, scenes, expectedInstance, liveCondition, emittedEvents, effects, effectNow));
        if (databasePath.Assets is { } assets)
        {
            if (expectedInstance is not null)
                throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "self-item-completion-requires-memory-scene-owner");
            return assets.Mutate(account, character, state => PlanSelfEventItemMemory(state, character, source,
                id, now, actor, map, scenes, liveCondition: liveCondition, emittedEvents: emittedEvents,
                effects: effects, effectNow: effectNow));
        }
        RequireTime(now);
        var definition = SelfEventItem(id) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        RequireSelfItemDefinition(definition, id);
        if (expectedInstance is not null && !definition.RequiresSceneEvents && effects is null)
            throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "attribute-buff-completion-requires-effect-proposal");
        if (!actor.IsAlive || actor.ActorId != character || definition.Events.Any(e => e.MapId != map))
            Reject(ItemUseError.InvalidTarget);
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var before = InventoryStore.ReadSnapshot(db, tx, character);
        var stored = ReadProfile(db, tx, character);
        var (item, _, current) = RequireItemSource(before, stored, character, source, id, 1, now,
            PlayerRuntimeHealth.FromActor(actor).Project(stored), expectedInstance);
        RequireSelfItemProfile(definition, current);
        RequireItemCooldownReady(db, tx, character, definition.CooldownKey, now);
        var roots = RequireSelfItemEventClosure(definition, emittedEvents, effects);
        RequireSelfItemActiveBranches(roots, scenes,
            condition => Condition(db, tx, character, current, condition), liveCondition);
        if (expectedInstance is not null)
        {
            if (definition.Consumption == ItemUseConsumption.ConsumeOne)
                InventoryConsumptionStore.ConsumeInstance(db, tx, character, item, 1);
            SaveItemCooldown(db, tx, character, definition.CooldownKey, definition.CooldownMilliseconds, now);
            foreach (var root in roots)
            {
                using var save = Command(db, tx, character, """
                    INSERT INTO character_item_scene_events(character_id,item_id,map_id,event_id)
                    VALUES(@character,@item,@map,@event);
                    """);
                save.Parameters.AddWithValue("@item", (long)id); save.Parameters.AddWithValue("@map", (long)root.MapId);
                save.Parameters.AddWithValue("@event", (long)root.EventId); save.ExecuteNonQuery();
                tx.RecordPendingSceneEvents(character, PendingSceneEventKinds.Item);
            }
            if (effects is not null)
                SaveSceneEffectTransitions(db, tx, character, actor.ActorId, effects, effectNow, now);
        }
        var after = InventoryStore.ReadSnapshot(db, tx, character);
        tx.Commit();
        return new(before, after, current, item.InstanceId);
    }

    // Persist actual accepted transitions, including capped stacks, removals
    // and resolved deadlines. Requested GiveBuff intent cannot substitute for
    // the result of the common lifecycle (suppression/reset/stack conflicts).
    public void SaveSceneEffectTransitions(long account, long character, uint actorId,
        CandidateEffectBatchResult effects, TimeSpan elapsed, long now)
    {
        if (databasePath.Assets is not null)
        { MutateSceneMemory(account, character, state => PlanSceneEffectTransitions(state, actorId, effects, elapsed, now)); return; }
        if (databasePath.Archive is { } archive)
        {
            if (!effects.Accepted || effects.Transitions.Any(change => change.Owner.ActorId != actorId))
                throw new InvalidDataException("Only accepted owned scene transitions can be persisted.");
            var rows = effects.Transitions.Select(change =>
            {
                var instance = change.Change.After ?? change.Change.Before;
                return FixedSceneBuff(instance, elapsed, now) with
                    { Removed = change.Change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired };
            }).ToArray();
            archive.Invoke(ArchiveBusinessOperation.SceneEffectTransitions, new { rows }, account, character); return;
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        SaveSceneEffectTransitions(db, tx, character, actorId, effects, elapsed, now); tx.Commit();
    }

    private static void SaveSceneEffectTransitions(BusinessConnection db,
        BusinessTransaction tx, long character, uint actorId,
        CandidateEffectBatchResult effects, TimeSpan elapsed, long now)
    {
        if (!effects.Accepted) throw new InvalidDataException("Rejected scene effect cannot be persisted.");
        foreach (var change in effects.Transitions)
        {
            if (change.Owner.ActorId != actorId) throw new InvalidDataException("Self scene effect owner changed.");
            var instance = change.Change.After ?? change.Change.Before;
            if (change.Change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired)
                RemoveSceneBuff(db, tx, character, instance.Definition.EffectId);
            else SaveSceneEffectInstance(db, tx, character, instance, elapsed, now);
        }
    }

    private static void SaveSceneEffectInstance(BusinessConnection db,
        BusinessTransaction tx, long character, CandidateCombatEffectInstance instance, TimeSpan elapsed, long now)
    {
        using var save = Command(db, tx, character, """
            INSERT INTO character_scene_buffs(character_id,effect_id,level,expires_utc_ms,stack,restore_without_once)
            VALUES(@character,@effect,@level,@expires,@stack,1)
            ON CONFLICT(character_id,effect_id) DO UPDATE SET level=excluded.level,expires_utc_ms=excluded.expires_utc_ms,stack=excluded.stack,restore_without_once=1;
            """);
        save.Parameters.AddWithValue("@effect", (long)instance.Definition.EffectId);
        save.Parameters.AddWithValue("@level", (int)instance.Level); save.Parameters.AddWithValue("@stack", (int)instance.Stack);
        save.Parameters.AddWithValue("@expires", instance.ExpiresAt is { } end ? checked(now + (long)Math.Ceiling((end - elapsed).TotalMilliseconds)) : long.MaxValue);
        save.ExecuteNonQuery();
    }

    public void SavePersistentItemEffects(long account, long character,
        IReadOnlyList<CandidateCombatEffectInstance> instances, TimeSpan elapsed, long now)
    {
        if (databasePath.Assets is not null)
        {
            MutateSceneMemory(account, character, state => PlanPersistentItemEffects(state, instances, elapsed, now));
            return;
        }
        if (databasePath.Archive is { } archive)
        {
            var rows = instances.GroupBy(i => i.Definition.EffectId).Select(g => FixedSceneBuff(g.Last(), elapsed, now)).ToArray();
            archive.Invoke(ArchiveBusinessOperation.PersistentItemEffectsSave, new { rows }, account, character); return;
        }
        // Freeze the requested durable values once. A write phase re-reads the
        // database under its reservation, never reuses the preview's row facts.
        var desired = instances.GroupBy(i => i.Definition.EffectId).ToDictionary(g => g.Key, g =>
        {
            var instance = g.Last();
            return (Instance: instance, Row: new PersistentSceneBuffRow(instance.Level, instance.Stack,
                instance.ExpiresAt is { } end ? checked(now + (long)Math.Ceiling((end - elapsed).TotalMilliseconds)) : long.MaxValue, true));
        });
        BusinessDatabaseTransactions.CommitIfChanged(databasePath,
            (db, tx) => (false, SynchronizePersistentItemEffects(db, tx, account, character, desired, elapsed, now, save: false)),
            (db, tx) => SynchronizePersistentItemEffects(db, tx, account, character, desired, elapsed, now, save: true));
    }

    private sealed record PersistentSceneBuffRow(ushort Level, ushort Stack, long ExpiresUtcMs, bool RestoreWithoutOnce);
    private static ArchiveSceneBuffValue FixedSceneBuff(CandidateCombatEffectInstance instance, TimeSpan elapsed, long now)
        => new(instance.Definition.EffectId, instance.Level, instance.Stack,
            instance.ExpiresAt is { } end ? checked(now + (long)Math.Ceiling((end - elapsed).TotalMilliseconds)) : long.MaxValue, true);

    private static bool SynchronizePersistentItemEffects(BusinessConnection db, BusinessTransaction tx,
        long account, long character,
        IReadOnlyDictionary<uint, (CandidateCombatEffectInstance Instance, PersistentSceneBuffRow Row)> desired,
        TimeSpan elapsed, long now, bool save)
    {
        BusinessDatabase.RequireOwner(db, tx, account, character);
        var existing = new Dictionary<uint, PersistentSceneBuffRow>();
        using (var read = Command(db, tx, character,
            "SELECT effect_id,level,stack,expires_utc_ms,restore_without_once FROM character_scene_buffs WHERE character_id=@character;"))
        using (var rows = read.ExecuteReader())
            while (rows.Read()) existing.Add(checked((uint)rows.GetInt64(0)),
                new(checked((ushort)rows.GetInt32(1)), checked((ushort)rows.GetInt32(2)), rows.GetInt64(3), rows.GetBoolean(4)));
        var removed = existing.Where(p => p.Value.RestoreWithoutOnce && !desired.ContainsKey(p.Key)).Select(p => p.Key).ToArray();
        var changed = desired.Where(p => existing.GetValueOrDefault(p.Key) != p.Value.Row).ToArray();
        if (save)
        {
            foreach (var id in removed)
            {
                using var delete = Command(db, tx, character,
                    "DELETE FROM character_scene_buffs WHERE character_id=@character AND effect_id=@effect AND restore_without_once=1;");
                delete.Parameters.AddWithValue("@effect", (long)id); delete.ExecuteNonQuery();
            }
            foreach (var pair in changed) SaveSceneEffectInstance(db, tx, character, pair.Value.Instance, elapsed, now);
        }
        return removed.Length != 0 || changed.Length != 0;
    }

    public void SaveProducedSceneEvents(long account, long character, IReadOnlyList<ItemSceneEventReference> roots)
    {
        if (databasePath.Archive is { } archive && databasePath.Assets is null)
        { archive.Invoke(ArchiveBusinessOperation.ProducedEventsSave, new { roots }, account, character); return; }
        if (databasePath.Assets is not null)
        {
            if (roots.Count == 0) return;
            MutateSceneMemory(account, character, state => PlanProducedSceneEvents(state, roots));
            return;
        }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        foreach (var root in roots)
        {
            using var save = Command(db, tx, character, "INSERT INTO character_item_scene_events(character_id,item_id,map_id,event_id) VALUES(@character,0,@map,@event);");
            save.Parameters.AddWithValue("@map", (long)root.MapId); save.Parameters.AddWithValue("@event", (long)root.EventId);
            save.ExecuteNonQuery();
            tx.RecordPendingSceneEvents(character, PendingSceneEventKinds.Item);
        }
        tx.Commit();
    }

    public IReadOnlyList<ItemSceneEventReceipt> PendingSceneEvents(long account, long character, uint map)
    {
        if (ReadSceneMemory(account, character) is { } state) return state.Quests.ItemSceneEvents.Where(r => !r.Completed && r.MapId == map)
            .Select(r => new ItemSceneEventReceipt(r.PersistedId, r.MapId, r.EventId) { MemoryIdentity = r.Identity }).ToArray();
        if (databasePath.Archive is { } archive)
            return archive.Invoke<ItemSceneEventReceipt[]>(ArchiveBusinessOperation.ProducedEventsRead, new { map }, account, character);
        using var db = BusinessDatabase.Open(databasePath); using var tx = db.BeginTransaction(deferred: true, readOnly: true);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var read = Command(db, tx, character, "SELECT id,map_id,event_id FROM character_item_scene_events WHERE character_id=@character AND map_id=@map AND completed=0 ORDER BY id;");
        read.Parameters.AddWithValue("@map", (long)map);
        using var rows = read.ExecuteReader(); var result = new List<ItemSceneEventReceipt>();
        while (rows.Read()) result.Add(new(rows.GetInt64(0), checked((uint)rows.GetInt64(1)), checked((uint)rows.GetInt64(2))));
        return result.AsReadOnly();
    }

    public void CompleteSceneEvent(long account, long character, long id)
    {
        if (databasePath.Archive is { } archive)
        { archive.Invoke(ArchiveBusinessOperation.ProducedEventComplete, new { id }, account, character); return; }
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character); using var tx = db.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(db, tx, account, character);
        using var update = Command(db, tx, character, "UPDATE character_item_scene_events SET completed=1 WHERE character_id=@character AND id=@id;");
        update.Parameters.AddWithValue("@id", id); update.ExecuteNonQuery(); tx.Commit();
    }
}
