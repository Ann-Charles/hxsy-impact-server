using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Runtime;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

internal sealed record DeathRewardWork(Guid Id, long AccountId, long CharacterId, uint PlayerActorId,
    SceneInstanceKey Scene, MonsterRewardEntry[] Monsters, SceneBiologyDeathRecord[] QuestDeaths,
    ServerConfigurationSnapshot? Policy)
{
    public int FormatVersion { get; init; } = 1;
    [JsonIgnore] public bool LegacyJournal { get; init; }
    // Retain the frozen Game ingress with this already bounded natural root.
    // Retry observes the same value/hash and never obtains a new command root.
    [JsonIgnore] public CharacterRoleOperation? RoleOperation { get; set; }
    public Dictionary<string, InventoryItem> QuestItems { get; init; } = new();
    public SceneKnownEnchantState Enchants { get; init; } = SceneKnownEnchantState.KnownEmpty;
    public bool RuntimeContextCaptured { get; init; } = true;
    public ScenePlayerLease? PlayerLease { get; init; }
    public long CreatedUtcMs { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long NotBeforeUtcMs { get; init; }
    public SceneBiologyDeathRecord[] PendingMonsters { get; init; } = [];
    public Guid[] StagedIds { get; init; } = [];
}

internal sealed record DeathRewardResult(MonsterRewardBatchReceipt? Monsters,
    IReadOnlyList<QuestEventCommit?> Quests, InventorySnapshot Inventory,
    QuestClientSnapshot? QuestSnapshot, IReadOnlyList<QuestProgress> ChangedProgress)
{ public bool MemoryAccepted { get; init; } }

// Owns bounded in-memory death work. Only pre-existing journal recovery uses file I/O.
// Database receipts remain the final authority after an unknown Commit outcome.
public sealed partial class DeathRewardDispatcher : IAsyncDisposable
{
    private const int Capacity = MaximumRetainedCharacters * MaximumCharacterJobs;
    private static readonly JsonSerializerOptions JournalJson = new() { Converters = { new UIntSetConverter() } };
    private sealed class UIntSetConverter : JsonConverter<IReadOnlySet<uint>>
    {
        public override IReadOnlySet<uint> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Expected journal effect set.");
            var values = new HashSet<uint>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (values.Count >= 4096 || !reader.TryGetUInt32(out var value)) throw new JsonException("Invalid journal effect set.");
                values.Add(value);
            }
            if (reader.TokenType != JsonTokenType.EndArray) throw new JsonException("Incomplete journal effect set.");
            return values;
        }
        public override void Write(Utf8JsonWriter writer, IReadOnlySet<uint> values, JsonSerializerOptions options)
        {
            writer.WriteStartArray(); foreach (var value in values.Order()) writer.WriteNumberValue(value); writer.WriteEndArray();
        }
    }
    private readonly MonsterRewardStore? monsters;
    private readonly NativeQuestStore? quests;
    private readonly ClientMonsterRewardCatalog? catalog;
    private readonly InventoryStore inventory;
    private readonly BusinessDatabaseTarget target;
    private sealed record DeferredAdmission(MonsterRewardBatchReceipt? Receipt, long Sequence, string? OwnerToken, DeathRewardResult Preview);
    private readonly ConcurrentDictionary<Guid, DeferredAdmission> deferred = new();
    private readonly ConcurrentDictionary<Guid, DeathRewardResult> previews = new();
    private readonly string directory;
    private readonly FileStream owner;
    // Only executable stages enter this queue. A role's async FIFO driver owns
    // its head while waiting for assets, without retaining a shared worker.
    private readonly Channel<Action> queue = Channel.CreateBounded<Action>(Capacity);
    private readonly Dictionary<long, Queue<(DeathRewardWork Job, TaskCompletionSource<DeathRewardResult> Reply)>> characterQueues = new();
    private readonly HashSet<long> drivingCharacters = [];
    private readonly ConcurrentDictionary<Guid, (DeathRewardWork Job, Task<DeathRewardResult> Task)> pending = new();
    private readonly SemaphoreSlim slots = new(Capacity, Capacity);
    private readonly Task worker;
    private readonly object admissionGate = new();
    private sealed record Participant(long Account, long Character, ScenePlayerLease Lease, SceneInstanceKey Scene);
    private readonly Dictionary<long, Participant> participants = new();
    private readonly Dictionary<ScenePlayerLease, Participant> participantLeases = new();
    private readonly Dictionary<SceneInstanceKey, (long Version, Dictionary<(Guid Death, long Character), long> Seen)> seen = new();
    private readonly Dictionary<Guid, DeathRewardWork> staged = new();
    private readonly Dictionary<Guid, Guid> claimedStaged = new();
    private readonly ConcurrentDictionary<Guid, DeathRewardWork> retainedWork = new();
    private readonly Action<Guid>? beforeJournalWrite;
    private readonly Dictionary<long, Task> admissionTails = new();
    private readonly Dictionary<long, List<Guid>> rootOrder = new();
    private readonly HashSet<Guid> journalFiles = [];
    private bool stopping;
    private bool disposed;
    private Task? disposalTask;

    internal DeathRewardDispatcher(BusinessDatabaseTarget target, InventoryStore inventory,
        MonsterRewardStore? monsters, NativeQuestStore? quests, string? directory = null,
        ClientMonsterRewardCatalog? catalog = null, Action<Guid>? beforeJournalWrite = null)
    {
        this.beforeJournalWrite = beforeJournalWrite;
        sceneAdmission = new(this);
        this.target = target; this.inventory = inventory; this.monsters = monsters; this.quests = quests; this.catalog = catalog;
        var identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target.RewardJournalIdentity)))[..24];
        this.directory = Path.GetFullPath(directory ?? Path.Combine("work", "runtime", "death-rewards", identity));
        Directory.CreateDirectory(this.directory);
        owner = new(Path.Combine(this.directory, "owner.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            foreach (var path in Directory.EnumerateFiles(this.directory, "*.json").Take(1025))
            {
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id))
                    throw new InvalidDataException("Death reward journal contains an invalid file identity.");
                journalFiles.Add(id);
            }
            if (journalFiles.Count > 1024) throw new InvalidDataException("Death reward journal exceeds its file bound.");
        }
        catch { owner.Dispose(); throw; }
        worker = Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(RunAsync)));
    }

    internal DeathRewardWork Prepare(long accountId, long characterId, uint actorId, SceneInstanceKey scene,
        IEnumerable<MonsterRewardEntry> entries, IEnumerable<SceneBiologyDeathRecord> questDeaths)
        => new(Guid.NewGuid(), accountId, characterId, actorId, scene,
            entries.Select(e => e with { Death = Compact(e.Death), PreparedDrops = CandidateMonsterRewards.Roll(e.Definition,
                dropBonusPercent: e.Death.RewardDropBonus).ToArray() }).ToArray(),
            questDeaths.Select(Compact).ToArray(), monsters?.CapturePolicy());

    internal void BindOwner(long account, long character, ScenePlayerLease lease, SceneInstanceKey scene,
        SharedSceneInstance? world = null)
    {
        world?.SetDeathRewardAdmission(sceneAdmission);
        lock (admissionGate)
        {
            if (!TrackCharacter(character)) throw new IOException("Death reward owner capacity is full; retry scene entry after owners drain.");
            if (participants.TryGetValue(character, out var previous)) participantLeases.Remove(previous.Lease);
            var participant = new Participant(account, character, lease, scene);
            participants[character] = participant; participantLeases[lease] = participant;
        }
    }

    internal void UnbindOwner(long character, ScenePlayerLease lease)
    {
        lock (admissionGate)
            if (participants.TryGetValue(character, out var owner) && owner.Lease == lease)
            {
                participants.Remove(character);
                participantLeases.Remove(lease);
                if (!participants.Values.Any(p => p.Scene == owner.Scene)) seen.Remove(owner.Scene);
                ReleaseIdleCharacter(character);
            }
    }

    // Terminal presentation requires only bounded memory admission. No file or PG I/O.
    internal void StageSceneDeaths(SceneInstanceKey scene,
        SharedSceneSnapshot snapshot, int delayMilliseconds)
    {
        lock (admissionGate)
        {
            ObjectDisposedException.ThrowIf(disposed || stopping, this);
            if (!seen.TryGetValue(scene, out var history)) history = (-1, new());
            if (snapshot.Version >= history.Version)
            {
                var retained = snapshot.BiologyDeaths.Select(d => d.Incarnation).ToHashSet();
                foreach (var old in history.Seen.Where(p => p.Value <= snapshot.Version && !retained.Contains(p.Key.Death)).ToArray())
                    history.Seen.Remove(old.Key);
                history.Version = snapshot.Version;
            }
            seen[scene] = history;
            foreach (var death in snapshot.BiologyDeaths)
            {
                Participant? rewardOwner = null;
                if (death.RewardOwnerCharacterId is { } character && participants.TryGetValue(character, out rewardOwner)
                    && rewardOwner.Scene == scene) Stage(rewardOwner);
                if (death.KillerLease is { } killerLease && participantLeases.TryGetValue(killerLease, out var killer)
                    && killer.Scene == scene && killer.Character != rewardOwner?.Character) Stage(killer);
                void Stage(Participant participant)
                {
                    var key = (death.Incarnation, participant.Character);
                    if (history.Seen.ContainsKey(key)) return;
                    var raw = Compact(death) with { NotificationReadyAt = death.NotificationReadyAt ?? death.DiedAt + TimeSpan.FromMilliseconds(delayMilliseconds) };
                    var id = SourceId(scene, death.Incarnation, participant.Character);
                    if (staged.ContainsKey(id) || claimedStaged.ContainsKey(id)) { history.Seen.TryAdd(key, snapshot.Version); return; }
                    var job = new DeathRewardWork(id, participant.Account, participant.Character, participant.Lease.ActorId, scene, [],
                        quests is not null && death.KillerLease == participant.Lease ? [raw] : [], monsters?.CapturePolicy())
                    {
                        PendingMonsters = monsters is not null && !death.IsToolRemoval && death.RewardOwnerCharacterId == participant.Character ? [raw] : [],
                        NotBeforeUtcMs = checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Math.Max(0,
                            (long)((death.DiedAt + TimeSpan.FromMilliseconds(delayMilliseconds)) - snapshot.Elapsed).TotalMilliseconds)),
                        RuntimeContextCaptured = false
                        , PlayerLease = participant.Lease
                    };
                    if (job.PendingMonsters.Length == 0 && job.QuestDeaths.Length == 0) { history.Seen.TryAdd(key, snapshot.Version); return; }
                    // Production deaths were reserved atomically before their HP
                    // cuts. Legacy/direct staging is a bounded compatibility path.
                    RetainStagedSource(job);
                    staged.Add(id, job); history.Seen.TryAdd(key, snapshot.Version);
                }
            }
        }
    }

    internal DeathRewardWork? ComposeStaged(long character, SceneInstanceKey scene,
        SceneKnownEnchantState enchants, bool retiring)
    {
        lock (admissionGate)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var candidates = staged.Values.Where(j => !claimedStaged.ContainsKey(j.Id) && j.CharacterId == character && j.Scene == scene
                && (retiring || j.NotBeforeUtcMs <= now)).OrderBy(j => j.PendingMonsters.FirstOrDefault()?.Death.Sequence ?? j.QuestDeaths.FirstOrDefault()?.Death.Sequence ?? 0)
                .ThenBy(j => j.CreatedUtcMs).ToArray();
            if (candidates.Length == 0) return null;
            var first = candidates[0];
            var selected = candidates.TakeWhile(j => j.Policy?.Revision == first.Policy?.Revision && j.PlayerLease == first.PlayerLease)
                .Take(first.Policy?.Runtime.DeathSettlementBatchSize ?? quests!.RuntimePolicy.DeathSettlementBatchSize).ToArray();
            return first with
            {
                Id = Guid.NewGuid(), Monsters = selected.SelectMany(j => j.Monsters).ToArray(),
                PendingMonsters = selected.SelectMany(j => j.PendingMonsters).ToArray(),
                QuestDeaths = selected.SelectMany(j => j.QuestDeaths).DistinctBy(d => d.Incarnation).ToArray(),
                StagedIds = selected.Select(j => j.Id).ToArray(), Enchants = enchants, RuntimeContextCaptured = true,
                QuestItems = selected.SelectMany(j => j.QuestItems).GroupBy(p => p.Key)
                    .ToDictionary(g => g.Key, g => g.First().Value)
            };
        }
    }

    internal bool HasStaged(long character, SceneInstanceKey scene)
    { lock (admissionGate) return staged.Values.Any(j => j.CharacterId == character && j.Scene == scene); }

    // Frozen ordinary rewards enter the common memory owner and save in the background.
    // Quest transactions retain their committed-result publication boundary.
    internal Task<DeathRewardResult> Submit(DeathRewardWork job) => SubmitCore(job, draining: false);

    private Task<DeathRewardResult> SubmitCore(DeathRewardWork job, bool draining)
    {
        if (job.CharacterId <= 0 || job.AccountId <= 0 || job.Id == Guid.Empty
            || job.Monsters.Length + job.PendingMonsters.Length > MaximumCharacterSources
            || job.QuestDeaths.Length > MaximumCharacterSources || job.StagedIds.Length > MaximumCharacterSources)
            throw new InvalidDataException("Death reward root identity or source count is outside its bounded contract.");
        Task predecessor;
        var admission = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completion = new TaskCompletionSource<DeathRewardResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (admissionGate)
        {
            ObjectDisposedException.ThrowIf(disposed || stopping && !draining, this);
            if (pending.TryGetValue(job.Id, out var existing)) return existing.Task;
            if (rootOrder.TryGetValue(job.CharacterId, out var ordered)
                && ordered.FirstOrDefault(id => !pending.ContainsKey(id)) is var waiting
                && waiting != Guid.Empty && waiting != job.Id)
                throw new IOException("An earlier reward root is unconfirmed; retry its original identity first.");
            if (!TrackCharacter(job.CharacterId) || pending.Values.Count(p => p.Job.CharacterId == job.CharacterId) >= MaximumCharacterJobs)
                throw new IOException("This character's death reward queue is full; its original reward remains pending.");
            if (!slots.Wait(0))
            { ReleaseIdleCharacter(job.CharacterId); throw new IOException("Death reward queue is full; the reward remains pending."); }
            if (job.StagedIds.Any(id => claimedStaged.TryGetValue(id, out var parent) && parent != job.Id))
            { slots.Release(); throw new IOException("Death sources already belong to another admitted batch."); }
            pending[job.Id] = (job, completion.Task);
            if (!rootOrder.TryGetValue(job.CharacterId, out ordered)) rootOrder.Add(job.CharacterId, ordered = []);
            if (!ordered.Contains(job.Id)) ordered.Add(job.Id);
            predecessor = admissionTails.GetValueOrDefault(job.CharacterId) ?? Task.CompletedTask;
            admissionTails[job.CharacterId] = admission.Task;
            foreach (var id in job.StagedIds) claimedStaged[id] = job.Id;
        }
        // A completed predecessor preserves immediate in-memory publication.
        // A slow predecessor yields this caller instead of synchronously waiting.
        if (predecessor.IsCompletedSuccessfully)
            _ = AdmitAsync(job, predecessor, admission, completion);
        else
            _ = CharacterCommandExecution.StartDetached(() => AdmitAsync(job, predecessor, admission, completion));
        return completion.Task;
    }

    private async Task AdmitAsync(DeathRewardWork job, Task predecessor, TaskCompletionSource admission,
        TaskCompletionSource<DeathRewardResult> completion)
    {
        try
        {
            // Only this role waits for its preceding admission. No shared gate
            // owns file I/O, catalog qualification or memory reward mutation.
            await predecessor.ConfigureAwait(false);
            job = RetainOrRead(job);
            if (!job.LegacyJournal && !deferred.ContainsKey(job.Id) && target.Assets is { } assets
                && assets.TryRead(job.AccountId, job.CharacterId, out _))
            {
                job = Resolve(job);
                await AdmitOrderedMemoryRewardAsync(job, assets).ConfigureAwait(false);
            }
            var start = false;
            lock (admissionGate)
            {
                RequirePredecessorsPending(job);
                pending[job.Id] = (job, completion.Task);
                if (!characterQueues.TryGetValue(job.CharacterId, out var backlog))
                {
                    backlog = new(); characterQueues.Add(job.CharacterId, backlog);
                }
                backlog.Enqueue((job, completion));
                var order = rootOrder[job.CharacterId];
                var sorted = backlog.OrderBy(item => order.IndexOf(item.Job.Id)).ToArray();
                backlog.Clear(); foreach (var item in sorted) backlog.Enqueue(item);
                start = TryStartCharacter(job.CharacterId);
                foreach (var child in job.StagedIds) staged.Remove(child);
                if (!seen.TryGetValue(job.Scene, out var history)) seen[job.Scene] = history = (-1, new());
                foreach (var death in job.Monsters.Select(e => e.Death).Concat(job.PendingMonsters).Concat(job.QuestDeaths))
                    history.Seen.TryAdd((death.Incarnation, job.CharacterId), history.Version);
            }
            if (start) _ = CharacterCommandExecution.StartDetached(() => RunCharacterAsync(job.CharacterId));
        }
        catch (Exception error)
        {
            // Keep the same frozen root after failed memory/worker admission.
            var retained = retainedWork.ContainsKey(job.Id) || job.LegacyJournal;
            List<TaskCompletionSource<DeathRewardResult>> blocked;
            lock (admissionGate)
            {
                blocked = FailQueuedFollowers(job);
                pending.TryRemove(job.Id, out _); slots.Release();
                if (!retained)
                {
                    foreach (var id in job.StagedIds) claimedStaged.Remove(id);
                    ForgetRootOrder(job);
                }
                ReleaseIdleCharacter(job.CharacterId);
                if (disposed && pending.IsEmpty) queue.Writer.TryComplete();
            }
            completion.TrySetException(error);
            foreach (var reply in blocked)
                reply.TrySetException(new IOException("An earlier reward admission failed; retry the retained roots in order.", error));
        }
        finally
        {
            lock (admissionGate)
                if (admissionTails.GetValueOrDefault(job.CharacterId) == admission.Task) admissionTails.Remove(job.CharacterId);
            admission.TrySetResult();
        }
    }
    internal bool TryTakePreview(Guid id, out DeathRewardResult? result) => previews.TryRemove(id, out result);
    internal void ForgetPreview(Guid id) => previews.TryRemove(id, out _);

    private DeathRewardWork RetainOrRead(DeathRewardWork job)
    {
        if (retainedWork.TryGetValue(job.Id, out var existing)) return existing;
        if (job.LegacyJournal) job = Read(PathFor(job.Id));
        lock (admissionGate)
        {
            if (!TrackCharacter(job.CharacterId)
                || retainedWork.Values.Count(j => j.CharacterId == job.CharacterId) >= MaximumCharacterJobs)
                throw new IOException("This character's retained reward roots are full; earlier roots must drain first.");
            retainedWork.TryAdd(job.Id, job);
        }
        return retainedWork[job.Id];
    }

    // Host startup calls this before accepting logins. A damaged/unsupported
    // journal or unresolved database failure fails closed, never silently drops it.
    internal async Task RecoverAsync(long? characterId = null)
    {
        var recoverable = new List<DeathRewardWork>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Take(1025))
        {
            DeathRewardWork job;
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id)
                && pending.TryGetValue(id, out var running))
            {
                if (characterId is null || running.Job.CharacterId == characterId) await running.Task.ConfigureAwait(false);
                continue;
            }
            try { job = Read(path); }
            catch (FileNotFoundException) { continue; } // Worker already committed and retired it.
            recoverable.Add(job);
        }
        if (recoverable.Count > 1024) throw new InvalidDataException("Death reward journal exceeds its file bound.");
        var children = recoverable.SelectMany(j => j.StagedIds).ToHashSet();
        foreach (var job in recoverable.Where(j => !children.Contains(j.Id)).OrderBy(j => j.CreatedUtcMs)
            .ThenBy(j => j.PendingMonsters.FirstOrDefault()?.Death.Sequence ?? j.Monsters.FirstOrDefault()?.Death.Death.Sequence
                ?? j.QuestDeaths.FirstOrDefault()?.Death.Sequence ?? 0))
            if (characterId is null || job.CharacterId == characterId) await Submit(job).ConfigureAwait(false);
    }

    private DeathRewardWork Resolve(DeathRewardWork job)
    {
        job = retainedWork.GetValueOrDefault(job.Id) ?? job;
        while (job.PendingMonsters.Length != 0)
        {
            if (catalog is null) throw new InvalidDataException("Pending death needs the configured current monster catalog.");
            var death = job.PendingMonsters[0];
            var resolved = job.Monsters.ToList();
            if (catalog.IsOrdinarySource(death.FinalActor.BiologyId))
            {
                var definition = catalog.Get(death.FinalActor.BiologyId);
                resolved.Add(new(death, definition) { PreparedDrops = CandidateMonsterRewards.Roll(definition,
                    dropBonusPercent: death.RewardDropBonus).ToArray() });
            }
            job = job with { Monsters = resolved.ToArray(), PendingMonsters = job.PendingMonsters[1..] };
            Freeze(job); // Preserve every resolved draw across in-process retries.
        }
        return job;
    }

    private string PathFor(Guid id) => Path.Combine(directory, $"{id:N}.json");
    private DeathRewardWork Read(string path)
    {
        if (new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException("Death reward journal exceeds its size bound.");
        var job = JsonSerializer.Deserialize<DeathRewardWork>(File.ReadAllBytes(path), JournalJson)
            ?? throw new InvalidDataException("Death reward journal is empty.");
        if (job.FormatVersion != 1 || job.Id == Guid.Empty || PathFor(job.Id) != path || job.AccountId <= 0 || job.CharacterId <= 0
            || job.Monsters.Length + job.PendingMonsters.Length > 128 || job.QuestDeaths.Length > 128 || job.StagedIds.Length > 128
            || job.Monsters.Any(e => e.PreparedDrops is null))
            throw new InvalidDataException("Death reward journal identity or prepared rewards are invalid.");
        return job with { LegacyJournal = true };
    }
    private void Freeze(DeathRewardWork job)
    {
        retainedWork[job.Id] = job;
        if (job.LegacyJournal) SaveLegacy(job);
    }
    private void SaveLegacy(DeathRewardWork job)
    {
        beforeJournalWrite?.Invoke(job.Id);
        var data = JsonSerializer.SerializeToUtf8Bytes(job, JournalJson);
        if (data.Length > 4 * 1024 * 1024) throw new InvalidDataException("Death reward journal exceeds its size bound.");
        var temporary = PathFor(job.Id) + ".writing";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        { file.Write(data); file.Flush(flushToDisk: true); }
        File.Move(temporary, PathFor(job.Id), overwrite: true);
    }
    private static SceneBiologyDeathRecord Compact(SceneBiologyDeathRecord death) => death with
    {
        FinalActor = new(death.FinalActor.ActorId, SceneActorKind.Biology, death.FinalActor.PlacementId,
            death.FinalActor.BiologyId, death.FinalActor.Position, death.FinalActor.Level, 0, death.FinalActor.MaxHp, true)
    };
    public ValueTask DisposeAsync()
    {
        lock (admissionGate) return new(disposalTask ??= DisposeCoreAsync());
    }
    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); // Never drain storage while holding admission metadata.
        DeathRewardWork[] remaining;
        lock (admissionGate)
        {
            stopping = true;
            remaining = retainedWork.Values.Concat(pending.Values.Select(p => p.Job))
                .Concat(staged.Values.Where(j => !claimedStaged.ContainsKey(j.Id)))
                .DistinctBy(j => j.Id).OrderBy(j => j.CharacterId)
                .ThenBy(j => rootOrder.TryGetValue(j.CharacterId, out var order) && order.IndexOf(j.Id) is var index && index >= 0
                    ? index : int.MaxValue).ThenBy(j => j.CreatedUtcMs).ToArray();
        }
        Exception? failure = null;
        try
        {
            // Normal shutdown persists admitted memory work, even when its
            // session departed before composing a final batch. One failing
            // owner does not prevent attempted drainage of the other owners.
            foreach (var job in remaining)
            {
                if (pending.TryGetValue(job.Id, out var running))
                {
                    try { await running.Task.ConfigureAwait(false); continue; }
                    catch { /* Retry the same frozen root once below. */ }
                }
                // A worker may have finished after the shutdown snapshot.
                // Do not resubmit a retired root or draw its rewards again.
                lock (admissionGate)
                    if (!retainedWork.ContainsKey(job.Id) && !staged.ContainsKey(job.Id)) continue;
                await slots.WaitAsync().ConfigureAwait(false); slots.Release();
                try { await SubmitCore(job, draining: true).ConfigureAwait(false); }
                catch (Exception error) { failure ??= error; }
            }
        }
        finally
        {
            lock (admissionGate)
            {
                disposed = true; if (pending.IsEmpty) queue.Writer.TryComplete();
            }
            try { await worker.ConfigureAwait(false); }
            finally { previews.Clear(); deferred.Clear(); owner.Dispose(); slots.Dispose(); }
        }
        if (staged.Count != 0 || retainedWork.Count != 0)
            throw new IOException($"Death memory work was not drained: staged={staged.Count}, failed={retainedWork.Count}.", failure);
    }
}
