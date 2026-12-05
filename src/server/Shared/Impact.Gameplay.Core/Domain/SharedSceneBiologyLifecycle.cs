using System.Collections.ObjectModel;

namespace Impact.Server.Domain;

// Current .58 Biology column7 has an independently mapped native int32 layout.
// IsBoss categories4/11 and death timing are explicit V15 business candidates.
public sealed record SceneBiologyDeathCleanupProfile(bool IsBoss)
{
    public string Interpretation => "V15 ordinary biology death cleanup candidate; qualified local generators and reward consumers consume phase0 independently.";

    public static SceneBiologyDeathCleanupProfile? Create(SceneBiologyDefinition definition, bool allowToolTargets = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var type = LocalSceneInteraction.FromDefinition(definition).Type;
        if (!(type == 5 || allowToolTargets && type is 2 or 3 or 4)
            || !SceneBiologyDefinition.SupportsTemplateLevel(definition.ClientId)
            || definition.TemplateCategory is not >= 0) return null;
        return new(definition.TemplateCategory is 4 or 11);
    }
}

public enum SceneBiologyDeathPhase { Unscheduled, AwaitingCleanup, CorpseRetention, Removed }

public sealed record SceneBiologyDeathRecord(SceneDeathEvent Death, Guid Incarnation,
    SharedSceneActor FinalActor, TimeSpan DiedAt, SceneBiologyDeathPhase Phase,
    TimeSpan? NotificationReadyAt = null, TimeSpan? RemovedAt = null)
{
    public long? RewardOwnerCharacterId { get; init; }
    public bool IsToolRemoval { get; init; }
    public ScenePlayerLease? KillerLease { get; init; }
    public double RewardDropBonus { get; init; }
    public double RewardExperienceBonus { get; init; }
    public double RewardWeaponExpertExperienceBonus { get; init; }
    public SceneKnownEnchantState RewardSourceEnchants { get; init; } = new(false, new Dictionary<uint, ushort>());
    public Guid? PendingMapOperation { get; init; }
    public SceneKnownEnchantState KillerSourceEnchants { get; init; } = new(false, new Dictionary<uint, ushort>());
}

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<uint, SharedSceneActor> retiredBiology = new();
    private readonly Dictionary<uint, SceneBiologyDeathRecord> biologyDeaths = new();
    private const int BiologyTerminalJournalLimit = 2048;
    private readonly Queue<uint> removedBiologyOrder = new();

    private sealed class PendingBiologyCleanup(Guid incarnation, TimeSpan deadline, bool boss)
    {
        public Guid Incarnation { get; } = incarnation;
        public TimeSpan Deadline { get; set; } = deadline;
        public bool Boss { get; } = boss;
        public bool NotificationReady { get; set; }
    }

    // Read-only process-local terminal observations. A record's phase can change
    // without a new death sequence; use notifications for a readiness cursor.
    public IReadOnlyList<SceneBiologyDeathRecord> ReadBiologyDeaths(long afterSequence = 0) =>
        ReadBiologyDeathRecords(afterSequence, readyOnly: false);

    // A pending/unsupported death cannot advance a consumer's ready cursor.
    // Readiness is a local phase, not delivery to Mission or a reward receipt.
    public IReadOnlyList<SceneBiologyDeathRecord> ReadBiologyDeathNotifications(long afterSequence = 0) =>
        ReadBiologyDeathRecords(afterSequence, readyOnly: true);

    private IReadOnlyList<SceneBiologyDeathRecord> ReadBiologyDeathRecords(long afterSequence, bool readyOnly)
    {
        if (afterSequence < 0) throw new ArgumentOutOfRangeException(nameof(afterSequence));
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            return new ReadOnlyCollection<SceneBiologyDeathRecord>(biologyDeaths.Values
                .Where(record => record.Death.Sequence > afterSequence && (!readyOnly || record.NotificationReadyAt is not null))
                .OrderBy(record => record.Death.Sequence).ToArray());
        }
    }

    private SceneBiologyDeathRecord BiologyDeathRecord(Entry entry, SceneDeathEvent death)
    {
        var source = death.KillerActorId is { } actor && actors.TryGetValue(actor, out var killerEntry) ? killerEntry : null;
        if (source?.Actor.OwnerActorId is { } ownerId && actors.TryGetValue(ownerId, out var owner)) source = owner;
        var attributes = source?.AttributeFactory?.ReadSnapshot(epochUtc + elapsed);
        var profile = entry.Placement?.DeathCleanupProfile;
        var phase = profile is null ? SceneBiologyDeathPhase.Unscheduled : SceneBiologyDeathPhase.AwaitingCleanup;
        return new(death, entry.Incarnation, entry.Actor, elapsed, phase)
            { RewardOwnerCharacterId = entry.RewardOwnerCharacterId,
                PendingMapOperation = executingMapReservation == Guid.Empty ? null : executingMapReservation,
                RewardSourceEnchants = FreezeRewardEnchantFacts(entry.RewardOwnerCharacterId, source),
                KillerSourceEnchants = FreezeRewardEnchantFacts(null, source),
                RewardDropBonus = attributes?.Channels.GetValueOrDefault("reward.drop-rate")?.Value ?? 0,
                RewardExperienceBonus = (attributes?.Channels.GetValueOrDefault("reward.experience-rate")?.Value ?? 0)
                    + (attributes?.Channels.GetValueOrDefault("reward.monster-experience-rate")?.Value ?? 0),
                RewardWeaponExpertExperienceBonus = attributes?.Channels.GetValueOrDefault("reward.weapon-expert-experience-rate")?.Value ?? 0,
                KillerLease = rewardKillerOverrides.TryGetValue(entry.Incarnation, out var retainedKiller) ? retainedKiller
                    : death.KillerActorId is { } killer && actors.TryGetValue(killer, out var player) && player.Token is { } token
                        ? new(killer, token) : null };
    }

    private SceneKnownEnchantState FreezeRewardEnchantFacts(long? characterId, Entry? fallback)
    {
        var source = characterId is { } character ? actors.Values.FirstOrDefault(value => value.Actor.Kind == SceneActorKind.Player
            && value.CharacterId == character) : fallback;
        if (source is null) return characterId is null && fallback is null ? SceneKnownEnchantState.KnownEmpty
            : new(false, new Dictionary<uint, ushort>());
        return new(source.KnownEnchants.IsComplete,
            new System.Collections.ObjectModel.ReadOnlyDictionary<uint, ushort>(source.KnownEnchants.Stacks.ToDictionary()));
    }

    private void RecordBiologyDeath(Entry entry, SceneDeathEvent death)
    {
        var record = BiologyDeathRecord(entry, death);
        biologyDeaths.Add(entry.Actor.ActorId, record);
        CommitDeathRewardAdmission(record);
        var profile = entry.Placement?.DeathCleanupProfile;
        if (profile is not null)
            entry.PendingCleanup = new(entry.Incarnation,
                elapsed + TimeSpan.FromMilliseconds(policy.BiologyDeathDelayMilliseconds), profile.IsBoss);
    }

    private void AdvanceBiologyCleanup()
    {
        // Iterate a copy: ordinary cleanup retires entries from the live registry.
        foreach (var entry in actors.Values.Where(entry => entry.PendingCleanup is not null).ToArray())
        {
            if (ActorClockReserved(entry)) continue;
            var pending = entry.PendingCleanup!;
            if (entry.Actor.IsAlive || pending.Incarnation != entry.Incarnation)
                throw new InvalidOperationException("A biology cleanup must own its dead incarnation.");
            if (pending.Deadline > elapsed) continue;
            var record = biologyDeaths[entry.Actor.ActorId];
            if (!pending.NotificationReady)
            {
                pending.NotificationReady = true;
                record = record with { NotificationReadyAt = elapsed };
                biologyDeaths[entry.Actor.ActorId] = record;
                CompleteGeneratorDeath(entry);
                if (pending.Boss)
                {
                    // V15 second deadline starts at actual first execution, even
                    // when that execution was delayed far beyond death+0.5s.
                    pending.Deadline = elapsed + TimeSpan.FromSeconds(policy.BossCorpseSeconds);
                    biologyDeaths[entry.Actor.ActorId] = record with { Phase = SceneBiologyDeathPhase.CorpseRetention };
                    version++;
                    continue;
                }
            }
            entry.PendingAttack = null;
            entry.Threats.Clear();
            entry.PendingCleanup = null;
            RemoveBiologyActor(entry);
            retiredBiology.Add(entry.Actor.ActorId, entry.Actor);
            biologyDeaths[entry.Actor.ActorId] = record with { Phase = SceneBiologyDeathPhase.Removed, RemovedAt = elapsed };
            removedBiologyOrder.Enqueue(entry.Actor.ActorId);
            version++;
        }
        // Respawning instances can live indefinitely. Bound removed terminal
        // records; pending deaths and Boss corpses remain until their own phase.
        // Old snapshots stay immutable and actor IDs never recycle.
        while (removedBiologyOrder.Count > BiologyTerminalJournalLimit)
        {
            var id = removedBiologyOrder.Dequeue();
            biologyDeaths.Remove(id);
            if (retiredBiology.Remove(id, out var retired) && effectSummonPlacements.Remove(retired.PlacementId))
            {
                effectSummonDefinitions.Remove(retired.PlacementId);
                retireEffectSummon!(retired.PlacementId);
            }
        }
    }

    // A biology leaves both authoritative registries in the same scene turn.
    // Waiting for the next effect Tick would leave a retired incarnation in
    // otherwise complete proposals and reject unrelated living owners.
    private void RemoveBiologyActor(Entry entry)
    {
        RetireVictimFloatTrajectory(entry, "owner-retired", publish: false);
        actors.Remove(entry.Actor.ActorId);
        RemoveDepartedCombatEffectOwner(new(entry.Actor.ActorId, entry.Incarnation));
    }
}
