namespace Impact.Server.Domain;

// An instance-owned capability. It is never constructed from a client packet.
// Fresh Entry.Incarnation prevents a future replacement actor inheriting a plan.
public sealed class SceneOrdinaryAttackPlan
{
    internal SceneOrdinaryAttackPlan(uint attackerId, Guid incarnation, ScenePlayerLease target,
        long targetCombatCacheRevision, TimeSpan startedAt, IReadOnlyList<TimeSpan> deadlines)
    {
        AttackerId = attackerId;
        Incarnation = incarnation;
        Target = target;
        TargetCombatCacheRevision = targetCombatCacheRevision;
        StartedAt = startedAt;
        Deadlines = deadlines;
    }

    public uint AttackerId { get; }
    public Guid Incarnation { get; }
    public ScenePlayerLease Target { get; }
    public long TargetCombatCacheRevision { get; internal set; }
    public TimeSpan StartedAt { get; }
    public IReadOnlyList<TimeSpan> Deadlines { get; }
}

public enum SceneOrdinaryAttackError
{
    UnknownAttacker, AttackerIneligible, TargetLeaseInvalid, TargetDead,
    AttackAlreadyPending, PlanExpired, SliceInvalid, SliceOutOfOrder, SliceNotDue, ParticipantReserved
}

public sealed partial class SharedSceneInstance
{
    private sealed class PendingOrdinaryAttack(SceneOrdinaryAttackPlan plan)
    {
        public SceneOrdinaryAttackPlan Plan { get; } = plan;
        public int NextSlice { get; set; }
        public CandidateEffectBatchProposal? ShieldProposal { get; set; }
        public uint? ShieldDamage { get; set; }
        public HealthAmount? ShieldHealth { get; set; }
    }

    // The caller supplies server-qualified model cuts, not a fabricated fallback
    // hit. Reserving a plan never schedules an automatic attack or writes HP.
    public SceneOrdinaryAttackError? TryBeginOrdinaryAttack(uint attackerId, ScenePlayerLease target,
        IReadOnlyList<TimeSpan> hitDelays, out SceneOrdinaryAttackPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(hitDelays);
        var delays = hitDelays.ToArray();
        if (delays.Length == 0 || delays.Any(value => value < TimeSpan.Zero)
            || delays.Zip(delays.Skip(1)).Any(pair => pair.First > pair.Second))
            throw new ArgumentException("At least one nonnegative, ordered server hit delay is required.", nameof(hitDelays));
        lock (gate)
        {
            RequireNoHealthTransaction();
            plan = null;
            UpdateActors();
            if (!actors.TryGetValue(attackerId, out var attacker) || attacker.Actor.Kind != SceneActorKind.Biology)
                return SceneOrdinaryAttackError.UnknownAttacker;
            if (!TryPlayer(target, out var player)) return SceneOrdinaryAttackError.TargetLeaseInvalid;
            if (!player.Actor.IsAlive) return SceneOrdinaryAttackError.TargetDead;
            if (DamageTransferParticipantsBlocked(player)) return SceneOrdinaryAttackError.ParticipantReserved;
            if (!CanContinueOrdinaryAttack(attacker, target)) return SceneOrdinaryAttackError.AttackerIneligible;
            if (attacker.PendingAttack is not null) return SceneOrdinaryAttackError.AttackAlreadyPending;
            var deadlines = Array.AsReadOnly(delays.Select(delay => elapsed + delay).ToArray());
            plan = new(attackerId, attacker.Incarnation, target, player.Actor.CombatCacheRevision, elapsed, deadlines);
            attacker.PendingAttack = new(plan);
            return null;
        }
    }

    // Exactly one in-process commit per ordered cut. The owned authority may
    // accept HP into its memory checkpoint queue or synchronously persist it;
    // no transport/reentrant scene calls. A failed acceptance leaves the cut available for retry. The
    // callback must validate/construct its result before committing, then return
    // that matching result without throwing. Commit-then-throw is unsupported.
    public SceneOrdinaryAttackError? TryCommitOrdinaryAttackSlice<T>(SceneOrdinaryAttackPlan plan,
        int sliceIndex, uint serverCalculatedDamage,
        Func<long, uint, uint, uint, ScenePersistedHealth<T>> persist,
        out SceneHealthCommit<T>? commit)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(persist);
        lock (gate)
        {
            RequireNoHealthTransaction();
            commit = null;
            UpdateActors();
            if (!actors.TryGetValue(plan.AttackerId, out var attacker)
                || attacker.Incarnation != plan.Incarnation
                || attacker.PendingAttack is not { } pending || !ReferenceEquals(pending.Plan, plan))
                return SceneOrdinaryAttackError.PlanExpired;
            if (sliceIndex < 0 || sliceIndex >= plan.Deadlines.Count) return SceneOrdinaryAttackError.SliceInvalid;
            if (sliceIndex != pending.NextSlice) return SceneOrdinaryAttackError.SliceOutOfOrder;
            if (elapsed < plan.Deadlines[sliceIndex]) return SceneOrdinaryAttackError.SliceNotDue;
            if (!TryPlayer(plan.Target, out var player)) return SceneOrdinaryAttackError.TargetLeaseInvalid;
            if (!player.Actor.IsAlive) return SceneOrdinaryAttackError.TargetDead;
            var before = player.Actor;
            if (pending.ShieldProposal is { CanCommit: false }) return SceneOrdinaryAttackError.PlanExpired;
            if (pending.ShieldDamage is null)
            {
                var shieldProposal = pending.ShieldProposal;
                var prepared = PrepareCombatDamage(player, serverCalculatedDamage, ref shieldProposal, new(new(plan.AttackerId, plan.Incarnation)));
                pending.ShieldHealth = prepared; pending.ShieldDamage = prepared.PreparedDamage ?? 0;
                pending.ShieldProposal = shieldProposal;
            }
            var hp = pending.ShieldHealth!.Value.CurrentHp;
            ScenePersistedHealth<T>? persisted = null;
            SceneHealthChange? change = null;
            void PreparePersisted()
            {
                healthTransactionInProgress = true;
                try { persisted = persist(player.CharacterId!.Value, before.CurrentHp, before.MaxHp, hp); }
                finally { healthTransactionInProgress = false; }
                if (persisted is null || persisted.CurrentHp != hp || persisted.MaxHp != before.MaxHp)
                    throw new InvalidDataException("Attack persistence must commit the requested HP with the same MaxHp.");
            }
            bool committed = TryCommitPreparedDamage(pending.ShieldProposal, () =>
            {
                if (persisted is null) PreparePersisted();
                change = CommitHealth(player, persisted!.CurrentHp, persisted.MaxHp, plan.AttackerId,
                    resolvedIncomingDamage: pending.ShieldDamage, healthResolution: pending.ShieldHealth?.Resolution);
            }, [(player.Actor.ActorId, hp, plan.AttackerId)], beforeJointHealth: PreparePersisted);
            if (!committed) return SceneOrdinaryAttackError.PlanExpired;
            // The controlled store validates these values before SQLite commits.
            if (persisted is null || persisted.CurrentHp != hp || persisted.MaxHp != before.MaxHp)
                throw new InvalidDataException("Attack persistence must commit the requested HP with the same MaxHp.");
            ApplyCommittedProfile(player, persisted.CommittedProfile, persisted.CurrentHp, persisted.MaxHp);
            pending.ShieldProposal = null; pending.ShieldDamage = null; pending.ShieldHealth = null;
            pending.NextSlice++;
            if (pending.NextSlice == plan.Deadlines.Count) attacker.PendingAttack = null;
            UpdateActors();
            commit = new(persisted.Result, change ?? throw new InvalidDataException("Committed attack has no scene HP change."));
            return null;
        }
    }

    public bool CancelOrdinaryAttack(SceneOrdinaryAttackPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!actors.TryGetValue(plan.AttackerId, out var attacker)
                || attacker.Incarnation != plan.Incarnation
                || attacker.PendingAttack is not { } pending || !ReferenceEquals(pending.Plan, plan)) return false;
            attacker.PendingAttack = null;
            return true;
        }
    }

    private bool CanContinueOrdinaryAttack(Entry attacker, ScenePlayerLease target) =>
        attacker.Actor.Kind == SceneActorKind.Biology && attacker.Actor.IsAlive && elapsed >= attacker.NativeFloatUntil
        && attacker.Ai is { State.Phase: SceneOrdinaryAiPhase.CombatAwaitExecution } ai
        && !ai.IsKeepingDistance && !ai.Profile.CandidateFlags.NoAttack && !ai.Profile.CandidateFlags.NoMeleeAttack
        && ai.State.TargetIdentity == new SceneOrdinaryAiTargetIdentity(target.ActorId, target.Token)
        && TryPlayer(target, out var player) && player.Actor.IsAlive;

    private void InvalidateOrdinaryAttack(Entry attacker)
    {
        if (attacker.PendingAttack is { } pending
            && (!CanContinueOrdinaryAttack(attacker, pending.Plan.Target)
                || !TryPlayer(pending.Plan.Target, out var player)
                || player.Actor.CombatCacheRevision != pending.Plan.TargetCombatCacheRevision))
            attacker.PendingAttack = null;
    }
}
