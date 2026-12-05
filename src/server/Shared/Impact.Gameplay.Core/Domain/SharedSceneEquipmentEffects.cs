using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record EquipmentHit(CombatEffectEntity Source, CombatEffectEntity Target,
        IReadOnlyList<EquipmentEffectEvent> Outgoing, IReadOnlyList<EquipmentEffectEvent> Incoming,
        bool PhysicalCritical = false)
    {
        public int Damage { get; init; }
        public uint? CommittedTargetHp { get; init; }
        public bool CanReceiveDamage { get; init; } = true;
        public CandidateEffectAttackContext? AttackContext { get; set; }
        public IReadOnlyList<CandidateCombatEffectInstance> ReceivedInstances { get; init; } = [];
        public IReadOnlyList<uint> CriticalPassiveSources { get; init; } = [];
        public bool ReceivedCritical { get; init; }
        public bool OutgoingCritical { get; init; }
        public IReadOnlyList<Guid> AttackConsumedInstances { get; init; } = [];
        public IReadOnlyList<Guid> ReceivedConsumedInstances { get; init; } = [];
    }
    private readonly Dictionary<CombatEffectEntity, CandidateCombatEffectRuntime> equipmentEffectRuntimes = new();
    private readonly Dictionary<(CombatEffectEntity Owner, string Effect), TimeSpan> equipmentEventCooldowns = new();
    private readonly Queue<EquipmentHit> equipmentHits = new();
    private bool processingEquipmentEvents;

    public bool RegisterPlayerEquipmentEffects(ScenePlayerLease lease, CandidateCombatEffectRuntime runtime)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
            if (!TryPlayer(lease, out _) || !TryEnsureCombatEffectOwners(runtime, [owner])
                || !combatEffectOwners.TryGetValue(owner, out var existing) || existing != runtime) return false;
            if (!spellBuffSourceKeys.ContainsKey(owner)) spellBuffSourceKeys.Add(owner, checked(++nextSpellBuffSourceKey));
            ordinarySpellMetadataRuntimes.Add(runtime);
            equipmentEffectRuntimes[owner] = runtime;
            return true;
        }
    }

    private void QueueEquipmentHit(Entry target, uint? attacker, uint previousHp, uint currentHp)
    {
        if (processingEquipmentEvents || previousHp <= currentHp || attacker is not { } id || id == target.Actor.ActorId
            || !actors.TryGetValue(id, out var source)) return;
        var sourceId = new CombatEffectEntity(id, source.Token ?? source.Incarnation);
        var targetId = new CombatEffectEntity(target.Actor.ActorId, target.Token ?? target.Incarnation);
        if (source.Actor.Kind != SceneActorKind.Player && combatEffectOwners.ContainsKey(targetId))
            attackMacroHits.Enqueue((new(sourceId, targetId, checked((int)(previousHp - currentHp)),
                CandidateOrdinaryMeleeOutcome.Hit, currentHp) { CanReceiveDamage = !target.Actor.GmGodMode }, true, false));
        if (equipmentEffectRuntimes.ContainsKey(sourceId) || equipmentEffectRuntimes.ContainsKey(targetId))
            equipmentHits.Enqueue(new(sourceId, targetId, source.AttributeBuildPlan?.EquipmentEvents ?? [],
                target.AttributeBuildPlan?.EquipmentEvents ?? [])
            {
                Damage = checked((int)(previousHp - currentHp)),
                CommittedTargetHp = currentHp, CanReceiveDamage = !target.Actor.GmGodMode,
                ReceivedInstances = combatEffectOwners.TryGetValue(targetId, out var receivedRuntime)
                    ? receivedRuntime.Snapshot(targetId).ToArray() : [],
                AttackConsumedInstances = combatEffectOwners.TryGetValue(sourceId, out var sourceRuntime)
                    ? sourceRuntime.Snapshot(sourceId).Where(i => (i.Definition.Flags & 8) != 0).Select(i => i.InstanceId).ToArray() : [],
                ReceivedConsumedInstances = combatEffectOwners.TryGetValue(targetId, out var targetRuntime)
                    ? targetRuntime.Snapshot(targetId).Where(i => (i.Definition.Flags & 2) != 0).Select(i => i.InstanceId).ToArray() : []
            });
    }

    // Process only committed damaging hits. The current cut/batch retains its
    // captured damage; new procs affect later combat. No DB query or second
    // Buff owner is introduced, and event damage cannot recursively retrigger.
    private void QueueEquipmentCritical(CombatEffectEntity source, CombatEffectEntity target, bool physical = true)
    {
        if (processingEquipmentEvents || source == target
            || !equipmentEffectRuntimes.ContainsKey(target) && !equipmentEffectRuntimes.ContainsKey(source)
            || !TryControlOwner(source, out _) || !TryControlOwner(target, out var victim)) return;
        var triggers = victim!.AttributeBuildPlan?.EquipmentEvents.Where(e => e.RequiresPhysicalCritical).ToArray() ?? [];
        equipmentEffectRuntimes.TryGetValue(target, out var runtime);
        equipmentHits.Enqueue(new(source, target, [], physical ? triggers : [], physical)
        {
            ReceivedCritical = true,
            OutgoingCritical = true,
            ReceivedInstances = runtime?.Snapshot(target).ToArray() ?? [],
            CriticalPassiveSources = runtime?.CapturePassiveAttackSources(target) ?? []
        });
    }

    private void AdvanceEquipmentEvents(ScenePlayerLease? retiringOwner = null)
    {
        if (processingEquipmentEvents || healthTransactionInProgress) return;
        processingEquipmentEvents = true;
        try
        {
            AdvancePassiveEffectSources(retiringOwner);
            AdvanceAttackMacros(retiringOwner);
            var pending = equipmentHits.Count;
            while (pending-- > 0 && equipmentHits.TryDequeue(out var hit))
            {
                if (retiringOwner is { } owner && !MapRetirementIncludes(owner, hit.Source, hit.Target))
                { equipmentHits.Enqueue(hit); continue; }
                if (!TryControlOwner(hit.Source, out var source) || !TryControlOwner(hit.Target, out var target)) continue;
                if (MapActorRetiring(source!) || MapActorRetiring(target!)) continue;
                if (ActorReserved(source!) || ActorReserved(target!)) { equipmentHits.Enqueue(hit); continue; }
                if (hit.OutgoingCritical && equipmentEffectRuntimes.TryGetValue(hit.Source, out var outgoingCriticalRuntime)
                    && TryEnsureCombatEffectOwners(outgoingCriticalRuntime, [hit.Source]))
                {
                    var outgoing = outgoingCriticalRuntime.PrepareOutgoingCritical(hit.Source, elapsed);
                    if (outgoing.Result.Accepted) _ = TryCommitCombatEffectStateCore(outgoing, null, null, false, advanceActors: false);
                    else RejectCombatEffectCommit(outgoing, false, "outgoing-critical-consumption: " + outgoing.Result.Reason, hit.Source);
                }
                if (hit.ReceivedCritical && equipmentEffectRuntimes.TryGetValue(hit.Target, out var criticalRuntime)
                    && TryEnsureCombatEffectOwners(criticalRuntime, [hit.Target]))
                {
                    var critical = criticalRuntime.PrepareReceivedCritical(hit.Target,
                        hit.ReceivedInstances, hit.CriticalPassiveSources, elapsed);
                    if (critical.Result.Accepted) _ = TryCommitCombatEffectStateCore(critical, null, null, false, advanceActors: false);
                    else RejectCombatEffectCommit(critical, false, "received-critical: " + critical.Result.Reason, hit.Target);
                }
                if (hit.Damage > 0 && equipmentEffectRuntimes.TryGetValue(hit.Target, out var reflectionRuntime)
                    && TryEnsureCombatEffectOwners(reflectionRuntime, [hit.Source, hit.Target]))
                {
                    var reflection = reflectionRuntime.PrepareDamageReflection(new(hit.Source, hit.Target, hit.Damage,
                        CandidateOrdinaryMeleeOutcome.Hit, target!.Actor.CurrentHp), hit.ReceivedInstances, elapsed);
                    if (reflection.Result.Accepted) _ = TryCommitCombatEffectStateCore(reflection, null, null, false, advanceActors: false);
                    else RejectCombatEffectCommit(reflection, false, "equipment-reflection: " + reflection.Result.Reason, hit.Target, hit.Source);
                }
                ConsumeCapturedEffects(hit.Source, hit.AttackConsumedInstances);
                ConsumeCapturedEffects(hit.Target, hit.ReceivedConsumedInstances);
                var attack = hit.AttackContext ?? (hit.CommittedTargetHp is { } hp
                    ? new CandidateEffectAttackContext(hit.Source, hit.Target, hit.Damage, CandidateOrdinaryMeleeOutcome.Hit, hp)
                        { ActualDamage = hit.Damage, CanReceiveDamage = hit.CanReceiveDamage } : null);
                if (hit.AttackContext?.OutgoingProcDepth is not > 0)
                    DispatchEquipmentEvent(hit.Source, hit.Target, source!, hit.Outgoing, false, hit.PhysicalCritical, attack);
                DispatchEquipmentEvent(hit.Target, hit.Source, target!, hit.Incoming, true, hit.PhysicalCritical, attack);
            }
            AdvanceNonAttackEffects(retiringOwner);
            foreach (var key in equipmentEffectRuntimes.Keys.Where(k => !TryControlOwner(k, out _)).ToArray())
            {
                equipmentEffectRuntimes.Remove(key);
                foreach (var cooldown in equipmentEventCooldowns.Keys.Where(c => c.Owner == key).ToArray()) equipmentEventCooldowns.Remove(cooldown);
            }
        }
        finally { processingEquipmentEvents = false; }
    }

    private void ConsumeCapturedEffects(CombatEffectEntity owner, IReadOnlyList<Guid> instances)
    {
        if (instances.Count == 0 || !combatEffectOwners.TryGetValue(owner, out var runtime)) return;
        var proposal = runtime.PrepareInstanceRemoval(owner, instances);
        if (proposal.Result.Accepted) _ = TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false);
        else RejectCombatEffectCommit(proposal, false, "equipment-hit-consumption: " + proposal.Result.Reason, owner);
    }

    private void DispatchEquipmentEvent(CombatEffectEntity owner, CombatEffectEntity other, Entry entry,
        IReadOnlyList<EquipmentEffectEvent> captured, bool incoming, bool physicalCritical, CandidateEffectAttackContext? attackContext)
    {
        if (!entry.Actor.IsAlive || entry.AttributeBuildPlan is not { } plan
            || !equipmentEffectRuntimes.TryGetValue(owner, out var runtime)) return;
        foreach (var trigger in captured.Where(e => plan.EquipmentEvents.Contains(e)
            && (!e.RequiresPhysicalCritical || physicalCritical)
            && (incoming ? e.Trigger is 3 or 4 : e.Trigger is 1 or 2 or 16)))
        {
            var destination = trigger.Trigger is 2 or 4 ? other : owner;
            DispatchQualifiedEquipmentEvent(owner, destination, runtime, trigger, checked((ushort)entry.Actor.Level), attackContext);
        }
    }

    private void DispatchQualifiedEquipmentEvent(CombatEffectEntity owner, CombatEffectEntity destination,
        CandidateCombatEffectRuntime runtime, EquipmentEffectEvent trigger, ushort referenceLevel,
        CandidateEffectAttackContext? attackContext, CombatEffectEntity? originalCaster = null, NonAttackEffect? nonAttack = null)
    {
            var key = (owner, trigger.CooldownSourceIdentity);
            if (equipmentEventCooldowns.GetValueOrDefault(key) > elapsed)
            { if (nonAttack is not null) TraceNonAttack(nonAttack, "cooldown"); return; }
            // Current event4 descriptions apply received-hit effects to the
            // attacker; event3 retains the recipient as its destination.
            if (!TryControlOwner(destination, out var victim) || !victim!.Actor.IsAlive)
            { if (nonAttack is not null) TraceNonAttack(nonAttack, "destination-unavailable"); return; }
            var caster = originalCaster ?? owner;
            if (!TryControlOwner(caster, out var source) || !source!.Actor.IsAlive || MapActorRetiring(source))
            { if (nonAttack is not null) TraceNonAttack(nonAttack, "caster-unavailable"); return; }
            if (!TryEnsureCombatEffectOwners(runtime, [owner, destination, caster]))
            {
                combatEffectFaults.Enqueue(new(++combatEffectFaultSequence, elapsed,
                    $"equipment-event/{trigger.EffectId}: participant-owner-registration-unavailable") { Owners = [owner, destination] });
                while (combatEffectFaults.Count > 256) combatEffectFaults.Dequeue();
                if (nonAttack is not null) TraceNonAttack(nonAttack, "participant-owner-registration-unavailable");
                return;
            }
            foreach (var participant in new[] { owner, destination, caster }.Distinct())
                if (!spellBuffSourceKeys.ContainsKey(participant)) spellBuffSourceKeys.Add(participant, checked(++nextSpellBuffSourceKey));
            ordinarySpellMetadataRuntimes.Add(runtime);
            // V15-style strict 0..99 probability boundary; no roll during cooldown.
            var roll = combatRandom.Next(100);
            if (roll >= trigger.Probability)
            { if (nonAttack is not null) TraceNonAttack(nonAttack, "chance-miss", roll: roll); return; }
            var derivedAttack = attackContext is null ? null
                : attackContext with { OutgoingProcDepth = checked(attackContext.OutgoingProcDepth + 1) };
            var application = new CandidateCombatEffectApplication(trigger.EffectId, caster, destination,
                referenceLevel, 1, trigger.DurationTenths) { ProgramOverride = trigger.Program, AttackContext = derivedAttack,
                    SpellSource = attackContext?.SpellSource ?? nonAttack?.SpellSource,
                    SkillOrigin = attackContext?.SkillOrigin ?? CandidateEffectSkillOrigin.From(nonAttack?.SpellSource) };
            var execution = runtime.BeginExecution(elapsed, PreviewCombatAttributes);
            execution.ApplyBatch([application]);
            var proposal = execution.Seal();
            var proposalTrace = Guid.NewGuid(); // Diagnostic identity of this exact existing proposal, not a new business operation.
            if (!proposal.Result.Accepted)
            {
                RejectCombatEffectCommit(proposal, false, $"equipment-event/{trigger.EffectId}: {proposal.Result.Reason}", owner, destination);
                if (nonAttack is not null) TraceNonAttack(nonAttack, "proposal-rejected", proposal, proposalTrace, roll);
                return;
            }
            // Standalone effects use the common non-combined commit, which
            // already owns one player's HP admission and all Buff publication.
            if (!TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false))
            { if (nonAttack is not null) TraceNonAttack(nonAttack, "not-committed-or-deferred", proposal, proposalTrace, roll); return; }
            if (nonAttack is not null) TraceNonAttack(nonAttack, "committed", proposal, proposalTrace, roll);
            if (proposal.Result.Outcomes.Any(o => o.Accepted && !o.Suppressed))
                equipmentEventCooldowns[key] = elapsed + TimeSpan.FromMilliseconds(checked(trigger.CooldownTenths * 100L));
    }

    // Existing committed-damage threat policy, now with the same compiled
    // 2121/2123 sources used by equipment and temporary Buffs. All damage producers
    // use this helper, retaining saturating accumulation and exact incarnation.
    private void AddCombatThreat(Entry target, SceneOrdinaryAiTargetIdentity identity, long damage)
    {
        if (damage <= 0 || !target.Actor.IsAlive || target.Ai is null) return;
        var amount = CombatThreatAmount(identity, damage);
        target.Threats[identity] = ApplyCombatThreatDelta(target.Threats.GetValueOrDefault(identity), amount);
    }

    private long CombatThreatAmount(SceneOrdinaryAiTargetIdentity identity, long damage)
    {
        if (damage <= 0) return 0;
        var frame = actors.TryGetValue(identity.ActorId, out var source)
            && (source.Token ?? source.Incarnation) == identity.LeaseToken
            ? source.AttributeFactory?.ReadSnapshot(epochUtc + elapsed) : null;
        var rate = frame?.Channels.GetValueOrDefault(EquipmentAttributeChannels.ThreatRate)?.Value ?? 0;
        var flat = frame?.Channels.GetValueOrDefault("combat.threat-flat")?.Value ?? 0;
        if (rate == 0 && flat == 0) return damage;
        // Retain the local damage-as-hate policy. V15's flat bucket is added
        // after damage*rate; unknown spell/group/base formula terms stay absent.
        var amount = (double)MathF.Round((float)damage * Math.Max(0f, 1f + (float)rate * 0.01f),
            MidpointRounding.AwayFromZero) + flat;
        return amount >= long.MaxValue ? long.MaxValue : amount <= long.MinValue ? long.MinValue : checked((long)amount);
    }

    private static long ApplyCombatThreatDelta(long previous, long delta)
        => (long)Math.Clamp((decimal)previous + delta, 0m, long.MaxValue);

}
