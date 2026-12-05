using System.Text.Json;
using Impact.Persistence.Contracts;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record MonsterRewardReceipt(bool Duplicate, CharacterInitialProfile Profile,
    CharacterExperienceReceipt? Experience, InventorySnapshot Before, InventorySnapshot After,
    IReadOnlyList<GroundTreasure> Ground);

public sealed record MonsterRewardEntry(SceneBiologyDeathRecord Death, MonsterRewardDefinition Definition)
{
    public IReadOnlyList<InventoryItem>? PreparedDrops { get; init; }
}
public sealed record MonsterRewardSettlement(MonsterRewardEntry Entry, MonsterRewardReceipt Receipt);
public sealed record MonsterRewardBatchReceipt(CharacterInitialProfile Profile,
    InventorySnapshot Before, InventorySnapshot After, IReadOnlyList<MonsterRewardSettlement> Settlements)
{
    public int DatabaseCommands { get; init; }
    public double PersistenceMilliseconds { get; init; }
    public long AssetSequence { get; init; }
}

public sealed partial class MonsterRewardStore(BusinessDatabaseTarget databasePath, InventoryStore inventory, CharacterExperienceStore experience,
    ServerRuntimeConfiguration? configuration = null)
{
    internal ServerConfigurationSnapshot CapturePolicy() => configuration?.Current
        ?? new(0, new(), new(0, false, 0, 0, 0, 0, new Dictionary<int, StrengthLevelRule>()));
    private readonly ConcurrentDictionary<SceneInstanceKey, long> nextGroundMaintenance = new();
    internal GroundTreasureProjection.Lease AcquireGround(SceneInstanceKey scene, long nowUtcMs)
    {
        var lease = databasePath.GroundTreasures.Acquire(scene, () => ReadGround(scene, nowUtcMs));
        nextGroundMaintenance.TryAdd(scene, checked(nowUtcMs + RuntimePolicy.GroundCleanupMilliseconds));
        return lease;
    }
    public ServerRuntimePolicy RuntimePolicy => configuration?.Current.Runtime ?? new ServerRuntimePolicy();
    internal const uint FirstTreasureId = 0x80000000;
    internal const string Schema = """
        CREATE TABLE monster_reward_receipts (
            incarnation TEXT PRIMARY KEY CHECK(length(incarnation)=32),
            character_id INTEGER NOT NULL REFERENCES characters(id),
            biology_id INTEGER NOT NULL,
            base_experience INTEGER NOT NULL CHECK(base_experience>=0),
            created_utc_ms INTEGER NOT NULL
        );
        CREATE TABLE ground_treasures (
            id INTEGER PRIMARY KEY AUTOINCREMENT CHECK(id BETWEEN 1 AND 1073741823),
            owner_character_id INTEGER NOT NULL REFERENCES characters(id),
            map_key TEXT NOT NULL, instance_id INTEGER NOT NULL,
            x REAL NOT NULL,y REAL NOT NULL,
            item_json TEXT NOT NULL CHECK(json_valid(item_json)),
            expires_utc_ms INTEGER NOT NULL
        );
        CREATE INDEX ground_treasure_scene ON ground_treasures(map_key,instance_id,expires_utc_ms);
        """;

    public MonsterRewardReceipt Settle(long accountId, long characterId, SceneInstanceKey scene,
        SceneBiologyDeathRecord death, MonsterRewardDefinition definition, long nowUtcMs,
        WeaponAttributePercentages? active = null, Action<CharacterInitialProfile>? validate = null,
        Func<long, long>? randomBelow = null)
    {
        return SettleBatch(accountId, characterId, scene, [new(death, definition)], nowUtcMs,
            active, validate, randomBelow).Settlements.Single().Receipt;
    }

    public MonsterRewardBatchReceipt SettleBatch(long accountId, long characterId, SceneInstanceKey scene,
        IReadOnlyList<MonsterRewardEntry> entries, long nowUtcMs, WeaponAttributePercentages? active = null,
        Action<CharacterInitialProfile>? validate = null, Func<long, long>? randomBelow = null,
        bool runtimeDetached = false, ServerConfigurationSnapshot? capturedPolicy = null)
    {
        var started = Stopwatch.GetTimestamp();
        if (entries.Count == 0 || entries.Count > (capturedPolicy?.Runtime ?? RuntimePolicy).DeathSettlementBatchSize)
            throw new ArgumentOutOfRangeException(nameof(entries), "Death settlement batch exceeds the runtime bound.");
        foreach (var entry in entries) ValidateDeath(characterId, entry.Death, entry.Definition);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var tx = connection.BeginTransaction();
        var policy = capturedPolicy ?? configuration?.Capture(tx);
        BusinessDatabase.RequireOwner(connection, tx, accountId, characterId);
        var inventoryBatch = inventory.BeginRewardBatch(connection, tx, characterId);
        var before = inventoryBatch.Snapshot;
        var experienceBatch = experience.BeginRewardBatch(connection, tx, characterId, active, () => inventoryBatch.Snapshot, runtimeDetached, weaponExpertReward: true);
        var reserved = ReserveReceipts(connection, tx, characterId, entries, nowUtcMs);
        var settlements = entries.Select(entry => new MonsterRewardSettlement(entry,
            SettleInTransaction(connection, tx, characterId, scene, entry.Death, entry.Definition,
                nowUtcMs, experienceBatch, inventoryBatch, reserved.Remove(entry.Death.Incarnation), policy, randomBelow,
                runtimeDetached, entry.PreparedDrops))).ToArray();
        var final = settlements[^1].Receipt.Profile;
        validate?.Invoke(final);
        if (policy is not null)
            CharacterExperienceStore.AuditRewards(connection, tx, characterId, "monster",
                settlements.Where(s => !s.Receipt.Duplicate).Select(s =>
                    (s.Entry.Definition.BaseExperience, PlayerRewardMacroBonuses.Experience(s.Entry.Definition.BaseExperience,
                        policy.Runtime.MonsterExperienceBasisPoints, s.Entry.Death.RewardExperienceBonus))).ToArray(), policy.Revision);
        experienceBatch.Save();
        var after = inventoryBatch.Snapshot;
        tx.Commit();
        return new(final, before, after, settlements)
        {
            DatabaseCommands = connection.ExecutedCommands,
            PersistenceMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds
        };
    }

    internal static void ValidateDeath(long characterId, SceneBiologyDeathRecord death, MonsterRewardDefinition definition,
        MonsterRewardDeathReadiness readiness = MonsterRewardDeathReadiness.ClientNotificationReady)
    {
        if (!Enum.IsDefined(readiness) || death.IsToolRemoval || death.Incarnation == Guid.Empty
            || death.Death.Sequence <= 0 || death.FinalActor.ActorId == 0 || death.Death.ActorId != death.FinalActor.ActorId
            || death.FinalActor.Kind != SceneActorKind.Biology || death.FinalActor.IsAlive || death.FinalActor.MaxHp == 0
            || readiness == MonsterRewardDeathReadiness.ClientNotificationReady && death.NotificationReadyAt is null
            || death.RewardOwnerCharacterId != characterId || definition.BiologyId != death.FinalActor.BiologyId)
            throw new InvalidDataException($"Monster reward requires an owned committed biology death at stage={readiness}; "
                + $"actor={death.FinalActor.ActorId}; sequence={death.Death.Sequence}; biology={death.FinalActor.BiologyId}; "
                + $"notificationReady={death.NotificationReadyAt is not null}.");
    }

    private MonsterRewardReceipt SettleInTransaction(BusinessConnection connection, BusinessTransaction tx,
        long characterId, SceneInstanceKey scene, SceneBiologyDeathRecord death,
        MonsterRewardDefinition definition, long nowUtcMs, CharacterExperienceStore.RewardBatch experienceBatch,
        InventoryStore.RewardBatch inventoryBatch, bool newlyReserved, ServerConfigurationSnapshot? policy, Func<long, long>? randomBelow,
        bool runtimeDetached, IReadOnlyList<InventoryItem>? preparedDrops)
    {
        var before = inventoryBatch.Snapshot;
        var profile = experienceBatch.Profile;
        if (!newlyReserved) return new(true, profile, null, before, before, []);
        // Keep pending terminal events retryable while the owner is dead; never
        // revive them as a side effect of the ordinary level-up heal candidate.
        if (!runtimeDetached && profile.CurrentHp == 0) throw new InvalidDataException("Dead owner must revive before ordinary rewards settle.");
        var reward = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Monster,
            definition.BaseExperience, policy?.Runtime.MonsterExperienceBasisPoints ?? 10000,
            death.RewardExperienceBonus);
        var expert = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.WeaponExpert, ExperienceRewardSource.Monster,
            definition.BaseExperience, policy?.Runtime.MonsterExperienceBasisPoints ?? 10000,
            death.RewardWeaponExpertExperienceBonus);
        CharacterExperienceReceipt? xp = reward.ExpectedExperience == 0 && expert.ExpectedExperience == 0 ? null
            : experienceBatch.Apply(reward.ExpectedExperience, expert.ExpectedExperience).WithRewards(reward, expert);
        if (xp is not null) profile = xp.Profile;
        var ground = new List<GroundTreasure>();
        foreach (var item in preparedDrops ?? CandidateMonsterRewards.Roll(definition, randomBelow, death.RewardDropBonus))
        {
            if (InventoryRewardDelivery.DeliverOrDrop(connection, tx, characterId, item,
                () => inventoryBatch.AddItems(item), scene,
                death.FinalActor.Position, nowUtcMs, policy?.Runtime) is { } dropped) ground.Add(dropped);
        }
        return new(false, profile, xp, before, inventoryBatch.Snapshot, ground);
    }

    // Claim all distinct deaths in one round trip. These rows are uncommitted:
    // reward/validation failures roll them back with every other asset change.
    private static HashSet<Guid> ReserveReceipts(BusinessConnection connection, BusinessTransaction tx,
        long characterId, IReadOnlyList<MonsterRewardEntry> entries, long nowUtcMs)
    {
        return ReserveReceiptRows(connection, tx, characterId, entries.Select(e => new DeferredMonsterReward(
            e.Death.Incarnation, e.Definition.BiologyId, e.Definition.BaseExperience, 0, nowUtcMs, 0)).ToArray());
    }

    internal static HashSet<Guid> ReserveReceiptRows(BusinessConnection connection, BusinessTransaction tx,
        long characterId, IReadOnlyList<DeferredMonsterReward> entries)
    {
        var unique = entries.DistinctBy(e => e.Incarnation).OrderBy(e => e.Incarnation).ToArray();
        if (unique.Length == 0) return [];
        using var save = Command(connection, tx,
            "INSERT INTO monster_reward_receipts(incarnation,character_id,biology_id,base_experience,created_utc_ms) VALUES " +
            string.Join(',', Enumerable.Range(0, unique.Length).Select(i => $"(@death{i},@owner,@biology{i},@xp{i},@now{i})")) +
            " ON CONFLICT(incarnation) DO NOTHING RETURNING incarnation;");
        save.Parameters.AddWithValue("@owner", characterId);
        for (var i = 0; i < unique.Length; i++)
        {
            save.Parameters.AddWithValue($"@death{i}", unique[i].Incarnation.ToString("N"));
            save.Parameters.AddWithValue($"@biology{i}", (long)unique[i].BiologyId);
            save.Parameters.AddWithValue($"@xp{i}", checked((long)unique[i].BaseExperience));
            save.Parameters.AddWithValue($"@now{i}", unique[i].CreatedUtcMs);
        }
        var reserved = new HashSet<Guid>();
        using var reader = save.ExecuteReader();
        while (reader.Read()) reserved.Add(Guid.ParseExact(reader.GetString(0), "N"));
        return reserved;
    }

    // Per-scene index, bounded work and a shared store schedule: independent
    // of death settlement and never deletes a valid ownership/reward receipt.
    public int MaintainExpiredGround(SceneInstanceKey scene, long nowUtcMs)
    {
        var policy = RuntimePolicy;
        while (true)
        {
            var deadline = checked(nowUtcMs + policy.GroundCleanupMilliseconds);
            if (!nextGroundMaintenance.TryGetValue(scene, out var next))
            {
                if (nextGroundMaintenance.TryAdd(scene, deadline)) break;
                continue;
            }
            if (next > nowUtcMs) return 0;
            if (nextGroundMaintenance.TryUpdate(scene, deadline, next)) break;
        }
        foreach (var stale in nextGroundMaintenance.Where(p => p.Value < nowUtcMs - 2L * policy.GroundCleanupMilliseconds))
            ((ICollection<KeyValuePair<SceneInstanceKey, long>>)nextGroundMaintenance).Remove(stale);
        IReadOnlyList<long> candidates;
        if (databasePath.Archive is { } candidateArchive)
            candidates = candidateArchive.Invoke<long[]>(ArchiveBusinessOperation.GroundExpiryCandidates,
                new { scene, nowUtcMs, limit = policy.GroundCleanupBatchSize });
        else using (var readConnection = BusinessDatabase.Open(databasePath, readOnly: true,
            workClass: Postgres.PostgresWorkClass.Background))
        using (var read = readConnection.BeginTransaction(readOnly: true))
            candidates = ExpiredGroundIds(readConnection, read, scene, nowUtcMs, policy.GroundCleanupBatchSize);
        if (candidates.Count == 0) return 0;
        // Reserve exact identities before SQL. An accepted memory pickup keeps
        // its source until its own atomic asset transaction deletes that row.
        // No scene/projection gate is held while renting a connection or writing.
        using var claim = databasePath.GroundTreasures.ClaimExpiration(scene,
            candidates.Select(id => checked(FirstTreasureId + (uint)id)).ToArray());
        if (claim.Actors.Count == 0) return 0;
        if (databasePath.Archive is { } archive)
        {
            var removedActors = archive.Invoke<uint[]>(ArchiveBusinessOperation.GroundExpire,
                new { scene, nowUtcMs, actors = claim.Actors });
            databasePath.GroundTreasures.Commit([], removedActors.Select(actor => (scene, actor)).ToArray(), () => { });
            return removedActors.Length;
        }
        using var connection = BusinessDatabase.Open(databasePath, workClass: Postgres.PostgresWorkClass.Background);
        using var transaction = connection.BeginTransaction();
        using var delete = Command(connection, transaction,
            "DELETE FROM ground_treasures WHERE map_key=@map AND instance_id=@instance AND expires_utc_ms<=@now AND id IN (" +
            string.Join(',', Enumerable.Range(0, claim.Actors.Count).Select(i => $"@id{i}")) + ") RETURNING id;");
        delete.Parameters.AddWithValue("@map", scene.MapId); delete.Parameters.AddWithValue("@instance", scene.InstanceId);
        delete.Parameters.AddWithValue("@now", nowUtcMs);
        for (var i = 0; i < claim.Actors.Count; i++)
            delete.Parameters.AddWithValue($"@id{i}", (long)(claim.Actors[i] - FirstTreasureId));
        var removed = 0;
        using (var reader = delete.ExecuteReader())
            while (reader.Read())
            {
                transaction.RecordGroundRemoved(scene, checked(FirstTreasureId + (uint)reader.GetInt64(0)));
                removed++;
            }
        transaction.Commit();
        return removed;
    }

    private static IReadOnlyList<long> ExpiredGroundIds(BusinessConnection c, BusinessTransaction tx,
        SceneInstanceKey scene, long nowUtcMs, int limit)
    {
        using var read = Command(c, tx, "SELECT id FROM ground_treasures WHERE map_key=@map AND instance_id=@instance AND expires_utc_ms<=@now ORDER BY expires_utc_ms,id LIMIT @limit;");
        read.Parameters.AddWithValue("@map", scene.MapId); read.Parameters.AddWithValue("@instance", scene.InstanceId);
        read.Parameters.AddWithValue("@now", nowUtcMs); read.Parameters.AddWithValue("@limit", limit);
        using var rows = read.ExecuteReader(); var ids = new List<long>();
        while (rows.Read()) ids.Add(rows.GetInt64(0));
        return ids;
    }

    public IReadOnlyList<GroundTreasure> ReadGround(SceneInstanceKey scene, long nowUtcMs)
    {
        if (databasePath.Archive is { } archive)
            return archive.Invoke<GroundTreasure[]>(ArchiveBusinessOperation.GroundRead, new { scene, nowUtcMs });
        return ReadGroundLocal(databasePath, scene, nowUtcMs);
    }

    internal static IReadOnlyList<GroundTreasure> ReadGroundLocal(BusinessDatabaseTarget target, SceneInstanceKey scene, long nowUtcMs)
    {
        using var c = BusinessDatabase.Open(target, readOnly: true);
        using var command = c.CreateCommand();
        command.CommandText = "SELECT id,owner_character_id,x,y,item_json,expires_utc_ms FROM ground_treasures WHERE map_key=@map AND instance_id=@instance AND expires_utc_ms>@now ORDER BY id;";
        command.Parameters.AddWithValue("@map", scene.MapId);
        command.Parameters.AddWithValue("@instance", scene.InstanceId);
        command.Parameters.AddWithValue("@now", nowUtcMs);
        using var reader = command.ExecuteReader();
        var result = new List<GroundTreasure>();
        while (reader.Read()) result.Add(new(checked(FirstTreasureId + (uint)reader.GetInt64(0)), reader.GetInt64(1), scene,
            new(reader.GetFloat(2), reader.GetFloat(3)), JsonSerializer.Deserialize<InventoryItem>(reader.GetString(4))!, reader.GetInt64(5)));
        return result;
    }

    internal static IReadOnlyList<long> ReadExpiredGroundLocal(BusinessDatabaseTarget target, SceneInstanceKey scene, long nowUtcMs, int limit)
    {
        if (limit is < 1 or > 4096) throw new InvalidDataException("Invalid bounded ground expiry request.");
        using var db = BusinessDatabase.Open(target, readOnly: true);
        using var tx = db.BeginTransaction(readOnly: true);
        return ExpiredGroundIds(db, tx, scene, nowUtcMs, limit);
    }

    internal static IReadOnlyList<uint> ExpireGroundLocal(BusinessDatabaseTarget target, SceneInstanceKey scene, long nowUtcMs, IReadOnlyList<uint> actors)
    {
        if (actors.Count is < 1 or > 4096 || actors.Distinct().Count() != actors.Count
            || actors.Any(actor => actor <= FirstTreasureId || actor >= 0xC0000000))
            throw new InvalidDataException("Invalid fixed ground expiry claim.");
        using var db = BusinessDatabase.Open(target);
        using var tx = db.BeginTransaction();
        using var remove = Command(db, tx, "DELETE FROM ground_treasures WHERE map_key=@map AND instance_id=@instance AND expires_utc_ms<=@now AND id IN ("
            + string.Join(',', Enumerable.Range(0, actors.Count).Select(i => $"@id{i}")) + ") RETURNING id;");
        remove.Parameters.AddWithValue("@map", scene.MapId); remove.Parameters.AddWithValue("@instance", scene.InstanceId);
        remove.Parameters.AddWithValue("@now", nowUtcMs);
        for (var index = 0; index < actors.Count; index++) remove.Parameters.AddWithValue($"@id{index}", (long)(actors[index] - FirstTreasureId));
        var result = new List<uint>();
        using (var rows = remove.ExecuteReader()) while (rows.Read()) result.Add(checked(FirstTreasureId + (uint)rows.GetInt64(0)));
        tx.Commit(); return result;
    }

    public (InventorySnapshot Before, InventorySnapshot After, GroundTreasure Treasure)? PickUp(
        long accountId, long characterId, SceneInstanceKey scene, ScenePoint position, uint actorId, long nowUtcMs)
    {
        if (actorId <= FirstTreasureId || actorId >= 0xC0000000) return null;
        if (databasePath.Assets is { } assets && assets.TryRead(accountId, characterId, out _))
            return PickUpDeferred(assets, accountId, characterId, scene, position, actorId, nowUtcMs);
        using var c = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var tx = c.BeginTransaction();
        BusinessDatabase.RequireOwner(c, tx, accountId, characterId);
        if (ReadProfile(c, tx, characterId).CurrentHp == 0) return null;
        GroundTreasure treasure;
        using (var read = Command(c, tx, "SELECT owner_character_id,map_key,instance_id,x,y,item_json,expires_utc_ms FROM ground_treasures WHERE id=@id;"))
        {
            read.Parameters.AddWithValue("@id", (long)(actorId - FirstTreasureId));
            using var r = read.ExecuteReader();
            if (!r.Read()) return null;
            treasure = new(actorId, r.GetInt64(0), new(r.GetString(1), r.GetInt64(2)), new(r.GetFloat(3), r.GetFloat(4)),
                JsonSerializer.Deserialize<InventoryItem>(r.GetString(5))!, r.GetInt64(6));
        }
        // Current click producer 1404555C0 uses distance <=3.6. Owner-only is
        // a local candidate until team/public ownership release is mapped.
        if (treasure.OwnerCharacterId != characterId || treasure.Scene != scene || treasure.ExpiresUtcMs <= nowUtcMs
            || LocalScenePatrolPosition.DistanceSquared(position, treasure.Position) > 3.6 * 3.6) return null;
        var before = InventoryStore.ReadSnapshot(c, tx, characterId);
        var after = inventory.AddItems(c, tx, characterId, treasure.Item.Quantity, treasure.Item);
        using (var remove = Command(c, tx, "DELETE FROM ground_treasures WHERE id=@id;"))
        {
            remove.Parameters.AddWithValue("@id", (long)(actorId - FirstTreasureId));
            if (remove.ExecuteNonQuery() != 1) throw new InvalidDataException("Ground treasure was consumed concurrently.");
        }
        tx.RecordGroundRemoved(scene, actorId);
        tx.Commit();
        return (before, after, treasure);
    }

    private static CharacterInitialProfile ReadProfile(BusinessConnection c, BusinessTransaction tx, long id)
    {
        var profile = CharacterProfilePersistence.Read(c, tx, id)
            ?? throw new InvalidDataException("Monster rewards require an initialized character profile.");
        return CharacterCurrencyStore.Hydrate(c, tx, id, profile);
    }
    private static BusinessCommand Command(BusinessConnection c, BusinessTransaction tx, string sql)
    { var cmd = c.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql; return cmd; }
    private static void Execute(BusinessConnection c, BusinessTransaction tx, string sql)
    { using var cmd = Command(c, tx, sql); cmd.ExecuteNonQuery(); }
}
