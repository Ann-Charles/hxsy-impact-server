using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Pin the target set once, but calculate each victim's total immediately
    // before its first cut. Earlier victims' effects and RNG are visible here.
    private bool TryDispatchOrderedPlayerSkill(PendingPlayerTargetSkill pending, out int committed, out string? reason)
    {
        committed = 0;
        reason = null;
        var source = pending.Plan.Source;
        var adapter = pending.Plan.Profile.OrderedEffects!;
        var plans = pending.ResolvedTargets!.ToArray();
        if (plans.Length == 0) { pending.OrderedRandomReplay = null; return true; }
        if (!TryReadPlayerLineBarrier(pending, out var lineBarrier, out reason)) return false;
        var blocked = plans.Where(plan => actors.TryGetValue(plan.TargetActorId, out var target)
            && target.Incarnation == plan.TargetIncarnation && IsBehindLinearBarrier(lineBarrier, target))
            .Select(plan => plan.TargetActorId).ToHashSet();
        // The target's scene reservation and its effect-runtime reservation
        // are separate capabilities. A periodic/common effect may hold the
        // latter without a mapActorReservation. Wait before RNG when these
        // exact direct participants are known to be busy.
        if (plans.Where(plan => !blocked.Contains(plan.TargetActorId)).Select(plan => new CombatEffectEntity(plan.TargetActorId, plan.TargetIncarnation))
            .Append(new(source.ActorId, source.Token)).Any(adapter.Runtime.IsOwnerReserved))
        { reason = "effect-participant-reservation-deferred"; return false; }
        if (plans.Any(plan => !blocked.Contains(plan.TargetActorId)
            && actors.TryGetValue(plan.TargetActorId, out var target) && DamageTransferParticipantsBlocked(target)))
        { reason = "effect-participant-reservation-deferred"; return false; }
        using var randomReplay = adapter.Runtime.ReplayRandom(pending.OrderedRandomReplay ??= new());
        var movementTarget = plans.Any(p => p.TargetActorId == pending.Plan.TargetActorId)
            ? pending.Plan.TargetActorId : plans[0].TargetActorId;
        var cuts = new List<(ScenePlayerTargetSkillPlan Plan, Entry Target, int Damage, uint Hp, CandidateEffectHealthResolution? Resolution)>();
        CandidateEffectBatchProposal proposal;
        try
        {
            healthTransactionInProgress = true;
            try
            {
                var execution = adapter.Runtime.BeginExecution(elapsed, PreviewCombatAttributes);
                for (var i = 0; i < plans.Length; i++)
                {
                    var plan = plans[i];
                    if (blocked.Contains(plan.TargetActorId)) continue;
                    pending.OrderedRandomReplay!.SelectRecipient(new(plan.TargetActorId, plan.TargetIncarnation));
                    if (pending.NextSlice >= plan.DamageSlices.Count
                        || !actors.TryGetValue(plan.TargetActorId, out var target)
                        || target.Incarnation != plan.TargetIncarnation || !target.Actor.IsAlive
                        || target.IsMovingInvulnerable) continue;
                    if (plan.Result is null)
                    {
                        var inputs = adapter.ResolveDamage(new(source, actors[source.ActorId].Actor,
                            new(target.Actor, target.Incarnation, target.Placement!), plan.Profile,
                            pending.NextSlice, elapsed), execution);
                        if (inputs is null) { reason = "skill-ordered-damage-inputs-unavailable"; return false; }
                        if (inputs.Attacker.Level != actors[source.ActorId].Actor.Level
                            || inputs.Target.Level != target.Actor.Level)
                        { reason = "skill-ordered-participant-level-mismatch"; return false; }
                        var damage = plan.Profile.Definition.Damage with { ElementModifiers = inputs.Elements,
                            BaseDamageModifiers = inputs.BaseDamageModifiers,
                            BackAttack = CandidateBackAttack.Qualify(plan.Profile.Definition, actors[source.ActorId].Actor.Position,
                                target.Actor.Position, HeadingDirection(target, target.Actor.Position)) };
                        CandidatePlayerSkillElementDamage.Validate(damage.Attribute, inputs.Elements);
                        // Revalidate resolved damage against the complete cast.
                        // Removing its ordered provider invalidates bounded keeping
                        // and separates the hit from its qualified lifetime/targets.
                        ValidatePlayerTargetSkill(plan.Profile with { Attacker = inputs.Attacker,
                            Definition = plan.Profile.Definition with { Damage = damage } }, inputs.Target,
                            resolvedOrderedDamage: true);
                        var frame = execution.ReadPlayerAttributes(new(source.ActorId, source.Token))
                            ?? throw new InvalidDataException("skill-ordered-source-snapshot-unavailable");
                        var result = CombatDamageCalculator.Resolve(new PlayerSkillDamageRequest(inputs.Attacker, inputs.Target, damage,
                            CandidatePlayerTargetSkillBranch.NormalPlayerToOrdinaryBiologyQualifiedElementEffects,
                            CandidatePlayerMeleeParameters.V15Defaults,
                            new(frame, inputs.Conditions ?? new(SkillElement: damage.Attribute,
                                SkillGroup: plan.Profile.Definition.SpellGroup,
                                SkillWeaponMask: plan.Profile.Definition.WeaponMask,
                                TargetCategory: target.Placement?.CombatClassification?.Category,
                                TargetAttribute: target.Placement?.AgainstTargetAttribute), epochUtc + elapsed),
                            new(execution.ReadPlayerAttributes(new(target.Actor.ActorId, target.Incarnation))
                                ?? throw new InvalidDataException("skill-ordered-target-snapshot-unavailable"),
                                new(SkillElement: damage.Attribute, SkillGroup: plan.Profile.Definition.SpellGroup,
                                    AttackerCategory: "hostile-player"), epochUtc + elapsed)), execution);
                        // A newly arrived area recipient can first appear at
                        // a later key. Publish its miss at that key once.
                        var count = result.Outcome == CandidateOrdinaryMeleeOutcome.Miss ? pending.NextSlice + 1 : plan.Profile.HitOffsets.Count;
                        var slices = CombatDamageCalculator.AllocateSkillHits(result.ResolvedDamage, count, plan.Profile.DamageAllocation);
                        plan = plan with { Result = result, DamageSlices = Array.AsReadOnly(slices),
                            Profile = plan.Profile with { Attacker = inputs.Attacker,
                                Definition = plan.Profile.Definition with { Damage = result.Inputs! } } };
                        plans[i] = plan;
                    }
                    var amount = plan.DamageSlices[pending.NextSlice];
                    var incoming = PrepareCombatDamage(target, checked((uint)amount), execution, new(new(source.ActorId, source.Token), plan.Profile.Definition.SkillId));
                    var hp = incoming.CurrentHp;
                    if (plan.Result.Outcome != CandidateOrdinaryMeleeOutcome.Miss && plan.Profile.EffectKeys![pending.NextSlice])
                    {
                        var context = new ScenePlayerSkillEffectContext(plan, pending.NextSlice, elapsed, target.Actor.CurrentHp, hp)
                        { ApplyCasterDisplacement = !pending.Plan.Profile.KeepingArea || plan.TargetActorId == movementTarget };
                        var caster = new CombatEffectEntity(source.ActorId, source.Token);
                        var passiveHits = execution.ReadPlayerAttributes(new(source.ActorId, source.Token))?.Skills.HitEffects
                            ?? throw new InvalidDataException("skill-passive-hit-snapshot-unavailable");
                        var triggers = execution.SpellHitCommands(caster, plan.Profile.Definition.SpellGroup)
                            .Concat(passiveHits.Where(hit => hit.SpellGroup == plan.Profile.Definition.SpellGroup)).ToArray();
                        if (triggers.Length != 0)
                        {
                            var triggered = execution.ApplyBatch(triggers.Select(command => new CandidateCombatEffectApplication(
                                command.EffectId, caster, new(target.Actor.ActorId, target.Incarnation), plan.Profile.Definition.FormulaKey,
                                1, command.DurationTenths) { SpellSource = plan.Profile.Definition,
                                    AttackContext = new(caster, new(target.Actor.ActorId, target.Incarnation),
                                        plan.Result.ResolvedDamage, plan.Result.Outcome, hp)
                                        { CanReceiveDamage = !target.Actor.GmGodMode } }));
                            if (!triggered.Accepted) { reason = triggered.Reason ?? "skill-hit-group-effect-unavailable"; return false; }
                        }
                        var applications = adapter.ResolveApplications(context, execution);
                        if (applications is null) { reason = "skill-ordered-effect-inputs-unavailable"; return false; }
                        var step = execution.ApplyBatch(applications.Select(application => application with
                        {
                            AttackContext = new(caster, new(target.Actor.ActorId, target.Incarnation),
                                plan.Result.ResolvedDamage, plan.Result.Outcome, hp)
                                { CanReceiveDamage = !target.Actor.GmGodMode,
                                    ActualDamage = checked((int)(target.Actor.CurrentHp - hp)) }
                        }));
                        if (!step.Accepted) { reason = step.Reason ?? "skill-ordered-effect-graph-unavailable"; return false; }
                        if (!MatchesPlayerSkillEffectRoots([context], step))
                        { reason = "skill-effect-spell-root-mismatch"; return false; }
                        ApplyPlayerBloodEnergyHits(execution, plan.Profile, caster,
                            new(target.Actor.ActorId, target.Incarnation),
                            new(caster, new(target.Actor.ActorId, target.Incarnation), plan.Result.ResolvedDamage,
                                plan.Result.Outcome, hp) { CanReceiveDamage = !target.Actor.GmGodMode });
                    }
                    cuts.Add((plan, target, checked((int)(incoming.PreparedDamage ?? (uint)amount)), hp, incoming.Resolution));
                }
                proposal = execution.Seal();
            }
            finally { healthTransactionInProgress = false; }
        }
        catch (DamageTransferDeferredException) { reason = "effect-participant-reservation-deferred"; return false; }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
        { reason = "skill-ordered-adapter-error: " + error.Message; return false; }
        if (proposal.Result.Accepted && proposal.IsReservationBlocked)
        { reason = "effect-participant-reservation-deferred"; return false; }
        if (!proposal.Result.Accepted || !proposal.CanCommit)
        { reason = proposal.Result.Reason ?? "skill-effect-proposal-stale"; return false; }
        if (!ValidateCombatEffectControlProposal(proposal, out var controlDiagnostic))
        { reason = "skill-effect-control-owner-state-mismatch: " + controlDiagnostic; return false; }
        IReadOnlyList<CurrentEffectBuffNotification> notifications;
        try
        {
            IReadOnlyList<CurrentEffectBuffNotification>? supplied = null;
            if (pending.Plan.Profile.BuffNotifications is { } buffSource)
            {
                healthTransactionInProgress = true;
                try
                {
                    var bindings = buffSource.Resolve(proposal.Result, elapsed)
                        ?? throw new InvalidDataException("No native buff metadata bindings.");
                    supplied = CombatEffectBuffNotifications.Prepare(proposal.Result, elapsed, bindings);
                }
                finally { healthTransactionInProgress = false; }
            }
            notifications = PrepareCombatBuffPublication(proposal, supplied);
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or OverflowException)
        { reason = "skill-ordered-buff-metadata-unavailable: " + error.GetType().Name; return false; }
        var changes = new List<SceneHealthChange>();
        if (!TryCommitCombatEffects(proposal, () =>
        {
            foreach (var cut in cuts)
            {
                var change = CommitHealth(cut.Target, cut.Hp, cut.Target.Actor.MaxHp, source.ActorId,
                    resolvedIncomingDamage: checked((uint)cut.Damage), healthResolution: cut.Resolution);
                if (change.ActualDamage > 0 && cut.Target.Actor.IsAlive && cut.Target.Ai is not null)
                {
                    var identity = new SceneOrdinaryAiTargetIdentity(source.ActorId, source.Token);
                    AddCombatThreat(cut.Target, identity, change.ActualDamage);
                }
                changes.Add(change);
            }
        }, rewardHealth: cuts.Select(c => (c.Target.Actor.ActorId, c.Hp, (uint?)source.ActorId)).ToArray()))
        { reason = damageTransferAdmissionDeferred ? "effect-participant-reservation-deferred"
            : rewardAdmissionDeferred ? "reward-admission-deferred" : "skill-effect-proposal-stale-at-commit"; return false; }
        RecordLinearBlock(lineBarrier, pending.Plan.Profile.Definition.SkillId, pending.Plan.CastId, pending.NextSlice, blocked);
        pending.ResolvedTargets = Array.AsReadOnly(plans);
        if (pending.Plan.Profile.KeepingArea)
            foreach (var plan in plans) pending.KeepingAreaPlans[new(plan.TargetActorId, plan.TargetIncarnation)] = plan;
        foreach (var owner in proposal.ProposedKnownStates.Keys)
            if (proposal.CommittedKnownStates!.TryGetValue(owner, out var known)
                && actors.TryGetValue(owner.ActorId, out var entry)
                && (entry.Token ?? entry.Incarnation) == owner.Incarnation)
                entry.KnownEnchants = known;
        ApplyCommittedCombatEffectControls(proposal);
        ApplyCommittedCombatBuffs(notifications);
        for (var i = 0; i < cuts.Count; i++)
            RecordPlayerSkillEvent(cuts[i].Plan, SceneOrdinaryCombatEventKind.CutCommitted,
                pending.NextSlice, cuts[i].Damage, changes[i],
                i == 0 && pending.NextSlice == 0 ? pending.WeaponReceipt : null,
                i == 0 ? proposal.Result : null, i == 0 ? notifications : null);
        ScheduleLinkedPlayerSkills(pending, cuts.Select(c => c.Plan).ToArray());
        committed = cuts.Count;
        pending.OrderedRandomReplay = null;
        return true;
    }
}
