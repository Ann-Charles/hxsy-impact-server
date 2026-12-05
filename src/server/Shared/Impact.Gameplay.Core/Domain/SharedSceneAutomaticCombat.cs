
namespace Impact.Server.Domain;

public enum SceneOrdinaryCombatEventKind { Started, CutCommitted, Preparing, Cancelled, ResourcesCommitted, Completed }
public sealed record SceneOrdinaryCombatEvent(long Sequence, TimeSpan At,
    SceneOrdinaryCombatEventKind Kind, uint AttackerId, Guid AttackerIncarnation,
    ScenePlayerLease Target, int ActionId, CandidateOrdinaryMeleeOutcome Outcome,
    int PresentationAmount, int SliceIndex, SceneHealthChange? HealthChange)
{
    public bool TargetIsBiology { get; init; }
}
public sealed record SceneCombatFault(uint AttackerId, uint TargetId, string Reason, bool Retryable);
public sealed record SceneCombatDispatchResult(int Started, int CommittedCuts,
    IReadOnlyList<SceneCombatFault> Faults);

public sealed partial class SharedSceneInstance
{
    private const int CombatJournalLimit = 2048;
    private readonly Queue<SceneOrdinaryCombatEvent> combatEvents = new();
    private readonly ICandidateOrdinaryMeleeRandom combatRandom;
    private long combatSequence;
    private TimeSpan nextCombatDispatch;

    private sealed class SystemCombatRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int exclusiveUpperBound) => Random.Shared.Next(exclusiveUpperBound);
    }

    private sealed class AutomaticOrdinaryAttack(SceneOrdinaryAttackPlan plan, int actionId,
        CandidateOrdinaryMeleeOutcome outcome, int[] damages)
    {
        public SceneOrdinaryAttackPlan Plan { get; } = plan;
        public int ActionId { get; } = actionId;
        public CandidateOrdinaryMeleeOutcome Outcome { get; } = outcome;
        public int[] Damages { get; } = damages;
        public int NextSlice { get; set; }
    }

    // Called by the instance-owned host timer. Snapshot/AOI/connection counts
    // never drive damage. Even late dispatch runs at most one cut per actor.
    public SceneCombatDispatchResult DispatchOrdinaryCombat()
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            UpdateActors();
            if (elapsed < nextCombatDispatch) return new(0, 0, []);
            var dispatchPolicy = runtimePolicy?.Invoke() ?? policy;
            nextCombatDispatch = elapsed + TimeSpan.FromMilliseconds(dispatchPolicy.AutomaticCombatTickMilliseconds);
            var started = 0;
            var committed = 0;
            var faults = new List<SceneCombatFault>();
            foreach (var stale in scriptedNpcMelee.Keys.Where(id => !actors.Values.Any(entry => entry.Incarnation == id && entry.Actor.IsAlive
                && scriptedNpcMelee.TryGetValue(id, out var pending) && actors.TryGetValue(pending.Target.ActorId, out var target)
                && target.Actor.IsAlive && target.Incarnation == pending.Target.Incarnation
                && entry.Ai?.State.TargetIdentity == new SceneOrdinaryAiTargetIdentity(pending.Target.ActorId, pending.Target.Incarnation))).ToArray())
                scriptedNpcMelee.Remove(stale);
            foreach (var attacker in actors.Values.Where(e => e.Actor.Kind == SceneActorKind.Biology)
                         .OrderBy(e => e.Actor.ActorId).ToArray())
            {
                if (ActorClockReserved(attacker) || attacker.Ai?.State.TargetIdentity is { } reservedTarget
                    && actors.TryGetValue(reservedTarget.ActorId, out var reservedPlayer) && ActorClockReserved(reservedPlayer)) continue;
                if (attacker.MonsterSkill is not null) continue;
                if (attacker.AutomaticAttack is { } stale
                    && (attacker.PendingAttack is null || !ReferenceEquals(attacker.PendingAttack.Plan, stale.Plan)))
                    attacker.AutomaticAttack = null;
                if (attacker.Placement?.AutomaticCombatProfile is not { } profile
                    || attacker.Ai?.State.TargetIdentity is not { } identity) continue;
                var lease = new ScenePlayerLease(identity.ActorId, identity.LeaseToken);
                if (actors.TryGetValue(identity.ActorId, out var biology)
                    && biology.Actor.Kind == SceneActorKind.Biology && biology.Incarnation == identity.LeaseToken)
                {
                    try { committed += DispatchScriptedNpcMelee(attacker, biology, profile); }
                    catch (IOException) { } // Keep the captured roll/cut under backpressure.
                    catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
                    { faults.Add(new(attacker.Actor.ActorId, biology.Actor.ActorId, error.Message, false)); scriptedNpcMelee.Remove(attacker.Incarnation); }
                    continue;
                }
                if (!CanContinueOrdinaryAttack(attacker, lease)
                    || !TryPlayer(lease, out var target)
                    || target.CombatAuthority is null || target.CombatAuthorityFaulted
                    || !EvaluateCombatQualification(target.CombatAuthority.EffectsQualified)
                    || !ScenePlayerCombatAuthority.Qualifies(target.Actor.Attributes?.Defensive)) continue;
                if (attacker.AutomaticAttack is null)
                {
                    try
                    {
                        if (attacker.PendingAttack is not null || elapsed < attacker.NextAutomaticAttackAt) continue;
                        var action = SelectAutomaticAction(profile);
                        EnsureBiologyAttributeFactory(attacker, new(attacker.Actor.ActorId, attacker.Incarnation));
                        if (!BiologyCombatEffectsQualified(attacker))
                            throw new InvalidDataException("biology-melee-source-effect-sources-unqualified");
                        var attackFrame = attacker.AttributeFactory!.ReadSnapshot(epochUtc + elapsed);
                        var interval = profile.Timing(attackFrame);
                        action = CandidateOrdinaryAttackTiming.CreateSlices(interval, action.Timeline, TimeSpan.Zero, action.Quantization);
                        var offense = attackFrame.Core?.Biology;
                        var attackInputs = offense is null ? profile.Attacker : profile.Attacker with
                        { FinalAttack = offense.Attack, FinalCritical = offense.Critical,
                            FinalCriticalDamagePercent = offense.CriticalDamage, FinalHitRatePercent = offense.HitRate };
                        var resolved = CombatDamageCalculator.Resolve(new BiologyMeleeDamageRequest(attackInputs,
                            target.Actor.Attributes!.Defensive!.ToCandidateTarget(serverValidatedValidLevel: 1),
                            new(CandidateOrdinaryMeleeBranch.OrdinaryMobToPlayerEmptyCombatEffects,
                                CandidateOrdinaryMeleeTargetState.NormalNonAwakenedNonImmune),
                            CandidateOrdinaryMeleeParameters.V15Defaults,
                            new(target.Actor.Attributes!, new(SkillElement: 0,
                                AttackerCategory: attacker.Placement?.CombatClassification?.Category), epochUtc + elapsed),
                            new(attacker.AttributeFactory!.ReadSnapshot(epochUtc + elapsed), new(SkillElement: 0,
                                TargetCategory: "hostile-player", TargetAttribute: 0, WeaponType: 0), epochUtc + elapsed)), combatRandom);
                        // V15 miss sends only its first delay-cut notification. The
                        // hit total is divided evenly with the remainder on last cut.
                        var delays = resolved.Outcome == CandidateOrdinaryMeleeOutcome.Miss
                            ? new[] { action.Slices[0].Deadline } : action.Slices.Select(s => s.Deadline).ToArray();
                        if (TryBeginOrdinaryAttack(attacker.Actor.ActorId, lease, delays, out var plan) is not null) continue;
                        var damages = CombatDamageCalculator.Split(resolved.ResolvedDamage, delays.Length);
                        attacker.AutomaticAttack = new(plan!, action.Timeline.ActionId, resolved.Outcome, damages);
                        attacker.NextAutomaticAttackAt = elapsed + interval.Interval;
                        RecordCombatEvent(attacker, lease, SceneOrdinaryCombatEventKind.Started,
                            action.Timeline.ActionId, resolved.Outcome, resolved.ResolvedDamage, -1, null);
                        started++;
                    }
                    catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
                    {
                        faults.Add(new(attacker.Actor.ActorId, lease.ActorId, error.Message, false));
                        continue;
                    }
                }
                var attack = attacker.AutomaticAttack;
                if (attack is null || elapsed < attack.Plan.Deadlines[attack.NextSlice]) continue;
                if (DamageTransferParticipantsBlocked(target)) continue;
                try
                {
                    var index = attack.NextSlice;
                    var cutDamage = attack.Damages[index];
                    cutDamage = CombatDamageCalculator.Resolve(new ReceivedMeleeDamageRequest(cutDamage,
                        new(0, 0, 0), CandidateFuryIncomingBranch.OrdinaryMobMeleeToNormalPlayerKnownFuryOnly,
                        new(target.Actor.Attributes!, new(SkillElement: 0,
                            AttackerCategory: attacker.Placement?.CombatClassification?.Category), epochUtc + elapsed)), combatRandom).CommittedDamage;
                    var error = TryCommitOrdinaryAttackSlice(attack.Plan, index,
                        checked((uint)cutDamage),
                        (id, before, max, after) => target.CombatAuthority.PersistForActor(id, target.Actor, after), out var receipt);
                    if (error is not null)
                    {
                        if (error == SceneOrdinaryAttackError.ParticipantReserved) continue;
                        CancelOrdinaryAttack(attack.Plan);
                        attacker.AutomaticAttack = null;
                        continue;
                    }
                    RecordCombatEvent(attacker, attack.Plan.Target, SceneOrdinaryCombatEventKind.CutCommitted,
                        attack.ActionId, attack.Outcome, target.Actor.GmGodMode ? 0 : cutDamage, index, receipt!.Change);
                    attack.NextSlice++;
                    committed++;
                    if (attack.NextSlice == attack.Damages.Length) attacker.AutomaticAttack = null;
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsBusy(error))
                {
                    // BEGIN/UPDATE/COMMIT busy or locked never returns a committed
                    // receipt. Keep the same roll and cut for a later dispatch.
                    faults.Add(new(attacker.Actor.ActorId, lease.ActorId, $"storage {error.Message}", true));
                }
                catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException or ArgumentException)
                {
                    // Controlled persistence rejected the transaction. Quarantine
                    // this lease; do not reroll or blindly retry an unknown state.
                    CancelOrdinaryAttack(attack.Plan);
                    attacker.AutomaticAttack = null;
                    target.CombatAuthorityFaulted = true;
                    faults.Add(new(attacker.Actor.ActorId, lease.ActorId, error.GetType().Name, false));
                }
            }
            return new(started, committed, faults.AsReadOnly());
        }
    }

    private CandidateOrdinaryAttackSlices SelectAutomaticAction(SceneAutomaticOrdinaryAttackProfile profile)
    {
        if (profile.Actions.Count == 1) return profile.Actions[0];
        var draw = combatRandom.Next(4);
        if (draw is < 0 or >= 4) throw new InvalidOperationException("Invalid server action draw.");
        var actionId = draw == 2 ? 1120 : 1020;
        return profile.Actions.Single(action => action.Timeline.ActionId == actionId);
    }

    private void RecordCombatEvent(Entry attacker, ScenePlayerLease target, SceneOrdinaryCombatEventKind kind,
        int actionId, CandidateOrdinaryMeleeOutcome outcome, int amount, int slice, SceneHealthChange? health)
    {
        if (kind == SceneOrdinaryCombatEventKind.CutCommitted && outcome == CandidateOrdinaryMeleeOutcome.Critical
            && (health?.ResolvedIncomingDamage ?? health?.ActualDamage ?? 0) > 0)
            QueueEquipmentCritical(new(attacker.Actor.ActorId, attacker.Incarnation), new(target.ActorId, target.Token));
        combatEvents.Enqueue(new(++combatSequence, elapsed, kind, attacker.Actor.ActorId,
            attacker.Incarnation, target, actionId, outcome,
            checked((int)(health?.ResolvedIncomingDamage ?? (uint)amount)), slice, health));
        while (combatEvents.Count > CombatJournalLimit) combatEvents.Dequeue();
    }
}
