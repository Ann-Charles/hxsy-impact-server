using System.Collections.Concurrent;
using System.Threading.Channels;
using Impact.Server.Domain;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Runtime;

namespace Impact.Server.Persistence;

public sealed record CharacterAssetOptions(int Shards = 4, int PersistenceWorkers = 4,
    int MaximumCharacters = 256, int MaximumPendingOperations = 256, int SaveIntervalMs = 5000,
    int MaximumUnsavedAgeMs = 2000, int InstanceReserveSize = 256, int MaximumLegacyConnections = 12,
    int MaximumLegacyQueuedConnections = 32, int LeaseRenewalIntervalMs = 10000,
    int MaximumRetainedAssetRecords = 131072, long MaximumRetainedAssetBytes = 32 * 1024 * 1024,
    int SaveRetryMilliseconds = 1000, int ShutdownTimeoutMilliseconds = 30000,
    int MaximumPendingAssetRecords = 16384, long MaximumPendingAssetBytes = 4 * 1024 * 1024);
public sealed record CharacterAssetSnapshot(InventorySnapshot Inventory, CharacterInitialProfile Profile,
    long Version, long LocalSequence, long PersistedSequence)
{
    public OwnerKey Owner { get; init; }
    public long OwnerEpoch { get; init; }
    public ItemRecoveryState Recovery { get; init; } = ItemRecoveryState.Empty;
    public EquipmentEligibilitySnapshot? EquipmentEligibility { get; init; }
    public CharacterAppearance? Appearance { get; init; }
    public CharacterQuestAssetState Quests { get; init; } = CharacterQuestAssetState.Empty;
}
public sealed record CharacterAssetLoad(InventorySnapshot Inventory, CharacterInitialProfile Profile,
    long Version, long OwnerEpoch, IReadOnlyList<long> InstanceIds, long LeaseUntilUtcMs = long.MaxValue)
{
    public long LastSavedSequence { get; init; }
    public IReadOnlyList<long> GroundIds { get; init; } = [];
    public ItemRecoveryState Recovery { get; init; } = ItemRecoveryState.Empty;
    public EquipmentEligibilitySnapshot? EquipmentEligibility { get; init; }
    public CharacterAppearance? Appearance { get; init; }
    public CharacterQuestAssetState Quests { get; init; } = CharacterQuestAssetState.Empty;
}
public sealed record CharacterAssetLease(long Character, long Epoch, string Token);
public enum CharacterAssetLeaseRenewalStatus { Renewed, Busy, OwnerLost }
public sealed record CharacterAssetLeaseRenewal(CharacterAssetLeaseRenewalStatus Status, long LeaseUntilUtcMs = 0);
public sealed record CharacterAssetBatch(string Id, long AccountId, long CharacterId, string OwnerToken,
    long OwnerEpoch, long ExpectedVersion, long LastSequence, InventorySnapshot Before, InventorySnapshot After,
    ulong BeforeGold, ulong AfterGold)
{
    public CharacterInitialProfile? BeforeProfile { get; init; }
    public CharacterInitialProfile? AfterProfile { get; init; }
    public CharacterAppearance? BeforeAppearance { get; init; }
    public CharacterAppearance? AfterAppearance { get; init; }
    public IReadOnlyList<DeferredMonsterReward> Deaths { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundAdded { get; init; } = [];
    public IReadOnlyList<GroundTreasure> GroundRemoved { get; init; } = [];
    public ItemRecoveryState BeforeRecovery { get; init; } = ItemRecoveryState.Empty;
    public ItemRecoveryState AfterRecovery { get; init; } = ItemRecoveryState.Empty;
    public CharacterLocation? Location { get; init; }
    public CharacterQuestAssetState BeforeQuests { get; init; } = CharacterQuestAssetState.Empty;
    public CharacterQuestAssetState AfterQuests { get; init; } = CharacterQuestAssetState.Empty;
    public IReadOnlyList<StrengtheningAssetReceipt> StrengtheningOperations { get; init; } = [];
}
public interface ICharacterAssetPersistence
{
    CharacterAssetLoad Load(long account, long character, string token, int reserve);
    long Save(CharacterAssetBatch batch);
    IReadOnlyList<long> ReserveInstances(int count);
    IReadOnlyList<long> ReserveGroundInstances(int count) => [];
    IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases);
    CharacterAssetLeaseRenewal RenewOne(CharacterAssetLease lease)
        => Renew([lease]).Contains(lease.Character)
            ? new(CharacterAssetLeaseRenewalStatus.Renewed, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60000)
            : new(CharacterAssetLeaseRenewalStatus.OwnerLost);
    void Release(long character, string token);
}
// Remote I/O yields the renewal dispatcher; compatibility storage can retain
// its synchronous adapter without pretending a worker-blocking call is async.
public interface IAsyncCharacterAssetLeasePersistence
{
    Task<CharacterAssetLeaseRenewal> RenewOneAsync(CharacterAssetLease lease);
}
public class CharacterAssetUnavailableException(string message) : InvalidOperationException(message);

// Logical shards identify ownership; each role serializes its own memory work.
// Persistence uses bounded role FIFO queues and reserved foreground capacity.
public sealed partial class CharacterAssetCoordinator : IAsyncDisposable
{
    private sealed class Entry(long account, long character)
    {
        internal readonly long Account = account, Character = character;
        internal readonly string Token = Guid.NewGuid().ToString("N");
        internal readonly object MemoryGate = new();
        internal readonly SemaphoreSlim Strict = new(1, 1);
        internal readonly HashSet<Guid> Sessions = [];
        internal readonly Queue<long> Instances = new();
        internal readonly Queue<long> GroundIds = new();
        internal readonly List<DeferredMonsterReward> Deaths = [];
        internal readonly List<GroundTreasure> GroundAdded = [], GroundRemoved = [];
        internal readonly List<StrengtheningAssetReceipt> StrengtheningOperations = [];
        internal readonly HashSet<Guid> SeenDeaths = [];
        internal readonly HashSet<uint> RemovedGround = [];
        internal readonly Queue<Guid> DeathHistory = new();
        internal InventorySnapshot? Inventory, SavedInventory;
        internal CharacterInitialProfile? Profile, SavedProfile;
        internal EquipmentEligibilitySnapshot? EquipmentEligibility;
        internal CharacterAppearance? Appearance, SavedAppearance;
        internal CharacterQuestAssetState Quests = CharacterQuestAssetState.Empty, SavedQuests = CharacterQuestAssetState.Empty;
        internal ItemRecoveryState Recovery = ItemRecoveryState.Empty, SavedRecovery = ItemRecoveryState.Empty;
        internal CharacterLocation? PendingLocation;
        internal long Version, Epoch, Sequence, Persisted, RetryAt, LeaseUntil, RecoveryAt;
        // Only two watermarks are needed: before and after the frozen save.
        // Coalescible changes must not retain one timestamp per operation.
        internal long DirtyAt, AfterFrozenAt;
        internal ulong SavedGold;
        internal bool Loaded, Paused, Quarantined, Retired;
        internal Task? Saving, Refilling;
        internal bool Renewing;
        internal bool RenewalClosed;
        internal Task RenewalFlight = Task.CompletedTask;
        internal long NextRenewal, LeaseGeneration;
        internal Exception? RenewalFailure;
        internal Task<CharacterAssetLoad>? Loading;
        internal Exception? Failure;
        internal CharacterAssetBatch? FailedBatch, FrozenBatch;
        internal CommonAssetPending? CommonPending;
        internal readonly Dictionary<Guid, CommonAssetPending> CommonHistory = [];
        internal long CommonRetainedBytes;
        internal long CommonSavedPrefix;
    }
    private readonly ICharacterAssetPersistence persistence;
    private readonly CharacterAssetOptions options;
    private readonly ConcurrentDictionary<long, Entry> entries = new();
    private readonly CharacterPersistenceWorkPool work;
    private readonly CharacterCommandScheduler commands;
    private readonly CancellationTokenSource stopping = new();
    private readonly Task maintenance;
    private readonly SemaphoreSlim legacyConnections;
    private readonly SemaphoreSlim legacyAdmission;
    private readonly AsyncLocal<int> internalDepth = new();
    private readonly AsyncLocal<PostgresWorkClass> persistenceWorkClass = new();
    private bool disposed;
    private sealed record RenewalWork(Entry Owner, CharacterAssetLease Lease, long Generation);
    private readonly Channel<RenewalWork> renewals;
    private readonly Task[] renewalWorkers;
    private readonly object disposalGate = new();
    private Task? disposal;

    public CharacterAssetCoordinator(ICharacterAssetPersistence persistence, CharacterAssetOptions? options = null)
    {
        this.persistence = persistence; this.options = options ?? new();
        if (this.options.Shards is < 1 or > 256 || this.options.PersistenceWorkers < 2 || this.options.MaximumCharacters < 1
            || this.options.MaximumPendingOperations < 1 || this.options.SaveIntervalMs < 1
            || this.options.MaximumUnsavedAgeMs < 1 || this.options.InstanceReserveSize < 8
            || this.options.MaximumLegacyConnections < 1 || this.options.MaximumLegacyQueuedConnections < 0
            || this.options.LeaseRenewalIntervalMs is < 1 or > 20000
            || this.options.MaximumRetainedAssetRecords < 1 || this.options.MaximumRetainedAssetBytes < 1
            || this.options.MaximumPendingAssetRecords < 1 || this.options.MaximumPendingAssetBytes < 1
            || this.options.SaveRetryMilliseconds < 1 || this.options.ShutdownTimeoutMilliseconds < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        legacyConnections = new(this.options.MaximumLegacyConnections, this.options.MaximumLegacyConnections);
        legacyAdmission = new(this.options.MaximumLegacyConnections + this.options.MaximumLegacyQueuedConnections);
        renewals = Channel.CreateBounded<RenewalWork>(this.options.MaximumCharacters);
        // Lease confirmations cannot queue behind inventory saves/loads.
        renewalWorkers = Enumerable.Range(0, 2).Select(_ => Task.Run(RenewalWorker)).ToArray();
        var foregroundWorkers = Math.Min(2, this.options.PersistenceWorkers - 1);
        work = new(this.options.MaximumCharacters * 2, this.options.PersistenceWorkers - foregroundWorkers, foregroundWorkers);
        commands = new(new CharacterCommandSchedulerOptions(Shards: this.options.Shards,
            Workers: Math.Min(4, Math.Max(1, Environment.ProcessorCount)),
            MaximumOwners: this.options.MaximumCharacters,
            MaximumCommandsPerOwner: this.options.MaximumPendingOperations,
            ShutdownTimeoutMilliseconds: this.options.ShutdownTimeoutMilliseconds));
        maintenance = Task.Run(Maintain);
    }

    public CharacterCommandScheduler Commands => commands;
    public int ShardFor(long character) => commands.ShardFor(character);
    private static object Gate(Entry e) => e.MemoryGate;
    public int ActiveCharacters => entries.Count;
    internal bool InternalOperation => internalDepth.Value != 0;
    internal PostgresWorkClass WorkClass => InternalOperation ? persistenceWorkClass.Value : PostgresWorkClass.Foreground;
    internal IDisposable? EnterConnection(CancellationToken ct)
    {
        if (InternalOperation) return null;
        if (!legacyAdmission.Wait(0))
        {
            if (CharacterPersistenceWorkPool.CurrentAttempt is not null)
                throw new CharacterPersistenceBusyException("Legacy PG admission is full.");
            throw new CharacterAssetUnavailableException("Legacy PG admission is full.");
        }
        try
        {
            if (CharacterPersistenceWorkPool.CurrentAttempt is not null)
            {
                ct.ThrowIfCancellationRequested();
                if (!legacyConnections.Wait(0)) throw new CharacterPersistenceBusyException("Legacy PG capacity is busy.");
            }
            else legacyConnections.Wait(ct);
            return new ConnectionAdmission(legacyConnections, legacyAdmission);
        }
        catch { legacyAdmission.Release(); throw; }
    }
    private sealed class ConnectionAdmission(SemaphoreSlim gate, SemaphoreSlim admission) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) == 0) { gate.Release(); admission.Release(); } }
    }

    private Task<T> Queue<T>(Entry e, bool foreground, Func<T> execute, string operation = "assets",
        Func<Exception, bool>? retryable = null, CancellationToken cancellationToken = default, bool retainCompletion = false)
        => work.Queue(e.Character, foreground, () =>
        {
            var previous = persistenceWorkClass.Value;
            persistenceWorkClass.Value = foreground ? PostgresWorkClass.Foreground : PostgresWorkClass.Background;
            internalDepth.Value++;
            try { return execute(); }
            finally { internalDepth.Value--; persistenceWorkClass.Value = previous; }
        }, operation, retryable: retryable, cancellationToken: cancellationToken, retainCompletion: retainCompletion);

    // HP and asset saves use the same role FIFO. Reserve/drain before admission,
    // outside every worker/writer: HP must never wait on a save behind itself.
    // Keep strict ownership/row authorization; HP-only patches need no reload.
    internal async Task<T> QueueHealth<T>(long character, Func<T> execute)
    {
        // Only an already retired health incarnation reaches this entrance.
        // Keep its original final completion while observing the asset drain;
        // a host observation cutoff cannot turn a live save into cached failure.
        var reserved = await ReserveTransactionAsync(character, invalidateAssets: false);
        using var reservation = reserved;
        return await work.Queue(character, false, () =>
        {
            using var active = reservation?.Activate();
            return execute();
        }, "health-checkpoint", PostgresWorkClass.Health, RetryReceiptSave, retainCompletion: true);
    }

    internal static bool RetryReceiptSave(Exception error) => error is IOException or TimeoutException
        or PostgresDatabaseException { Kind: PostgresFailureKind.CommitUnknown or PostgresFailureKind.Unavailable };
    private Entry Get(long account, long character)
    {
        if (disposed)
        {
            // Shutdown denies new producers, but an already admitted coroutine
            // must finish its real commit/finally against its retained owner.
            if (commands.CurrentExecution is { CommandId: not null } turn
                && turn.Owner.AccountId == account && turn.Owner.CharacterId == character
                && entries.TryGetValue(character, out var retained) && retained.Account == account)
                return retained;
            throw new ObjectDisposedException(nameof(CharacterAssetCoordinator));
        }
        if (character <= 0 || account <= 0) throw new ArgumentOutOfRangeException(nameof(character));
        // Serialize admission so the limit cannot be exceeded by simultaneous new roles.
        lock (entries)
        {
            if (!entries.TryGetValue(character, out var entry))
            {
                if (entries.Count >= options.MaximumCharacters)
                    throw new CharacterAssetUnavailableException("Online asset character capacity reached.");
                entries[character] = entry = new(account, character);
            }
            if (entry.Account != account) throw new InvalidDataException("Character asset owner differs.");
            return entry;
        }
    }

    public async Task PrepareAsync(long account, long character, CancellationToken ct = default)
    {
        while (true)
        {
            var e = Get(account, character);
            lock (Gate(e)) { if (e.Loaded && !e.Paused && !e.Retired) return; }
            await e.Strict.WaitAsync(ct);
            try
            {
                lock (Gate(e))
                {
                    if (e.Retired) continue;
                    if (e.Loaded) return;
                    e.Paused = true;
                    e.LeaseGeneration = checked(e.LeaseGeneration + 1);
                }
                await FlushEntry(e).WaitAsync(ct);
                Task<CharacterAssetLoad> loading;
                lock (Gate(e)) loading = e.Loading ??= Queue(e, true, () => persistence.Load(e.Account, e.Character, e.Token,
                    e.Instances.Count < 8 ? options.InstanceReserveSize : 0), "asset-load", cancellationToken: ct);
                CharacterAssetLoad loaded;
                try { loaded = await loading.WaitAsync(ct); }
                catch
                {
                    lock (Gate(e)) if (loading.IsCompleted) e.Loading = null;
                    throw;
                }
                lock (Gate(e))
                {
                    e.Inventory = e.SavedInventory = Freeze(loaded.Inventory);
                    e.Profile = e.SavedProfile = FreezeProfile(loaded.Profile);
                    e.Recovery = e.SavedRecovery = loaded.Recovery.Freeze();
                    e.Quests = e.SavedQuests = loaded.Quests.Freeze();
                    e.EquipmentEligibility = loaded.EquipmentEligibility?.Freeze();
                    e.Appearance = e.SavedAppearance = loaded.Appearance;
                    e.SavedGold = Gold(e.Profile); e.Version = loaded.Version; e.Epoch = loaded.OwnerEpoch;
                    e.LeaseUntil = loaded.LeaseUntilUtcMs;
                    e.Sequence = e.Persisted = loaded.LastSavedSequence;
                    e.RenewalFailure = null; e.NextRenewal = Environment.TickCount64 + options.LeaseRenewalIntervalMs;
                    foreach (var id in loaded.InstanceIds) e.Instances.Enqueue(id);
                    foreach (var id in loaded.GroundIds) e.GroundIds.Enqueue(id);
                    try { RequireRetainedCapacity(e, e.Inventory, e.Profile, e.Recovery); }
                    catch
                    {
                        // An invalid/oversized cold cache must not become an
                        // online owner which can never admit any operation.
                        e.Inventory = e.SavedInventory = null; e.Profile = e.SavedProfile = null;
                        e.Quests = e.SavedQuests = CharacterQuestAssetState.Empty;
                        e.Recovery = e.SavedRecovery = ItemRecoveryState.Empty;
                        e.EquipmentEligibility = null; e.Loading = null;
                        e.Appearance = e.SavedAppearance = null;
                        throw;
                    }
                    e.Loaded = true; e.Failure = null;
                    e.Loading = null;
                }
                if(persistence is IAppliedCharacterAssetPersistence applied)
                    applied.Loaded(account,character,loaded);
                return;
            }
            finally { lock (Gate(e)) e.Paused = false; e.Strict.Release(); }
        }
    }

    public async Task AttachAsync(long account, long character, Guid session, CancellationToken ct = default)
    {
        while (true)
        {
            await PrepareAsync(account, character, ct);
            if (!entries.TryGetValue(character, out var e)) continue;
            lock (Gate(e))
            {
                if (!e.Loaded || e.Paused || e.Retired) continue;
                e.Sessions.Add(session); return;
            }
        }
    }

    public bool TryRead(long account, long character, out CharacterAssetSnapshot? snapshot)
    {
        snapshot = null;
        if (!entries.TryGetValue(character, out var e) || e.Account != account) return false;
        lock (Gate(e))
        {
            if (!e.Loaded || e.Paused || e.Retired) return false;
            // Hide half-applied common assets until both actual participant
            // confirmations arrive; readers retain the original visible view.
            snapshot = e.CommonPending is { Installed: true } pending ? pending.Before : Snapshot(e); return true;
        }
    }

    // Cache misses and concurrent reloads all use the same owner/Loading path;
    // callers wait before taking session/scene gates, then recheck their inputs.
    public async Task<CharacterAssetSnapshot> ReadAsync(long account, long character, CancellationToken ct = default)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (TryRead(account, character, out var current)) return current!;
            await PrepareAsync(account, character, ct);
            ct.ThrowIfCancellationRequested();
        }
    }
    // Memory-only scheduling guard. TryRead intentionally hides a paused owner,
    // which must not be mistaken for "no pending work" by automatic consumers.
    public bool HasPendingPersistence(long account, long character)
    {
        if (!entries.TryGetValue(character, out var e) || e.Account != account) return false;
        lock (Gate(e)) return !e.Retired && (e.Paused || e.Sequence > e.Persisted || e.Saving is not null);
    }
    private static CharacterAssetSnapshot Snapshot(Entry e) => new(e.Inventory!, e.Profile!, e.Version, e.Sequence, e.Persisted)
    {
        Owner = new(e.Account, e.Character), OwnerEpoch = e.Epoch,
        Recovery = e.Recovery, Quests = e.Quests, EquipmentEligibility = e.EquipmentEligibility, Appearance = e.Appearance
    };

    public NpcShopPurchaseReceipt Purchase(long account, long character,
        Func<CharacterAssetSnapshot, Func<long>, NpcShopPurchaseReceipt> calculate)
    {
        using var memory = EnterMemoryBoundary();
        var e = Get(account, character);
        using var command = RequireCommandMutation(account, character);
        lock (Gate(e))
        {
            RequireCommandAuthority(e, command);
            RequireAdmission(e);
            using var identities = new IdentityProposal(this, e);
            var receipt = calculate(Snapshot(e), identities.AllocateItem);
            var inventory = Freeze(receipt.After);
            var profile = FreezeProfile(receipt.Profile, e.Profile);
            RequireRetainedCapacity(e, inventory, profile, e.Recovery);
            RecordMutation(e);
            identities.Commit();
            e.Inventory = inventory; e.Profile = profile;
            commands.NoteMemoryAcceptance(account, character, e.Sequence);
            if (e.Instances.Count < options.InstanceReserveSize / 2 && e.Refilling is null)
                e.Refilling = CharacterCommandExecution.StartDetached(() => Refill(e));
            return receipt with { After = e.Inventory, Profile = e.Profile };
        }
    }

    private async Task Refill(Entry e)
    {
        // Always yield so assignment of Refilling precedes any completion.
        await Task.Yield();
        try
        {
            bool items, ground;
            lock (Gate(e)) { items = e.Instances.Count < options.InstanceReserveSize / 2; ground = e.GroundIds.Count < options.InstanceReserveSize / 2; }
            if (items)
            {
                var ids = await Queue(e, true, () => persistence.ReserveInstances(options.InstanceReserveSize), "reserve-item-ids");
                lock (Gate(e)) foreach (var id in ids) e.Instances.Enqueue(id);
                if (persistence is IAppliedCharacterAssetPersistence applied) applied.IdentifiersInstalled(e.Character, false, ids);
            }
            if (ground)
            {
                var ids = await Queue(e, true, () => persistence.ReserveGroundInstances(options.InstanceReserveSize), "reserve-ground-ids");
                lock (Gate(e)) foreach (var id in ids) e.GroundIds.Enqueue(id);
                if (persistence is IAppliedCharacterAssetPersistence applied) applied.IdentifiersInstalled(e.Character, true, ids);
            }
        }
        catch (Exception error)
        {
            lock (Gate(e))
                if (!e.Quarantined && e.FailedBatch is null)
                { e.Failure = error; e.RetryAt = Environment.TickCount64 + options.SaveIntervalMs; }
        }
        finally { lock (Gate(e)) e.Refilling = null; }
    }
    private static ulong Gold(CharacterInitialProfile profile) => profile.ExtendedProperties.GetValueOrDefault((ushort)1);
    private static void RecordMutation(Entry e)
    {
        var sequence = checked(e.Sequence + 1);
        var now = Environment.TickCount64;
        if (e.Sequence == e.Persisted) e.DirtyAt = now;
        if (e.FrozenBatch is not null && e.AfterFrozenAt == 0) e.AfterFrozenAt = now;
        e.Sequence = sequence;
    }
    private static InventorySnapshot Freeze(InventorySnapshot inventory) => new(
        Array.AsReadOnly(inventory.Containers.ToArray()), Array.AsReadOnly(inventory.Items.ToArray()));
    private static IReadOnlyList<uint> FreezeIds(IReadOnlyList<uint> values, IReadOnlyList<uint>? prior)
        => prior is not null && (ReferenceEquals(values, prior) || values.SequenceEqual(prior))
            ? prior : Array.AsReadOnly(values.ToArray());
    private static CharacterInitialProfile FreezeProfile(CharacterInitialProfile profile,
        CharacterInitialProfile? prior = null) => profile with
    {
        AdventureRoadNodes = FreezeIds(profile.AdventureRoadNodes, prior?.AdventureRoadNodes),
        QuestEidolonRewards = FreezeIds(profile.QuestEidolonRewards, prior?.QuestEidolonRewards),
        UtilityAbilities = prior is not null && profile.UtilityAbilities.SequenceEqual(prior.UtilityAbilities)
            ? prior.UtilityAbilities : Array.AsReadOnly(profile.UtilityAbilities.ToArray()),
        EidolonGrowthRewards = prior is not null && profile.EidolonGrowthRewards.Count == prior.EidolonGrowthRewards.Count
            && profile.EidolonGrowthRewards.All(p => prior.EidolonGrowthRewards.TryGetValue(p.Key, out var value) && p.Value == value)
            ? prior.EidolonGrowthRewards : new System.Collections.ObjectModel.ReadOnlyDictionary<uint, EidolonGrowthReward>(profile.EidolonGrowthRewards.ToDictionary()),
        QuestDisabledMissions = FreezeIds(profile.QuestDisabledMissions, prior?.QuestDisabledMissions),
        QuestTrackingSlots = profile.QuestTrackingSlots is null ? null : Impact.Server.Domain.Quests.QuestTracking.Freeze(profile.QuestTrackingSlots),
        FashionAbilities = profile.FashionAbilities.Freeze(),
        Achievements = prior is not null && ReferenceEquals(profile.Achievements, prior.Achievements)
            ? prior.Achievements : profile.Achievements.Freeze(),
        NewbieBenefits = prior is not null && ReferenceEquals(profile.NewbieBenefits, prior.NewbieBenefits)
            ? prior.NewbieBenefits : profile.NewbieBenefits.Freeze(),
        WeaponExpert = profile.WeaponExpert.Freeze(),
        WeaponInfusion = profile.WeaponInfusion.Freeze(),
        UnlockedFeatures = prior is not null && prior.UnlockedFeatures.SequenceEqual(profile.UnlockedFeatures)
            ? prior.UnlockedFeatures : Array.AsReadOnly(profile.UnlockedFeatures.ToArray()),
        Mailbox = prior is not null && ReferenceEquals(profile.Mailbox, prior.Mailbox) ? prior.Mailbox : profile.Mailbox.Freeze(),
        ExtendedProperties = new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, ulong>(
            new Dictionary<ushort, ulong>(profile.ExtendedProperties))
    };

    private Task StartSave(Entry e)
    {
        if (e.Saving is not null) return e.Saving;
        if (e.Sequence == e.Persisted) return Task.CompletedTask;
        if (e.Quarantined) return Task.FromException(e.Failure
            ?? new CharacterAssetVersionConflictException("Frozen assets lost their owner authority."));
        // An already frozen earlier batch can resolve normally. A new batch
        // must not contain a half-applied result. This waiter owns no worker.
        if (e.FailedBatch is null && e.CommonPending is { Installed: true } pending)
            return pending.Released.Task;
        var batch = e.FailedBatch ?? new CharacterAssetBatch(Guid.NewGuid().ToString("N"), e.Account, e.Character, e.Token, e.Epoch,
            e.Version, e.Sequence, e.SavedInventory!, e.Inventory!, e.SavedGold, Gold(e.Profile!))
        {
            BeforeProfile = e.SavedProfile, AfterProfile = e.Profile,
            BeforeAppearance = e.SavedAppearance, AfterAppearance = e.Appearance,
            BeforeRecovery = e.SavedRecovery, AfterRecovery = e.Recovery,
            BeforeQuests = e.SavedQuests, AfterQuests = e.Quests,
            StrengtheningOperations = Array.AsReadOnly(e.StrengtheningOperations.ToArray()),
            Location = e.PendingLocation,
            Deaths = e.Deaths.ToArray(), GroundAdded = e.GroundAdded.ToArray(), GroundRemoved = e.GroundRemoved.ToArray()
        };
        if (e.FrozenBatch is null) { e.FrozenBatch = batch; e.AfterFrozenAt = 0; }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Saving = completion.Task;
        _ = CharacterCommandExecution.StartDetached(() => Save(e, batch, completion));
        return completion.Task;
    }
    private async Task Save(Entry e, CharacterAssetBatch batch, TaskCompletionSource completion)
    {
        await Task.Yield();
        try
        {
            // Resolve/retry the SAME frozen batch identity and values.
            var version = await Queue(e, false, () => persistence.Save(batch),
                $"asset-save:{batch.Id}:{batch.LastSequence}", RetryReceiptSave);
            lock (Gate(e))
            {
                e.Version = version; e.Persisted = batch.LastSequence;
                e.SavedInventory = batch.After; e.SavedGold = batch.AfterGold;
                e.SavedProfile = batch.AfterProfile;
                e.SavedAppearance = batch.AfterAppearance;
                e.SavedRecovery = batch.AfterRecovery;
                e.SavedQuests = batch.AfterQuests.WithoutPendingAudits();
                e.Quests = e.Quests.AcknowledgeSaved(batch.AfterQuests);
                e.StrengtheningOperations.RemoveRange(0, batch.StrengtheningOperations.Count);
                if (e.PendingLocation == batch.Location) e.PendingLocation = null;
                e.Deaths.RemoveRange(0, batch.Deaths.Count);
                e.GroundAdded.RemoveRange(0, batch.GroundAdded.Count);
                e.GroundRemoved.RemoveRange(0, batch.GroundRemoved.Count);
                foreach (var treasure in batch.GroundRemoved) e.RemovedGround.Remove(treasure.ActorId);
                e.DirtyAt = e.Sequence > e.Persisted ? e.AfterFrozenAt : 0;
                e.AfterFrozenAt = 0; e.FrozenBatch = null;
                e.Failure = null; e.Saving = null;
                e.RetryAt = 0; e.FailedBatch = null;
            }
            if (persistence is IAppliedCharacterAssetPersistence applied)
                applied.Applied(batch, version);
            completion.TrySetResult();
        }
        catch (Exception error)
        {
            lock (Gate(e))
            {
                e.Failure = error; e.FailedBatch = batch; e.Saving = null;
                // Queue admission/transport failure retains the exact batch;
                // it does not poison unrelated memory changes in this role.
                e.Quarantined |= !RetryReceiptSave(error) && error is not CharacterAssetUnavailableException;
                e.RetryAt = e.Quarantined ? long.MaxValue : Environment.TickCount64 + options.SaveRetryMilliseconds;
                e.RecoveryAt = e.RetryAt;
            }
            Console.WriteLine($"[assets] frozen save retained: character={e.Character}, batch={batch.Id}, sequence={batch.LastSequence}, "
                + $"failure={error.GetType().Name}, diagnostic={SaveFailureDiagnostic(error)}");
            // Never discard a failed/unknown batch and replay it under a new ID.
            completion.TrySetException(error);
            _ = completion.Task.Exception;
        }
    }
    private static string SaveFailureDiagnostic(Exception error)
    {
        // Only the bounded exception message belongs in this one-line event;
        // do not format the request, connection, full exception or inner data.
        var message = error.Message;
        return new string(message.Take(1024).Select(value => char.IsControl(value) ? ' ' : value).ToArray());
    }
    private async Task FlushEntry(Entry e, long? capturedSequence = null)
    {
        while (true)
        {
            Task task;
            lock (Gate(e))
            {
                if (e.Persisted >= (capturedSequence ?? e.Sequence)) return;
                if (e.Quarantined && e.Failure is not null) throw e.Failure;
                task = StartSave(e);
            }
            // This is persistence metadata, also awaited by the synchronous
            // legacy transaction bridge. It must not post to that same role turn.
            await task.ConfigureAwait(false);
        }
    }
    public Task FlushAsync(long character, CancellationToken ct = default)
    {
        if (!entries.TryGetValue(character, out var e)) return Task.CompletedTask;
        long sequence; lock (Gate(e)) sequence = e.Sequence;
        return FlushEntry(e, sequence).WaitAsync(ct);
    }
    internal Task FlushThroughAsync(long character, long sequence, string? ownerToken = null)
        => entries.TryGetValue(character, out var e) && (ownerToken is null || e.Token == ownerToken)
            ? FlushEntry(e, sequence)
            : throw new CharacterAssetUnavailableException("Deferred reward owner retired or was replaced before persistence.");

    // Compatibility boundary for every registered role's legacy PG transaction.
    // Its caller must invoke this BEFORE taking the database character row lock.
    internal IDisposable? EnterTransaction(long character, CancellationToken ct = default)
    {
        if (!InternalOperation && entries.TryGetValue(character, out var known)
            && commands.HasQuarantinedOwner(new(known.Account, known.Character)))
            throw new CharacterAssetVersionConflictException("Strict storage cannot bypass unresolved role execution.");
        if (BorrowTransaction(character)) return null;
        while (true)
        {
            if (InternalOperation || !entries.TryGetValue(character, out var e)) return null;
            if (CharacterPersistenceWorkPool.CurrentAttempt is not null)
                throw new CharacterPersistenceBusyException("Scheduled strict work requires an asynchronously reserved character owner.");
            e.Strict.Wait(ct);
            try
            {
                lock (Gate(e))
                {
                    if (e.Retired) { e.Strict.Release(); continue; }
                    if (e.Quarantined || e.LeaseUntil <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                        throw new CharacterAssetVersionConflictException("Strict asset mutation lost its owner lease/version authority.");
                    if (e.CommonPending is not null)
                        throw new CharacterAssetUnavailableException("Strict storage cannot bypass this character's unresolved common participant.");
                    e.Paused = true;
                }
                FlushEntry(e).WaitAsync(ct).GetAwaiter().GetResult();
                return new TransactionScope(e);
            }
            catch { lock (Gate(e)) e.Paused = false; e.Strict.Release(); throw; }
        }
    }
    internal string? OwnerToken(long character) => entries.TryGetValue(character, out var e) ? e.Token : null;
    private sealed class TransactionScope(Entry e, bool invalidateAssets = true) : IDisposable
    {
        private bool ended;
        private bool invalidate = invalidateAssets;
        internal void PreserveUnchangedBaseline() => invalidate = false;
        public void Dispose()
        {
            if (ended) return;
            ended = true;
            // Legacy writers are fenced by PG versions. Reload once after the
            // transaction, never overwrite memory from an older receipt.
            lock (Gate(e))
            {
                if (invalidate)
                {
                    e.Loaded = false;
                    // A cancelled Prepare can leave its Load task queued. Never
                    // adopt that older observation after this strict transaction.
                    e.Loading = null;
                }
                e.Paused = false;
            }
            e.Strict.Release();
        }
    }

    private async Task Maintain()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Min(100, options.SaveIntervalMs)));
        try
        {
            while (await timer.WaitForNextTickAsync(stopping.Token))
            {
                foreach (var e in entries.Values)
                {
                    if (!Monitor.TryEnter(Gate(e))) continue;
                    try
                    {
                        if (e.Loaded && !e.Retired && !e.Quarantined && !e.RenewalClosed && e.Epoch > 0 && !e.Renewing
                            && Environment.TickCount64 >= e.NextRenewal)
                        {
                            e.Renewing = renewals.Writer.TryWrite(new(e, new(e.Character, e.Epoch, e.Token), e.LeaseGeneration));
                            if (!e.Renewing) e.NextRenewal = Environment.TickCount64 + 100;
                        }
                        if (e.FailedBatch is not null && !e.Quarantined
                            && e.Saving is null && Environment.TickCount64 >= e.RecoveryAt)
                            _ = StartSave(e);
                        if (e.Sequence != e.Persisted && !e.Quarantined && e.Saving is null && e.FailedBatch is null
                            && Environment.TickCount64 - e.DirtyAt >= options.SaveIntervalMs
                            && Environment.TickCount64 >= e.RetryAt)
                            _ = StartSave(e);
                    }
                    finally { Monitor.Exit(Gate(e)); }
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
    }
    private async Task RenewalWorker()
    {
        await foreach (var work in renewals.Reader.ReadAllAsync())
        {
            // Stop admission of new lease I/O during shutdown. An already
            // running renewal is observed through its real completion below.
            TaskCompletionSource completion;
            lock (Gate(work.Owner))
            {
                if (stopping.IsCancellationRequested || work.Owner.RenewalClosed || work.Owner.Retired
                    || work.Owner.Token != work.Lease.Token || work.Owner.Epoch != work.Lease.Epoch
                    || work.Owner.LeaseGeneration != work.Generation)
                { work.Owner.Renewing = false; continue; }
                completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                work.Owner.RenewalFlight = completion.Task;
            }
            var flight = CompleteRenewalAsync(work, completion);
            if (persistence is IAsyncCharacterAssetLeasePersistence)
                ObserveShutdownFailure(flight); // exact bounded owner flight is joined below
            else await flight.ConfigureAwait(false);
        }
    }
    private async Task CompleteRenewalAsync(RenewalWork work, TaskCompletionSource completion)
    {
        try
        {
            CharacterAssetLeaseRenewal? result = null; Exception? failure = null;
            var previous = persistenceWorkClass.Value;
            persistenceWorkClass.Value = PostgresWorkClass.Lease;
            internalDepth.Value++;
            try
            {
                result = persistence is IAsyncCharacterAssetLeasePersistence asynchronous
                    ? await asynchronous.RenewOneAsync(work.Lease).ConfigureAwait(false)
                    : persistence.RenewOne(work.Lease);
            }
            catch (Exception error) { failure = error; }
            finally { internalDepth.Value--; persistenceWorkClass.Value = previous; }
            var e = work.Owner;
            lock (Gate(e))
            {
                e.Renewing = false;
                if (e.Retired || e.Token != work.Lease.Token || e.Epoch != work.Lease.Epoch
                    || e.LeaseGeneration != work.Generation) return;
                e.NextRenewal = Environment.TickCount64 + (result?.Status == CharacterAssetLeaseRenewalStatus.Renewed
                    ? options.LeaseRenewalIntervalMs : Math.Min(options.LeaseRenewalIntervalMs, 1000));
                if (failure is not null) { e.RenewalFailure = failure; return; }
                if (result!.Status == CharacterAssetLeaseRenewalStatus.Renewed)
                {
                    if (result.LeaseUntilUtcMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                        e.RenewalFailure = new CharacterAssetUnavailableException("The actual renewed lease evidence already expired in transit.");
                    else { e.LeaseUntil = Math.Max(e.LeaseUntil, result.LeaseUntilUtcMs); e.RenewalFailure = null; }
                }
                else if (result.Status == CharacterAssetLeaseRenewalStatus.Busy)
                    e.RenewalFailure = new CharacterAssetUnavailableException("Lease row is busy; only this role will retry.");
                else
                {
                    e.RenewalFailure = e.Failure = new CharacterAssetVersionConflictException("Asset owner lease was replaced or expired.");
                    e.Quarantined = true; e.RetryAt = long.MaxValue;
                }
            }
        }
        finally { completion.TrySetResult(); }
    }
    private static Task CloseRenewals(Entry entry)
    {
        lock (Gate(entry)) { entry.RenewalClosed = true; return entry.RenewalFlight; }
    }
    private async Task DrainRenewals()
    {
        await Task.WhenAll(renewalWorkers).ConfigureAwait(false);
        var flights = entries.Values.Select(CloseRenewals).ToArray();
        await Task.WhenAll(flights).ConfigureAwait(false);
    }

    public IReadOnlyDictionary<long, string> LeaseRenewalFaults
    {
        get
        {
            var faults = new Dictionary<long, string>();
            foreach (var e in entries.Values) lock (Gate(e))
                if (!e.Retired && e.RenewalFailure is { } failure) faults[e.Character] = failure.Message;
            return faults;
        }
    }

    public async Task DetachAsync(long character, Guid session)
    {
        if (!entries.TryGetValue(character, out var e)) return;
        // This is the original accepted retirement, not a fresh foreground
        // request. Host drain owns its observation deadline; expiry cannot
        // fault/cache this final completion while its save/release still runs.
        await e.Strict.WaitAsync();
        try
        {
            lock (Gate(e))
            {
                e.Sessions.Remove(session);
                if (e.Sessions.Count != 0) return;
                if (e.CommonPending is not null)
                    throw new CharacterAssetUnavailableException("Final detach must resolve this owner's original common operation before saving/releasing.");
                e.Paused = true;
            }
            if (commands.HasQuarantinedOwner(new(e.Account, e.Character))
                || commands.HasPendingOwner(new(e.Account, e.Character)))
                throw new CharacterAssetVersionConflictException("Role execution needs recovery; final detach cannot release its persistence ownership.");
            if (e.Loading is { } loading)
                try { await loading; }
                catch when (loading.IsCompleted) { /* A failed load still needs its owner lease released. */ }
            await FlushEntry(e);
            if (e.Refilling is { } refill) await refill;
            await CloseRenewals(e).ConfigureAwait(false);
            await Queue(e, true, () => { persistence.Release(e.Character, e.Token); return true; }, "asset-release",
                retainCompletion: true);
            lock (Gate(e))
            {
                e.Retired = true;
                entries.TryRemove(new KeyValuePair<long, Entry>(character, e));
            }
        }
        finally { lock (Gate(e)) e.Paused = false; e.Strict.Release(); }
    }
    public ValueTask DisposeAsync()
    {
        lock (disposalGate) return new(disposal ??= DisposeCore());
    }
    private async Task DisposeCore()
    {
        if (disposed) return;
        disposed = true; stopping.Cancel(); await maintenance;
        var shutdownDeadlineTick = Environment.TickCount64 + options.ShutdownTimeoutMilliseconds;
        using var drain = new CancellationTokenSource(options.ShutdownTimeoutMilliseconds);
        var failures = new List<Exception>();
        renewals.Writer.TryComplete();
        Exception? commandShutdownFailure = null;
        var commandShutdown = commands.DisposeAsync().AsTask();
        var renewalShutdown = DrainRenewals();
        ObserveShutdownFailure(commandShutdown);
        ObserveShutdownFailure(renewalShutdown);
        try { await commandShutdown.WaitAsync(drain.Token); }
        catch (Exception error) { commandShutdownFailure = error; failures.Add(error); }
        try { await renewalShutdown.WaitAsync(drain.Token); }
        catch (Exception error) { failures.Add(error); }
        // A timed-out synchronous command may still own an actual memory turn.
        // Never save/release its owner as if it had finished or rolled back.
        if (commandShutdownFailure is not null || !renewalShutdown.IsCompletedSuccessfully)
            throw new AggregateException("Character command shutdown retained live ownership; asset release was not attempted.", failures);
        foreach (var e in entries.Values)
        {
            bool acquired = false;
            try
            {
                await e.Strict.WaitAsync(drain.Token); acquired = true;
                lock (Gate(e))
                {
                    if (e.CommonPending is not null)
                        throw new CharacterAssetUnavailableException("Shutdown retains an unresolved common asset participant; no owner release was attempted.");
                    e.Paused = true;
                }
                if (e.Loading is { } loading)
                    try { await loading.WaitAsync(drain.Token); }
                    catch when (loading.IsCompleted) { /* Release a possibly committed load's lease below. */ }
                await FlushEntry(e).WaitAsync(drain.Token);
                if (e.Refilling is { } refill) await refill.WaitAsync(drain.Token);
                await Queue(e, true, () => { persistence.Release(e.Character, e.Token); return true; }, "asset-release",
                    cancellationToken: drain.Token);
            }
            catch (Exception error) { failures.Add(error); }
            finally { if (acquired) e.Strict.Release(); }
        }
        try { await work.DisposeAsync(shutdownDeadlineTick); }
        catch (Exception error) { failures.Add(error); }
        if (failures.Count == 0) entries.Clear();
        stopping.Dispose();
        if (failures.Count != 0) throw new AggregateException("Asset shutdown retained unsaved state; shutdown did not complete successfully.", failures);
    }

    private static void ObserveShutdownFailure(Task task)
        => _ = task.ContinueWith(static finished => { _ = finished.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}

public sealed class CharacterAssetVersionConflictException : InvalidOperationException
{
    public CharacterAssetVersionConflictException(string message) : base(message) { }
    public CharacterAssetVersionConflictException(string message, Exception inner) : base(message, inner) { }
}
