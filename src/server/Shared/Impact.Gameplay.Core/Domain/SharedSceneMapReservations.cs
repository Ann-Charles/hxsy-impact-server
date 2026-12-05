using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    [ThreadStatic] private static Guid executingMapReservation;
    private readonly Dictionary<CombatEffectEntity, Guid> mapActorReservations = new();
    private readonly Dictionary<CombatEffectEntity, SharedSceneActor> mapBeforeImages = new();
    private readonly Dictionary<CombatEffectEntity, IReadOnlyList<CurrentEffectBuffNotification>> mapBeforeBuffs = new();
    private readonly Dictionary<CombatEffectEntity, CandidateEffectAttributeSnapshot?> mapBeforeAttributes = new();
    private readonly HashSet<ScenePlayerLease> mapRetiringPlayers = [];
    private readonly HashSet<ScenePlayerLease> mapInitializingPlayers = [];
    private readonly Dictionary<Guid, TaskCompletionSource> mapReservationCompletions = new();
    private readonly Dictionary<(Guid Operation, CandidateCombatEffectRuntime Runtime, CombatEffectEntity Caster),
        CandidateEffectRandomReplay> mapSkillAdditionalRandom = new();
    private CombatEffectEntity Entity(Entry entry) => new(entry.Actor.ActorId, entry.Token ?? entry.Incarnation);
    private bool MapActorRetiring(Entry entry) => entry.Token is { } token && mapRetiringPlayers.Contains(new(entry.Actor.ActorId, token))
        || entry.Summon is { } summon && mapRetiringPlayers.Contains(summon.Owner)
        || entry.EidolonOwner is { } eidolonOwner && mapRetiringPlayers.Contains(eidolonOwner)
        || entry.FixedEmitter is { } fixedEmitter && mapRetiringPlayers.Contains(fixedEmitter.Owner);
    private bool ActorClockReserved(Entry entry) => mapActorReservations.ContainsKey(Entity(entry))
        || entry.Token is { } token && (mapRetiringPlayers.Contains(new(entry.Actor.ActorId, token))
            || mapInitializingPlayers.Contains(new(entry.Actor.ActorId, token)))
        || entry.Summon is { } summon && mapRetiringPlayers.Contains(summon.Owner)
        || entry.EidolonOwner is { } eidolonOwner && mapRetiringPlayers.Contains(eidolonOwner)
        || entry.FixedEmitter is { } fixedEmitter && (mapRetiringPlayers.Contains(fixedEmitter.Owner)
            || mapActorReservations.ContainsKey(new(fixedEmitter.Owner.ActorId, fixedEmitter.Owner.Token)));
    private bool ActorReserved(Entry entry) => mapActorReservations.TryGetValue(Entity(entry), out var operation)
        && operation != executingMapReservation;

    public bool IsMapActionReserved(ScenePlayerLease lease)
    {
        lock (gate) return mapActorReservations.ContainsKey(new(lease.ActorId, lease.Token));
    }

    private IDisposable? ReplayMapSkillAdditionalRandom(CandidateCombatEffectRuntime runtime, CombatEffectEntity caster)
    {
        if (executingMapReservation == Guid.Empty) return null;
        if (!Monitor.IsEntered(gate) || mapActorReservations.GetValueOrDefault(caster) != executingMapReservation)
            throw new InvalidDataException("Map skill random replay lacks its exact reserved caster/operation.");
        var key = (executingMapReservation, runtime, caster);
        if (!mapSkillAdditionalRandom.TryGetValue(key, out var replay)) mapSkillAdditionalRandom.Add(key, replay = new());
        var scope = runtime.ReplayRandom(replay);
        replay.SelectRecipient(caster);
        return scope;
    }

    public SceneMapActionReservation? TryReserveMapAction(Guid operation, ScenePlayerLease source,
        IReadOnlyList<CombatEffectEntity> affected, bool requiresAlive = true)
        => TryReserveMapAction(operation, source, affected, out _, requiresAlive);

    // A failed admission may wait only on actual roots owning these exact
    // incarnations. The snapshot is taken in the same turn as the refusal;
    // callers await it outside role/world gates and fully requalify afterward.
    // Faulted resources, dead/missing actors and unidentified holds have no
    // invented completion task and retain their original refusal semantics.
    public SceneMapActionReservation? TryReserveMapAction(Guid operation, ScenePlayerLease source,
        IReadOnlyList<CombatEffectEntity> affected, out IReadOnlyList<Task> pendingCompletions,
        bool requiresAlive = true)
    {
        if (operation == Guid.Empty) throw new ArgumentException("A Map reservation requires its original joint operation.");
        pendingCompletions = [];
        lock (gate)
        {
            RequireNoHealthTransaction();
            // Admission freezes the actual current participants. In modern
            // Map the scheduled world loop owns AI/effect advancement; a
            // burst of unrelated asset requests must not each tick the map.
            if (!scheduledSnapshots) UpdateActors();
            var entities = affected.Append(new(source.ActorId, source.Token)).Distinct().OrderBy(entity => entity.ActorId).ToArray();
            if (entities.Length is < 1 or > 128) throw new InvalidDataException("Map action participant budget is invalid.");
            IReadOnlyList<Task> Pending() => entities.Select(entity => mapActorReservations.GetValueOrDefault(entity))
                .Where(root => root != Guid.Empty).Distinct()
                .Select(root => mapReservationCompletions.GetValueOrDefault(root)?.Task)
                .Where(task => task is not null).Cast<Task>().ToArray();
            if (!TryPlayer(source, out var player) || requiresAlive && !player.Actor.IsAlive) return null;
            var selected = new List<Entry>();
            foreach (var entity in entities)
            {
                if (!TryControlOwner(entity, out var entry) || entry is null || requiresAlive && !entry.Actor.IsAlive
                    || MapActorRetiring(entry) && (requiresAlive || !ReferenceEquals(entry, player))) return null;
                selected.Add(entry);
            }
            // Qualify every incarnation before reporting any busy dependency.
            // A missing/dead/retiring target must not inherit the source's
            // unrelated root, nor may an invalid source wait on a valid target.
            foreach (var entry in selected)
            {
                var entity = Entity(entry);
                if (mapActorReservations.ContainsKey(entity)
                    || targetHealthReservations.ContainsKey(entity)
                    || entry.Token is { } token && PlayerResourcesPending(new(entity.ActorId, token)))
                { pendingCompletions = Pending(); return null; }
            }
            var effectHolds = new List<IDisposable>();
            var participants = entities.ToHashSet();
            var beforeBuffs = CurrentCombatBuffFrames(participants).ToLookup(value => value.Owner);
            var beforeAttributes = CurrentCombatAttributeOverrides(participants);
            foreach (var runtime in entities.Where(combatEffectOwners.ContainsKey).Select(entity => combatEffectOwners[entity]).Distinct())
            {
                var held = runtime.TryReserveMapOwners(this, operation, entities.Where(entity => combatEffectOwners.GetValueOrDefault(entity) == runtime).ToArray());
                if (held is null)
                { foreach (var prior in effectHolds) prior.Dispose(); pendingCompletions = Pending(); return null; }
                effectHolds.Add(held);
            }
            foreach (var entry in selected)
            {
                var entity = Entity(entry); mapActorReservations.Add(entity, operation); mapBeforeImages.Add(entity, entry.Actor);
                mapBeforeBuffs.Add(entity, beforeBuffs[entity].ToArray());
                mapBeforeAttributes.Add(entity, beforeAttributes.GetValueOrDefault(entity));
            }
            var expected = selected.Select(entry => (Entry: entry, Entity: Entity(entry))).ToArray();
            mapReservationCompletions.Add(operation, new(TaskCreationOptions.RunContinuationsAsynchronously));
            return new(operation, source, Array.AsReadOnly(entities), player.Actor, inspect =>
            {
                lock (gate)
                {
                    if (expected.Any(value => !actors.TryGetValue(value.Entity.ActorId, out var live)
                        || !ReferenceEquals(live, value.Entry) || mapActorReservations.GetValueOrDefault(value.Entity) != operation))
                        throw new InvalidDataException("Map reserved incarnation changed before installation.");
                }
                var previous = executingMapReservation;
                executingMapReservation = operation;
                var scopes = new List<IDisposable>();
                try
                {
                    foreach (var runtime in entities.Where(combatEffectOwners.ContainsKey).Select(entity => combatEffectOwners[entity]).Distinct())
                        scopes.Add(runtime.EnterMapReservation(operation));
                    return inspect();
                }
                finally
                {
                    for (var i = scopes.Count - 1; i >= 0; i--) scopes[i].Dispose();
                    executingMapReservation = previous;
                }
            }, completed =>
            {
                lock (gate)
                {
                    foreach (var value in expected)
                    {
                        if (mapActorReservations.GetValueOrDefault(value.Entity) != operation)
                            throw new InvalidDataException("Map reservation release changed its original operation.");
                        mapActorReservations.Remove(value.Entity); mapBeforeImages.Remove(value.Entity);
                        mapBeforeBuffs.Remove(value.Entity); mapBeforeAttributes.Remove(value.Entity);
                    }
                    foreach (var held in effectHolds) held.Dispose();
                    if (completed) deathRewardAdmission?.CompleteMapOperation(operation);
                    CompleteMapProducedSceneEvents(operation, completed);
                    foreach (var key in mapSkillAdditionalRandom.Keys.Where(key => key.Operation == operation).ToArray())
                        mapSkillAdditionalRandom.Remove(key);
                    if (mapReservationCompletions.Remove(operation, out var settled)) settled.TrySetResult();
                }
            });
        }
    }

    public bool FreezeMapPlayerRetirement(ScenePlayerLease lease)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); UpdateActors();
            if (!TryPlayer(lease, out var player)) return false;
            if (mapRetiringPlayers.Contains(lease)) return true;
            // Already committed transient hit followups settle in this short
            // local turn before fixing the owner's natural source prefix.
            if (scheduledSnapshots)
            {
                // Settle only already committed causal work for this exact
                // owner, at the committed frame time. Never tick other roles
                // or abandon a publication when EOF precedes the next frame.
                RetryDurablePlayerPublications(lease);
                RetryTargetHealthReplays(lease);
                AdvanceEquipmentEvents(lease);
                AdvanceAreaChildEffects(lease);
                if (PendingMapRetirementPublications(lease)) return false;
            }
            else AdvanceEquipmentEvents();
            if (!TryRetirePartyBuffSource(lease)) return false;
            mapRetiringPlayers.Add(lease);
            StopPlayerActions(lease);
            playerGathering.Remove(lease);
            foreach (var field in linkedFields.Where(field => field.Parent.Source == lease).ToArray()) RemoveLinkedField(field);
            RetirePlayerTargetSelectionOwnerCore(lease);
            WithdrawRetiringRewardClaims(player);
            if (combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime))
                runtime.PauseMapRetirementClock(this, new(lease.ActorId, lease.Token));
            return true;
        }
    }

    private bool MapRetirementIncludes(ScenePlayerLease owner, params CombatEffectEntity[] participants)
        => participants.Any(entity => entity == new CombatEffectEntity(owner.ActorId, owner.Token)
            || TryControlOwner(entity, out var entry) && (entry!.Summon?.Owner == owner || entry.EidolonOwner == owner));

    private bool MapRetirementOwnsReplay(ScenePlayerLease owner, TargetHealthReservation replay)
        => replay.KillerLease == owner || TryPlayer(owner, out var player)
            && replay.FirstRewardOwner == player.CharacterId;

    private bool PendingMapRetirementPublications(ScenePlayerLease owner)
        => pendingDurablePublications.ContainsKey(owner)
            || targetHealthReservations.Values.Any(value => value.ReplayReady && MapRetirementOwnsReplay(owner, value))
            || equipmentHits.Any(hit => MapRetirementIncludes(owner, hit.Source, hit.Target))
            || attackMacroHits.Any(hit => MapRetirementIncludes(owner, hit.Attack.Caster, hit.Attack.Target))
            || pendingAreaChildren.Any(child => MapRetirementIncludes(owner, child.Application.Caster, child.Application.Target));

    public IReadOnlyList<Task> PendingMapRetirementRewards(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player) || !mapRetiringPlayers.Contains(lease))
                throw new InvalidDataException("Retirement reward barrier belongs to another actor.");
            return rewardReservations.Where(value => value.MapOperation != Guid.Empty && value.Owners.Contains(player.CharacterId!.Value))
                .Select(value => mapReservationCompletions.GetValueOrDefault(value.MapOperation)?.Task)
                .Where(value => value is not null).Cast<Task>().Distinct().ToArray();
        }
    }
    public void CompleteMapRetirementRewardFreeze(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out var player) || !mapRetiringPlayers.Contains(lease)
                || PendingMapRetirementRewards(lease).Count != 0)
                throw new InvalidDataException("A real related death proposal still owns retirement reward attribution.");
            WithdrawRetiringRewardClaims(player);
        }
    }
    private void WithdrawRetiringRewardClaims(Entry player)
    {
        foreach (var biology in actors.Values.Where(value => value.Actor.Kind == SceneActorKind.Biology && value.Actor.IsAlive
            && value.RewardOwnerCharacterId == player.CharacterId
            && !rewardReservations.Any(held => held.Includes(value.Incarnation))))
            biology.RewardOwnerCharacterId = null;
    }

    public void MarkMapPlayerReady(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!TryPlayer(lease, out _) || mapRetiringPlayers.Contains(lease))
                throw new InvalidDataException("Map initialization belongs to an unavailable actor.");
            mapInitializingPlayers.Remove(lease);
        }
    }

    // A rejected common admission can remove only its own initializing actor,
    // after its real effect/actor reservation has acknowledged Abort.
    public bool AbortInitializingMapPlayer(ScenePlayerLease lease)
    {
        lock (gate)
        {
            if (!mapInitializingPlayers.Contains(lease) || IsMapActionReserved(lease)
                || mapRetiringPlayers.Contains(lease) || !DetachPlayer(lease)) return false;
            mapInitializingPlayers.Remove(lease);
            playerFury.Remove(lease); playerHolySword.Remove(lease); playerShuriken.Remove(lease);
            RetirePlayerTargetSelectionOwnerCore(lease);
            return true;
        }
    }

    public bool TryCaptureRetiredMapPlayer(ScenePlayerLease lease, out SharedSceneActor? actor,
        out SceneKnownEnchantState? enchants, out IReadOnlyList<CandidateCombatEffectInstance> persistent, out TimeSpan capturedElapsed,
        out IReadOnlyList<Impact.Map.Runtime.MapSceneEventProducedSource> produced)
    {
        lock (gate)
        {
            RequireNoHealthTransaction(); actor = null; enchants = null; persistent = []; capturedElapsed = elapsed; produced = [];
            if (!mapRetiringPlayers.Contains(lease) || !TryPlayer(lease, out var player)
                || mapActorReservations.ContainsKey(new(lease.ActorId, lease.Token))
                || mapSourceObservations.Values.Any(value => value.Lease == lease)) return false;
            actor = player.Actor;
            enchants = player.KnownEnchants.Freeze();
            if (combatEffectOwners.TryGetValue(new(lease.ActorId, lease.Token), out var runtime))
                persistent = runtime.PersistentSnapshot(new(lease.ActorId, lease.Token));
            produced = CaptureAllMapProducedSceneEvents(lease);
            if (!DetachPlayer(lease)) return false;
            mapRetiringPlayers.Remove(lease);
            mapInitializingPlayers.Remove(lease);
            return true;
        }
    }

    public void InstallMapAssetProfile(ScenePlayerLease lease, CharacterInitialProfile profile,
        CandidatePlayerSkillAttacker? skillAttacker = null)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player) || !mapActorReservations.TryGetValue(Entity(player), out var operation)
                || operation != executingMapReservation)
                throw new InvalidDataException("Map profile installation requires its real retained joint reservation.");
            var beforeHp = player.Actor.CurrentHp;
            var leveledUp = profile.Level > player.Actor.Level;
            profile = profile with { CurrentHp = Math.Min(beforeHp, profile.MaxHp) };
            ApplyCommittedProfile(player, profile, profile.CurrentHp, profile.MaxHp);
            var maximum = player.AttributeBuildPlan is not null ? player.Actor.Attributes!.Core!.MaxHp : profile.MaxHp;
            var hp = CharacterGrowthProcessor.HealthAfterGrowth(beforeHp, maximum, leveledUp, runtimeDetached: false);
            CommitHealth(player, hp, maximum, null);
            if (skillAttacker is not null && playerTargetSkills.TryGetValue(lease, out var skill)
                && player.Actor.OffensiveCache is { } cache)
            {
                skill.Plan = skill.Plan with
                {
                    SourceOffensiveRevision = player.Actor.OffensiveCacheRevision,
                    Profile = skill.Plan.Profile with { SourceCache = cache, Attacker = skillAttacker }
                };
            }
        }
    }
}
