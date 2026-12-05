using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class DeathRewardDispatcher
{
    // A role can occupy one worker and four roots, never the whole shared queue.
    // 128 retained owners covers the single-server 100-player budget plus headroom.
    // Disconnected owners keep their slot until their admitted rewards drain.
    internal const int MaximumCharacterJobs = 4;
    internal const int MaximumCharacterSources = 128;
    internal const int MaximumRetainedCharacters = 128;
    private readonly HashSet<long> trackedCharacters = [];
    private readonly Dictionary<long, HashSet<Guid>> characterSources = new();
    private readonly Dictionary<Guid, int> reservedSourceReferences = new();
    private readonly SceneAdmission sceneAdmission;

    private bool TrackCharacter(long character)
    {
        if (trackedCharacters.Contains(character)) return true;
        if (trackedCharacters.Count >= MaximumRetainedCharacters) return false;
        trackedCharacters.Add(character); return true;
    }

    private void ReleaseIdleCharacter(long character)
    {
        if (!participants.ContainsKey(character) && !characterSources.ContainsKey(character)
            && !pending.Values.Any(p => p.Job.CharacterId == character)
            && !retainedWork.Values.Any(j => j.CharacterId == character)) trackedCharacters.Remove(character);
    }

    private void RetainStagedSource(DeathRewardWork job)
    {
        if (!TrackCharacter(job.CharacterId)) throw new IOException("Death reward owner capacity is full.");
        if (!characterSources.TryGetValue(job.CharacterId, out var sources))
            characterSources.Add(job.CharacterId, sources = []);
        if (!sources.Contains(job.Id) && sources.Count >= MaximumCharacterSources)
            throw new IOException("Death source requires scene admission before its terminal HP commit.");
        sources.Add(job.Id);
    }

    private void ReleaseSource(long character, Guid id)
    {
        reservedSourceReferences.Remove(id);
        if (!characterSources.TryGetValue(character, out var sources)) return;
        sources.Remove(id);
        if (sources.Count == 0) characterSources.Remove(character);
    }

    private sealed class SceneAdmission(DeathRewardDispatcher dispatcher) : ISceneDeathRewardAdmission
    {
        public ISceneDeathRewardReservation? TryReserve(SceneInstanceKey scene,
            IReadOnlyList<SceneBiologyDeathRecord> deaths, TimeSpan elapsed, int delayMilliseconds)
            => dispatcher.ReserveDeaths(scene, deaths, elapsed, delayMilliseconds);
    }

    private sealed class SourceReservation(DeathRewardDispatcher dispatcher,
        DeathRewardWork[] jobs) : ISceneDeathRewardReservation
    {
        private bool disposed;
        public void Commit(SceneBiologyDeathRecord death, long sceneVersion)
        {
            lock (dispatcher.admissionGate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(SourceReservation));
                foreach (var original in jobs.Where(j => j.PendingMonsters.Any(d => d.Incarnation == death.Incarnation)
                    || j.QuestDeaths.Any(d => d.Incarnation == death.Incarnation)))
                {
                    var raw = Compact(death) with
                    {
                        NotificationReadyAt = original.PendingMonsters.FirstOrDefault()?.NotificationReadyAt
                            ?? original.QuestDeaths.FirstOrDefault()?.NotificationReadyAt
                    };
                    var job = original with
                    {
                        PendingMonsters = original.PendingMonsters.Length == 0 ? [] : [raw],
                        QuestDeaths = original.QuestDeaths.Length == 0 ? [] : [raw]
                    };
                    if (!dispatcher.staged.ContainsKey(job.Id) && !dispatcher.claimedStaged.ContainsKey(job.Id))
                        dispatcher.staged.Add(job.Id, job);
                    if (!dispatcher.seen.TryGetValue(job.Scene, out var history))
                        dispatcher.seen[job.Scene] = history = (-1, new());
                    history.Seen[(death.Incarnation, job.CharacterId)] = sceneVersion;
                }
            }
        }

        public void Dispose()
        {
            lock (dispatcher.admissionGate)
            {
                if (disposed) return;
                disposed = true;
                foreach (var job in jobs)
                {
                    if (!dispatcher.reservedSourceReferences.TryGetValue(job.Id, out var references)) continue;
                    if (references > 1) { dispatcher.reservedSourceReferences[job.Id] = references - 1; continue; }
                    dispatcher.reservedSourceReferences.Remove(job.Id);
                    if (!dispatcher.staged.ContainsKey(job.Id) && !dispatcher.claimedStaged.ContainsKey(job.Id))
                        dispatcher.ReleaseSource(job.CharacterId, job.Id);
                    dispatcher.ReleaseIdleCharacter(job.CharacterId);
                }
            }
        }
    }

    private ISceneDeathRewardReservation? ReserveDeaths(SceneInstanceKey scene,
        IReadOnlyList<SceneBiologyDeathRecord> deaths, TimeSpan elapsed, int delayMilliseconds)
    {
        lock (admissionGate)
        {
            if (disposed || stopping) return null;
            var candidates = new Dictionary<Guid, DeathRewardWork>();
            foreach (var death in deaths)
            {
                Participant? rewardOwner = null;
                if (death.RewardOwnerCharacterId is { } ownerId && participants.TryGetValue(ownerId, out rewardOwner)
                    && rewardOwner.Scene == scene) Add(rewardOwner, death);
                if (death.KillerLease is { } lease && participantLeases.TryGetValue(lease, out var killer)
                    && killer.Scene == scene && killer.Character != rewardOwner?.Character) Add(killer, death);
            }
            foreach (var group in candidates.Values.GroupBy(j => j.CharacterId))
            {
                var sources = characterSources.GetValueOrDefault(group.Key);
                if ((sources?.Count ?? 0) + group.Count(j => sources?.Contains(j.Id) != true) > MaximumCharacterSources) return null;
            }
            foreach (var job in candidates.Values)
            {
                RetainStagedSource(job);
                reservedSourceReferences[job.Id] = reservedSourceReferences.GetValueOrDefault(job.Id) + 1;
            }
            return new SourceReservation(this, candidates.Values.ToArray());

            void Add(Participant participant, SceneBiologyDeathRecord death)
            {
                if (seen.TryGetValue(scene, out var history) && history.Seen.ContainsKey((death.Incarnation, participant.Character))) return;
                var id = SourceId(scene, death.Incarnation, participant.Character);
                if (staged.ContainsKey(id) || claimedStaged.ContainsKey(id)) return;
                var raw = Compact(death) with { NotificationReadyAt = death.NotificationReadyAt ?? death.DiedAt + TimeSpan.FromMilliseconds(delayMilliseconds) };
                var job = new DeathRewardWork(id, participant.Account, participant.Character, participant.Lease.ActorId, scene, [],
                    quests is not null && death.KillerLease == participant.Lease ? [raw] : [], monsters?.CapturePolicy())
                {
                    PendingMonsters = monsters is not null && !death.IsToolRemoval && death.RewardOwnerCharacterId == participant.Character ? [raw] : [],
                    NotBeforeUtcMs = checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Math.Max(0,
                        (long)((death.DiedAt + TimeSpan.FromMilliseconds(delayMilliseconds)) - elapsed).TotalMilliseconds)),
                    RuntimeContextCaptured = false
                    , PlayerLease = participant.Lease
                };
                if (job.PendingMonsters.Length != 0 || job.QuestDeaths.Length != 0) candidates.TryAdd(id, job);
            }
        }
    }

    private static Guid SourceId(SceneInstanceKey scene, Guid incarnation, long character)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            $"{scene.MapId}/{scene.InstanceId}/{incarnation:N}/{character}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
