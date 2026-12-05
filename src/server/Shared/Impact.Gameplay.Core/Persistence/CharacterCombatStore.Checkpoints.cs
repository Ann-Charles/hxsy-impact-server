using System.Collections.Concurrent;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;
using Impact.Server.Domain;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed partial class CharacterCombatStore
{
    private ConcurrentDictionary<long, PlayerHealthCheckpoint> healthCheckpoints => databasePath.RuntimeHealth.Checkpoints;
    private readonly ConcurrentDictionary<long, string> checkpointFaults = new();
    private int flushingPlayers;
    private readonly object healthScheduling = new();
    private readonly ConcurrentDictionary<long, byte> scheduledHealth = new();
    private readonly HashSet<Task> pendingHealthWork = [];
    private CharacterPersistenceWorkPool? healthWork;
    private bool healthSchedulingStopped;
    private long healthCursor;
    internal Action? AfterHealthCheckpointCommit { get; set; }
    public int PendingHealthPlayers => healthCheckpoints.Values.Count(v => v.IsDirty);
    public int FlushingHealthPlayers => Volatile.Read(ref flushingPlayers);
    public IReadOnlyDictionary<long, string> HealthCheckpointFaults => new Dictionary<long, string>(checkpointFaults);

    public PlayerHealthCheckpoint OpenRuntimeHealth(long accountId, long characterId, uint persistedHp)
        => OpenRuntimeHealth(accountId, characterId, persistedHp, null);

    public PlayerHealthCheckpoint OpenRuntimeHealth(long accountId, long characterId, CharacterInitialProfile profile)
    {
        if (profile.MaxHp == 0 || profile.Level == 0)
            throw new InvalidDataException("runtime-health-initial-profile-unavailable");
        // The stored HP can exceed a newly rebuilt maximum (and the original
        // observed starter snapshot). Keep its durable baseline, but admit only
        // bounded live HP. Normal retirement will save this adjustment.
        return OpenRuntimeHealth(accountId, characterId, profile.CurrentHp,
            new(Math.Min(profile.CurrentHp, profile.MaxHp), profile.MaxHp, profile.MaxHp, profile.Level));
    }

    private PlayerHealthCheckpoint OpenRuntimeHealth(long accountId, long characterId, uint persistedHp,
        PlayerRuntimeHealth? initialHealth)
    {
        while (true)
        {
            if (!healthCheckpoints.TryGetValue(characterId, out var prior))
            {
                var fresh = new PlayerHealthCheckpoint(this, accountId, characterId, persistedHp, initialHealth: initialHealth);
                if (healthCheckpoints.TryAdd(characterId, fresh)) return fresh;
                continue;
            }
            // A lifecycle caller can wait for queued HP without owning Writer.
            // Otherwise the role's FIFO head would wait for the waiting caller.
            lock (prior.Lifecycle)
            {
                if (!healthCheckpoints.TryGetValue(characterId, out var current) || !ReferenceEquals(current, prior)) continue;
                if (prior.AccountId != accountId) throw new InvalidDataException("runtime-health-checkpoint-owner-mismatch");
                if (!prior.IsRetired)
                    throw new InvalidDataException("runtime-health-active-incarnation-must-detach-before-replacement");
                prior.Flush();
                var fresh = new PlayerHealthCheckpoint(this, accountId, characterId, persistedHp, prior.Writer, initialHealth);
                if (healthCheckpoints.TryAdd(characterId, fresh)) return fresh;
            }
        }
    }

    public void FlushRuntimeHealth(long accountId, long characterId)
        => FlushRuntimeHealthAsync(accountId, characterId).GetAwaiter().GetResult();

    public Task FlushRuntimeHealthAsync(long accountId, long characterId)
    {
        if (!healthCheckpoints.TryGetValue(characterId, out var owner)) return Task.CompletedTask;
        if (owner.AccountId != accountId) throw new InvalidDataException("runtime-health-checkpoint-owner-mismatch");
        return owner.FlushAsync();
    }

    internal void FlushRuntimeHealth(PlayerHealthCheckpoint owner)
        => FlushRuntimeHealthAsync(owner).GetAwaiter().GetResult();

    internal async Task FlushRuntimeHealthAsync(PlayerHealthCheckpoint owner)
    {
        // Online health is exclusively in memory. Compatibility barriers called
        // by gameplay may inspect it, but cannot reserve assets or perform SQL.
        if (!owner.IsRetired) return;
        if (databasePath.Assets is not null)
        {
            await QueueScheduledHealth(owner, retiredOnly: true).ConfigureAwait(false);
            return;
        }
        lock (owner.Writer)
        {
            if (owner.Capture(retiredOnly: true) is { } pending) SaveObservedHealth(pending);
            if (!owner.IsDirty) checkpointFaults.TryRemove(owner.CharacterId, out _);
            RemoveRetired(owner);
        }
    }

    // Only retired owners may enter persistence, even if an older runtime policy
    // still requests online checkpoints. Runtime health never causes periodic SQL.
    public int SchedulePendingHealth(int batchSize = 256, bool retiredOnly = false)
    {
        if (batchSize is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(batchSize));
        lock (healthScheduling)
        {
            if (healthSchedulingStopped) return 0;
            var owners = healthCheckpoints.Values.OrderBy(v => v.CharacterId <= healthCursor)
                .ThenBy(v => v.CharacterId).ToArray();
            var admitted = 0;
            foreach (var owner in owners)
            {
                if (owner.CanRemove) { RemoveRetired(owner); continue; }
                if (owner.Capture(retiredOnly: true) is null || !scheduledHealth.TryAdd(owner.CharacterId, 0)) continue;
                try
                {
                    var task = QueueScheduledHealth(owner, retiredOnly: true);
                    pendingHealthWork.Add(task);
                    _ = ObserveHealth(owner.CharacterId, task);
                    healthCursor = owner.CharacterId;
                    if (++admitted == batchSize) break;
                }
                catch (CharacterAssetUnavailableException)
                {
                    scheduledHealth.TryRemove(owner.CharacterId, out _);
                    break; // Dirty memory is retained for the next tick.
                }
            }
            return admitted;
        }
    }

    private Task<bool> QueueScheduledHealth(PlayerHealthCheckpoint owner, bool retiredOnly)
    {
        bool Execute()
        {
            if (!Monitor.TryEnter(owner.Writer))
                throw new CharacterPersistenceBusyException($"HP writer is busy: character={owner.CharacterId}.");
            try
            {
                if (!healthCheckpoints.TryGetValue(owner.CharacterId, out var current)
                    || !ReferenceEquals(current, owner)) return false;
                if (owner.Capture(retiredOnly: true) is { } pending) SaveObservedHealth(pending, background: true);
                if (!owner.IsDirty) checkpointFaults.TryRemove(owner.CharacterId, out _);
                RemoveRetired(owner);
                return true;
            }
            finally { Monitor.Exit(owner.Writer); }
        }
        if (databasePath.Assets is { } assets) return assets.QueueHealth(owner.CharacterId, Execute);
        healthWork ??= new(4096, 4, foregroundWorkers: 0);
        return healthWork.Queue(owner.CharacterId, false, Execute, "health-checkpoint", PostgresWorkClass.Health,
            CharacterAssetCoordinator.RetryReceiptSave, retainCompletion: true);
    }

    private async Task ObserveHealth(long character, Task<bool> task)
    {
        try { await task; }
        catch (Exception error) { checkpointFaults[character] = error.Message; }
        finally
        {
            lock (healthScheduling) pendingHealthWork.Remove(task);
            scheduledHealth.TryRemove(character, out _);
        }
    }

    public async Task StopHealthCheckpointsAsync()
    {
        CharacterPersistenceWorkPool? pool;
        Task[] pending;
        lock (healthScheduling) { healthSchedulingStopped = true; pool = healthWork; pending = pendingHealthWork.ToArray(); }
        // The asset coordinator owns the shared scheduler's lifetime. Only wait
        // for this store's admitted HP work; do not close the assets queue.
        try { await Task.WhenAll(pending); }
        catch { /* ObserveHealth records each failed role, preserving dirty HP. */ }
        if (pool is not null) await pool.DisposeAsync();
    }

    // Shutdown calls this after scene/session mutation has stopped, before the
    // explicit final flush. Marking retirement never performs I/O under a scene.
    public void RetireAllRuntimeHealth()
    {
        foreach (var owner in healthCheckpoints.Values) owner.Retire();
    }

    // Explicit/manual and shutdown barrier only. Runtime uses SchedulePendingHealth.
    public int FlushPendingHealth(int batchSize = 256, bool retiredOnly = false)
    {
        if (batchSize is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(batchSize));
        var owners = healthCheckpoints.Values.Where(v => v.IsRetired).Take(batchSize).ToArray();
        var saved = 0;
        Parallel.ForEach(owners, new ParallelOptions { MaxDegreeOfParallelism = 4 }, owner =>
        {
            try
            {
                FlushRuntimeHealth(owner); Interlocked.Increment(ref saved);
            }
            catch (Exception error) when (StorageFailure.IsDatabase(error) || error is InvalidDataException
                or ArgumentException or CharacterAssetUnavailableException or CharacterAssetVersionConflictException
                or TimeoutException or CharacterPersistenceBusyException)
            { checkpointFaults[owner.CharacterId] = error.Message; }
        });
        return saved;
    }

    private void SaveObservedHealth(PlayerHealthCheckpoint.PendingHealth value, bool background = false)
    {
        // Resolving an older uncertain commit can reveal a newer dirty state.
        // Persist one fresh observation before an explicit barrier returns;
        // never loop indefinitely against continuously arriving combat changes.
        if (SaveHealth(value, background) && value.Owner.Capture(retiredOnly: true) is { } latest)
            SaveHealth(latest, background);
    }

    private bool SaveHealth(PlayerHealthCheckpoint.PendingHealth observation, bool background)
    {
        var value = observation.Owner.BeginSave(observation);
        if (value is null) return false;
        var wasUncertain = value.Owner.IsUncertain(value);
        var knownUncommitted = false;
        var commitStarted = false;
        Interlocked.Increment(ref flushingPlayers);
        try
        {
            if (databasePath.Archive is { } archive)
            {
                if (!value.Owner.HasAuthority(value) || !databasePath.RuntimeHealth.IsCurrent(value.Owner)) return false;
                var archiveFingerprint = CharacterHealthCheckpointReceiptStore.Fingerprint(value, value.Health, value.Actor?.CombatCache);
                commitStarted = true;
                try
                {
                    archive.Invoke<bool>(ArchiveBusinessOperation.FinalHealthCheckpoint,
                        new { value = CharacterHealthCheckpointReceiptStore.Fixed(value, archiveFingerprint) }, value.Owner.AccountId, value.Owner.CharacterId);
                }
                catch (InvalidDataException) { knownUncommitted = true; commitStarted = false; throw; }
                AfterHealthCheckpointCommit?.Invoke();
                value.Owner.Acknowledge(value);
                checkpointFaults.TryRemove(value.Owner.CharacterId, out _);
                return wasUncertain;
            }
            using var connection = BusinessDatabase.OpenForCharacter(databasePath, value.Owner.CharacterId,
                workClass: background ? PostgresWorkClass.Health : PostgresWorkClass.Foreground);
            connection.DefaultTimeout = 1;
            using var transaction = connection.BeginTransaction(deferred: false);
            var health = value.Health;
            var cache = value.Actor?.CombatCache;
            var fingerprint = CharacterHealthCheckpointReceiptStore.Fingerprint(value, health, cache);
            BusinessDatabase.RequireOwner(connection, transaction, value.Owner.AccountId, value.Owner.CharacterId);
            // The character row lock resolves any preceding transaction before
            // this receipt lookup. Never infer success from an equal HP value.
            if (wasUncertain && CharacterHealthCheckpointReceiptStore.HasCommitted(connection, transaction, value, fingerprint))
            {
                value.Owner.Acknowledge(value);
                checkpointFaults.TryRemove(value.Owner.CharacterId, out _);
                return true;
            }
            knownUncommitted = true;
            if (!value.Owner.HasAuthority(value) || !databasePath.RuntimeHealth.IsCurrent(value.Owner)) return false;
            // The retired incarnation owns the final memory observation. Online
            // HP, growth and Buff limits intentionally diverged from stored HP;
            // do not compare the old DB HP/cache as a checkpoint precondition.
            using var writePermission = databasePath.RuntimeHealth.AllowCheckpointWrite(value);
            CharacterProfilePersistence.Patch(connection, transaction, value.Owner.CharacterId,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = health.CurrentHp });
            CharacterHealthCheckpointReceiptStore.Record(connection, transaction, value, fingerprint);
            commitStarted = true;
            transaction.Commit();
            AfterHealthCheckpointCommit?.Invoke();
            value.Owner.Acknowledge(value);
            checkpointFaults.TryRemove(value.Owner.CharacterId, out _);
            return wasUncertain;
        }
        catch (Exception error)
        {
            if (commitStarted && (error is not PostgresDatabaseException failure || failure.Kind == PostgresFailureKind.CommitUnknown))
                value.Owner.RetainUnknown(value);
            else if (!CharacterPersistenceWorkPool.IsBusy(error) && !CharacterAssetCoordinator.RetryReceiptSave(error)
                && (!wasUncertain || knownUncommitted))
                value.Owner.AbandonUncommitted(value);
            // A failed receipt lookup must keep the original operation frozen.
            // Busy retries retain this operation too; only definite terminal
            // pre-commit failures may coalesce a newer observation.
            throw;
        }
        finally { Interlocked.Decrement(ref flushingPlayers); }
    }

    private void RemoveRetired(PlayerHealthCheckpoint owner)
    {
        if (owner.CanRemove)
            ((ICollection<KeyValuePair<long, PlayerHealthCheckpoint>>)healthCheckpoints)
                .Remove(new(owner.CharacterId, owner));
    }
}
