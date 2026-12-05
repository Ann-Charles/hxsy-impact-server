namespace Impact.Server.Domain;

public sealed record SceneBiologyCombatTarget(SharedSceneActor Actor, Guid Incarnation,
    LocalScenePlacement Placement);

// Supplied by the hash-checked current catalog/profile adapter. No value is
// obtained from C31053 except the actor identity and the separately handled mode.
public sealed record ScenePlayerOrdinaryAttackProfile(CandidatePlayerMeleeAttacker Attacker,
    CandidateOrdinaryAttackSlices Action, int AttackSpeedTenths, float MaximumRange,
    string Provenance, PlayerOffensiveCacheSnapshot SourceCache);

public sealed record ScenePlayerMeleeResourceCommit(bool Accepted,
    CharacterInitialProfile? Profile = null, string? Detail = null,
    CandidatePlayerMeleeAttacker? Attacker = null, PlayerOffensiveCacheSnapshot? SourceCache = null);

public enum ScenePlayerOrdinaryAttackError
{
    SourceLeaseInvalid, SourceDead, SourceProfileChanged, TargetUnknown,
    TargetNotOffensive, TargetDead, TargetProfileChanged, AttackPending,
    Cooldown, OutOfRange, ResourceRejected, SourceControlled, AttributeUnavailable
}

public sealed class ScenePlayerOrdinaryAttackPlan
{
    internal ScenePlayerOrdinaryAttackPlan(ScenePlayerLease source,
        uint targetActorId, Guid targetIncarnation, long sourceOffensiveCacheRevision,
        TimeSpan startedAt, IReadOnlyList<TimeSpan> deadlines, int actionId,
        CandidatePlayerMeleeDamageResult result, IReadOnlyList<int> damages)
    {
        Source = source;
        TargetActorId = targetActorId;
        TargetIncarnation = targetIncarnation;
        SourceOffensiveCacheRevision = sourceOffensiveCacheRevision;
        StartedAt = startedAt;
        Deadlines = deadlines;
        ActionId = actionId;
        Result = result;
        Damages = damages;
    }

    public ScenePlayerLease Source { get; }
    public uint TargetActorId { get; }
    public Guid TargetIncarnation { get; }
    public long SourceOffensiveCacheRevision { get; internal set; }
    public TimeSpan StartedAt { get; }
    public IReadOnlyList<TimeSpan> Deadlines { get; }
    public int ActionId { get; }
    public CandidatePlayerMeleeDamageResult Result { get; }
    public IReadOnlyList<int> Damages { get; }
}

public sealed record ScenePlayerOrdinaryCombatEvent(long Sequence, TimeSpan At,
    SceneOrdinaryCombatEventKind Kind, ScenePlayerLease Source, uint TargetActorId,
    Guid TargetIncarnation, int ActionId, CandidateOrdinaryMeleeOutcome Outcome,
    int PresentationAmount, int SliceIndex, SceneHealthChange? HealthChange);

public sealed partial class SharedSceneInstance
{
    private sealed class PendingPlayerOrdinaryAttack(ScenePlayerOrdinaryAttackPlan plan)
    {
        public ScenePlayerOrdinaryAttackPlan Plan { get; } = plan;
        public int NextSlice { get; set; }
    }

    private readonly Dictionary<ScenePlayerLease, PendingPlayerOrdinaryAttack> playerOrdinaryAttacks = new();
    private readonly Dictionary<ScenePlayerLease, TimeSpan> playerOrdinaryDeadlines = new();
    private readonly Queue<ScenePlayerOrdinaryCombatEvent> playerOrdinaryEvents = new();
    private long playerOrdinarySequence;

    // The capability includes the incarnation so neither a regenerated actor
    // nor a new player login can inherit a previous request's qualified target.
    public bool TryGetBiologyCombatTarget(ScenePlayerLease source, uint targetActorId,
        out SceneBiologyCombatTarget? target)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            target = null;
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !actors.TryGetValue(targetActorId, out var entry)
                || entry.Actor.Kind != SceneActorKind.Biology || entry.Placement is null
                || !entry.Actor.IsOffensiveTarget || !entry.Actor.IsAlive || entry.IsMovingInvulnerable) return false;
            target = new(entry.Actor, entry.Incarnation, entry.Placement);
            return true;
        }
    }

    // resourceCommit must validate its result before committing its synchronous
    // inventory transaction. Explicit no-weapon/no-durability qualification can
    // return Accepted with no profile; a missing adapter cannot do so.
    public ScenePlayerOrdinaryAttackError? TryBeginPlayerOrdinaryAttack(
        ScenePlayerLease source, SceneBiologyCombatTarget target,
        CandidatePlayerMeleeTarget targetAttributes, ScenePlayerOrdinaryAttackProfile profile,
        Func<ScenePlayerMeleeResourceCommit> resourceCommit,
        out ScenePlayerOrdinaryAttackPlan? plan,
        Func<ScenePlayerMeleeResourceCommit>? attackResources = null,
        SceneMapOrdinaryTrigger? preparedTrigger = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(targetAttributes);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(resourceCommit);
        ValidatePlayerOrdinaryProfile(profile);
        ValidatePlayerOrdinaryTarget(targetAttributes);
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            plan = null;
            PrunePlayerOrdinaryAttacks();
            if (!TryPlayer(source, out var player)) return ScenePlayerOrdinaryAttackError.SourceLeaseInvalid;
            if (PlayerResourcesPending(source)) return ScenePlayerOrdinaryAttackError.AttackPending;
            // A retained Map action can span a scheduled frame. Its actors
            // are protected from unrelated mutations, but the authoritative
            // scene phase may now select a different precompiled expiry frame.
            RefreshPlayerAttributeSnapshot(player);
            if (!player.Actor.IsAlive) return ScenePlayerOrdinaryAttackError.SourceDead;
            if (!EvaluateCombatQualification(player.CombatAuthority?.EffectsQualified))
                return ScenePlayerOrdinaryAttackError.ResourceRejected;
            if (playerFury.TryGetValue(source, out var fury)
                && (fury.PendingUpdate is not null || fury.Faulted))
                return ScenePlayerOrdinaryAttackError.ResourceRejected;
            if (player.Actor.OffensiveCache != profile.SourceCache || player.Actor.Level != profile.Attacker.Level)
                return ScenePlayerOrdinaryAttackError.SourceProfileChanged;
            if (!actors.TryGetValue(target.Actor.ActorId, out var entry))
                return ScenePlayerOrdinaryAttackError.TargetUnknown;
            if (ActorReserved(entry)) return ScenePlayerOrdinaryAttackError.AttackPending;
            if (entry.Incarnation != target.Incarnation || entry.Actor.Level != targetAttributes.Level
                || entry.Actor.BiologyId != target.Actor.BiologyId)
                return ScenePlayerOrdinaryAttackError.TargetProfileChanged;
            if (entry.Actor.Kind != SceneActorKind.Biology || !entry.Actor.IsOffensiveTarget || entry.IsMovingInvulnerable)
                return ScenePlayerOrdinaryAttackError.TargetNotOffensive;
            if (!entry.Actor.IsAlive) return ScenePlayerOrdinaryAttackError.TargetDead;
            if (playerOrdinaryAttacks.ContainsKey(source) || playerTargetSkills.ContainsKey(source) || playerGathering.ContainsKey(source))
                return ScenePlayerOrdinaryAttackError.AttackPending;

            // V15 57C551: full signed interval -> double*0.8 -> trunc -> signed16.
            // Reserve before distance/CanAttack, independently of the key budget.
            var attackSpeedTenths = player.AttributeBuildPlan is not null
                ? player.Actor.Attributes!.Core!.AttackClockTenths!.Value : profile.AttackSpeedTenths;
            var cooldownTenths = checked((short)(int)(attackSpeedTenths * .8d));
            if (playerOrdinaryDeadlines.TryGetValue(source, out var deadline) && elapsed <= deadline)
                return ScenePlayerOrdinaryAttackError.Cooldown;
            playerOrdinaryDeadlines[source] = elapsed + TimeSpan.FromMilliseconds(cooldownTenths * 100);
            if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, entry.Actor.Position)
                > (double)profile.MaximumRange * profile.MaximumRange)
                return ScenePlayerOrdinaryAttackError.OutOfRange;
            if (elapsed < player.NativeFloatUntil
                || !player.CombatControls.TryGet(CandidateEffectControl.NoAttack, out var noAttack) || noAttack > 0)
                return ScenePlayerOrdinaryAttackError.SourceControlled;

            try
            {
                EnsureBiologyAttributeFactory(entry, new(entry.Actor.ActorId, entry.Incarnation));
                if (!BiologyCombatEffectsQualified(entry))
                    throw new InvalidDataException("ordinary-target-effect-sources-unqualified");
                CombatDamageCalculator.ValidatePlayerMeleeAttributes(new(player.Actor.Attributes!, new(SkillElement: 0,
                    TargetCategory: entry.Placement?.CombatClassification?.Category,
                    TargetAttribute: entry.Placement?.AgainstTargetAttribute), epochUtc + elapsed),
                    new(entry.AttributeFactory!.ReadSnapshot(epochUtc + elapsed), new(SkillElement: 0,
                        AttackerCategory: "hostile-player"), epochUtc + elapsed));
            }
            catch (InvalidDataException error)
            {
                Console.WriteLine($"[{timeProvider.GetUtcNow():O}] local ordinary attribute refused: source=0x{source.ActorId:X8}, "
                    + $"target=0x{entry.Actor.ActorId:X8}, reason={error.Message}; before resource commit");
                return ScenePlayerOrdinaryAttackError.AttributeUnavailable;
            }

            var resources = RunPlayerResourceCommit(source, player, resourceCommit, combatResource: true);
            if (!StillOwnsResourcePlayer(source, player)) return ScenePlayerOrdinaryAttackError.SourceLeaseInvalid;
            if (resources is null || !resources.Accepted) return ScenePlayerOrdinaryAttackError.ResourceRejected;
            var resolvedAttacker = profile.Attacker;
            var resolvedCache = profile.SourceCache;
            if (resources.Attacker is not null || resources.SourceCache is not null)
            {
                // Durability reaching zero recalculates the offensive cache
                // before native ResolveDamage. The explicit receipt retains
                // the selected action/range/interval captured before mutation.
                if (resources.Attacker is null || resources.SourceCache is null || resources.Profile is null
                    || !PlayerOffensiveCacheSnapshot.TryCreate(resources.Profile, out var committedCache)
                    || committedCache != resources.SourceCache)
                    return ScenePlayerOrdinaryAttackError.ResourceRejected;
                try
                {
                    ValidatePlayerOrdinaryProfile(profile with
                    { Attacker = resources.Attacker, SourceCache = resources.SourceCache });
                }
                catch (ArgumentException) { return ScenePlayerOrdinaryAttackError.ResourceRejected; }
                resolvedAttacker = resources.Attacker;
                resolvedCache = resources.SourceCache;
            }
            if (resources.Profile is { } committedProfile)
            {
                // The same durability transaction can deactivate MaxHP
                // contributions. Its committed health must accompany caches;
                // comparing against the old shared HP after SQLite commit
                // would leave the transaction applied but the actor stale.
                ApplyPlayerResourceProfile(player, committedProfile);
            }
            if (player.Actor.OffensiveCache != resolvedCache || player.Actor.Level != resolvedAttacker.Level)
                return ScenePlayerOrdinaryAttackError.SourceProfileChanged;
            UpdateActors();
            if (!actors.TryGetValue(target.Actor.ActorId, out var currentTarget) || !ReferenceEquals(currentTarget, entry))
                return ScenePlayerOrdinaryAttackError.TargetProfileChanged;
            if (!player.Actor.IsAlive) return ScenePlayerOrdinaryAttackError.SourceDead;
            if (!entry.Actor.IsAlive) return null;
            if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, entry.Actor.Position)
                > (double)profile.MaximumRange * profile.MaximumRange) return ScenePlayerOrdinaryAttackError.OutOfRange;
            if (elapsed < player.NativeFloatUntil
                || !player.CombatControls.TryGet(CandidateEffectControl.NoAttack, out noAttack) || noAttack > 0)
                return ScenePlayerOrdinaryAttackError.SourceControlled;
            if (preparedTrigger is null) ExecutePlayerFuryAttack(source, Guid.NewGuid());
            else if (preparedTrigger.Scene != this || preparedTrigger.Source != source
                || preparedTrigger.OperationId != executingMapReservation || !preparedTrigger.Installed)
                throw new InvalidDataException("Map ordinary trigger is not the original retained scene action.");
            if (!player.Actor.IsAlive) return ScenePlayerOrdinaryAttackError.SourceDead;
            // Native PrepareDamage can kill the target via AttackTrigger.
            // That is an accepted effect-only action: no base plan or wear.
            if (!entry.Actor.IsAlive) return null;
            if (attackResources is not null)
            {
                resources = RunPlayerResourceCommit(source, player, attackResources, combatResource: true);
                if (!StillOwnsResourcePlayer(source, player)) return ScenePlayerOrdinaryAttackError.SourceLeaseInvalid;
                if (!resources.Accepted || resources.Profile is null || resources.Attacker is null
                    || resources.SourceCache is null || !PlayerOffensiveCacheSnapshot.TryCreate(resources.Profile, out var committedCache)
                    || committedCache != resources.SourceCache)
                    return ScenePlayerOrdinaryAttackError.ResourceRejected;
                resolvedAttacker = resources.Attacker;
                resolvedCache = resources.SourceCache;
                ValidatePlayerOrdinaryProfile(profile with { Attacker = resolvedAttacker, SourceCache = resolvedCache });
                ApplyPlayerResourceProfile(player, resources.Profile);
                UpdateActors();
                if (!player.Actor.IsAlive) return ScenePlayerOrdinaryAttackError.SourceDead;
                if (!actors.TryGetValue(target.Actor.ActorId, out currentTarget) || !ReferenceEquals(currentTarget, entry))
                    return ScenePlayerOrdinaryAttackError.TargetProfileChanged;
                if (!entry.Actor.IsAlive) return null;
                if (elapsed < player.NativeFloatUntil
                    || !player.CombatControls.TryGet(CandidateEffectControl.NoAttack, out noAttack) || noAttack > 0)
                    return ScenePlayerOrdinaryAttackError.SourceControlled;
                if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, entry.Actor.Position)
                    > (double)profile.MaximumRange * profile.MaximumRange) return ScenePlayerOrdinaryAttackError.OutOfRange;
            }
            // Resource/profile and prepared trigger installation may rebuild
            // the factory. Consume its complete frame at this same Map phase,
            // retaining both validity checks and the original participants.
            RefreshPlayerAttributeSnapshot(player);
            var result = CombatDamageCalculator.Resolve(new PlayerMeleeDamageRequest(resolvedAttacker, targetAttributes,
                CandidatePlayerMeleeBranch.NormalPlayerToOrdinaryBiologyEmptyCombatEffects,
                CandidatePlayerMeleeParameters.V15Defaults,
                new(player.Actor.Attributes!, new(SkillElement: 0,
                    TargetCategory: entry.Placement?.CombatClassification?.Category,
                    TargetAttribute: entry.Placement?.AgainstTargetAttribute), epochUtc + elapsed),
                new(entry.AttributeFactory!.ReadSnapshot(epochUtc + elapsed), new(SkillElement: 0,
                    AttackerCategory: "hostile-player"), epochUtc + elapsed)), combatRandom);
            var delays = result.Outcome == CandidateOrdinaryMeleeOutcome.Miss
                ? new[] { profile.Action.Slices[0].Deadline }
                : profile.Action.Slices.Select(cut => cut.Deadline).ToArray();
            var damages = CombatDamageCalculator.Split(result.ResolvedDamage, delays.Length);
            plan = new(source, entry.Actor.ActorId, entry.Incarnation,
                player.Actor.OffensiveCacheRevision, elapsed,
                Array.AsReadOnly(delays.Select(delay => elapsed + delay).ToArray()),
                profile.Action.Timeline.ActionId, result, Array.AsReadOnly(damages));
            playerOrdinaryAttacks[source] = new(plan);
            RecordPlayerOrdinaryEvent(plan, SceneOrdinaryCombatEventKind.Started,
                result.ResolvedDamage, -1, null);
            return null;
        }
    }

    public bool CancelPlayerOrdinaryAttack(ScenePlayerLease source)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            return playerOrdinaryAttacks.Remove(source);
        }
    }

    // The host's scene timer drives this once per dispatch, never a connection
    // observer or catch-up loop. A late tick commits at most one cut per player.
    public int DispatchPlayerOrdinaryCombat()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            PrunePlayerOrdinaryAttacks();
            var count = 0;
            foreach (var (source, pending) in playerOrdinaryAttacks.OrderBy(pair => pair.Key.ActorId).ToArray())
            {
                var plan = pending.Plan;
                if (PlayerResourcesPending(source) || actors.TryGetValue(plan.TargetActorId, out var reservedTarget)
                    && ActorClockReserved(reservedTarget)) continue;
                if (elapsed < plan.Deadlines[pending.NextSlice]) continue;
                var target = actors[plan.TargetActorId];
                if (DamageTransferParticipantsBlocked(target)) continue;
                var amount = checked((uint)plan.Damages[pending.NextSlice]);
                CandidateEffectBatchProposal? shieldProposal = null;
                var prepared = PrepareCombatDamage(target, amount, ref shieldProposal, new(new(source.ActorId, source.Token)));
                var after = prepared.CurrentHp;
                if (!TryReserveRewardDeaths([(target.Actor.ActorId, after, source.ActorId)], out var rewardReservation)) continue;
                using var rewardScope = rewardReservation;
                SceneHealthChange? health = null;
                if (!TryCommitPreparedDamage(shieldProposal, () => health = CommitHealth(target, after, target.Actor.MaxHp, source.ActorId,
                    resolvedIncomingDamage: prepared.PreparedDamage, healthResolution: prepared.Resolution),
                    rewardHealth: [(target.Actor.ActorId, after, source.ActorId)])) continue;
                if (health!.ActualDamage > 0 && target.Actor.IsAlive && target.Ai is not null)
                {
                    var identity = new SceneOrdinaryAiTargetIdentity(source.ActorId, source.Token);
                    AddCombatThreat(target, identity, health.ActualDamage);
                }
                RecordPlayerOrdinaryEvent(plan, SceneOrdinaryCombatEventKind.CutCommitted,
                    plan.Damages[pending.NextSlice], pending.NextSlice, health);
                pending.NextSlice++;
                count++;
                if (pending.NextSlice == plan.Deadlines.Count || !target.Actor.IsAlive)
                    playerOrdinaryAttacks.Remove(source);
            }
            UpdateActors();
            return count;
        }
    }

    public IReadOnlyList<ScenePlayerOrdinaryCombatEvent> ReadPlayerOrdinaryCombatEvents(long afterSequence)
    {
        if (afterSequence < 0) throw new ArgumentOutOfRangeException(nameof(afterSequence));
        lock (gate)
        {
            RequireNoHealthTransaction();
            return Array.AsReadOnly(playerOrdinaryEvents.Where(item => item.Sequence > afterSequence).ToArray());
        }
    }

    public long LastPlayerOrdinaryCombatSequence
    {
        get { lock (gate) { return playerOrdinarySequence; } }
    }

    // Terminal death records retain the exact incarnation after registry
    // removal. Actor IDs never recycle; this permits the final committed cut
    // to be transported while refusing a different target capability.
    public bool OwnsPlayerOrdinaryCombatTarget(ScenePlayerOrdinaryCombatEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);
        lock (gate)
        {
            RequireNoHealthTransaction();
            return actors.TryGetValue(item.TargetActorId, out var target)
                ? target.Actor.Kind == SceneActorKind.Biology && target.Incarnation == item.TargetIncarnation
                : retiredBiology.ContainsKey(item.TargetActorId)
                    && biologyDeaths.TryGetValue(item.TargetActorId, out var death)
                    && death.Incarnation == item.TargetIncarnation;
        }
    }

    private void PrunePlayerOrdinaryAttacks()
    {
        foreach (var source in playerOrdinaryDeadlines.Keys.Where(source => !TryPlayer(source, out _)).ToArray())
            playerOrdinaryDeadlines.Remove(source);
        foreach (var (source, pending) in playerOrdinaryAttacks.ToArray())
        {
            var plan = pending.Plan;
            if (!TryPlayer(source, out var player) || !player.Actor.IsAlive
                || !EvaluateCombatQualification(player.CombatAuthority?.EffectsQualified)
                || player.Actor.OffensiveCacheRevision != plan.SourceOffensiveCacheRevision
                || !actors.TryGetValue(plan.TargetActorId, out var target)
                || target.Incarnation != plan.TargetIncarnation || !target.Actor.IsAlive
                || !target.Actor.IsOffensiveTarget || target.IsMovingInvulnerable)
                playerOrdinaryAttacks.Remove(source);
        }
    }

    private void RecordPlayerOrdinaryEvent(ScenePlayerOrdinaryAttackPlan plan,
        SceneOrdinaryCombatEventKind kind, int amount, int slice, SceneHealthChange? health)
    {
        if (kind == SceneOrdinaryCombatEventKind.Started) RecordStartedPlayerActivity(plan.Source);
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && slice == 0)
            QueueAttackMacros(new(plan.Source.ActorId, plan.Source.Token), new(plan.TargetActorId, plan.TargetIncarnation),
                plan.Result.ResolvedDamage, plan.Result.Outcome, health);
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && plan.Result.Outcome == CandidateOrdinaryMeleeOutcome.Critical
            && (health?.ResolvedIncomingDamage ?? health?.ActualDamage ?? 0) > 0)
            QueueEquipmentCritical(new(plan.Source.ActorId, plan.Source.Token), new(plan.TargetActorId, plan.TargetIncarnation));
        playerOrdinaryEvents.Enqueue(new(++playerOrdinarySequence, elapsed, kind, plan.Source,
            plan.TargetActorId, plan.TargetIncarnation, plan.ActionId, plan.Result.Outcome,
            checked((int)(health?.ResolvedIncomingDamage ?? (uint)amount)), slice, health));
        while (playerOrdinaryEvents.Count > CombatJournalLimit) playerOrdinaryEvents.Dequeue();
    }

    private static void ValidatePlayerOrdinaryProfile(ScenePlayerOrdinaryAttackProfile profile)
    {
        if (profile.Attacker is null || profile.Action is null || profile.SourceCache is null
            || string.IsNullOrWhiteSpace(profile.Provenance)
            || profile.AttackSpeedTenths is < 5 or > short.MaxValue
            || !float.IsFinite(profile.MaximumRange) || profile.MaximumRange < 0
            || profile.Action.Timeline.ActionId is <= 0 or > short.MaxValue
            || profile.Action.Slices.Count == 0 || profile.Action.Slices.Any(cut => cut.Deadline < TimeSpan.Zero)
            || profile.Action.Slices.Zip(profile.Action.Slices.Skip(1)).Any(pair => pair.First.Deadline > pair.Second.Deadline))
            throw new ArgumentException("Current qualified player attack inputs and ordered hit keys are required.", nameof(profile));
        var attacker = profile.Attacker;
        if (attacker.Level is < 1 or > 100 || attacker.EquipmentWave != 0
            || attacker.FinalMeleeDamage is < 0 or > 99999999 || attacker.FinalCritical is < 0 or > 99999
            || attacker.FinalCriticalDamagePercent is < 0 or > 300
            || attacker.FinalHitRatePercent is < -50 or > CandidateHitRatePolicy.MaximumFinalHitRate)
            throw new ArgumentException("The player calculator must be qualified before its resource transaction.", nameof(profile));
    }

    private static void ValidatePlayerOrdinaryTarget(CandidatePlayerMeleeTarget target)
    {
        if (target.Level is < 1 or > 100 || target.ValidLevel is < 1 or > 100
            || target.FinalDefence is < 0 or > 99999 || target.FinalDodge is < 0 or > 99999)
            throw new ArgumentException("Explicit supported biology defence, dodge and levels are required before resource commit.", nameof(target));
    }
}
