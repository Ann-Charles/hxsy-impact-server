namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    // Post-hit triggers retain the original damage budget and exact owners.
    // Children and additional damage use the same fork and common HP outlet.
    public CandidateEffectBatchProposal PrepareAttackMacros(CandidateEffectAttackContext attack, TimeSpan now, bool incomingOnly = false,
        bool sourceTransitionsOnly = false)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        var derivedAttack = attack with { OutgoingProcDepth = checked(attack.OutgoingProcDepth + 1) };
        work.AttackContext = derivedAttack;
        work.SpellSource = attack.SpellSource; work.SkillOrigin = attack.SkillOrigin;
        var expected = revision;
        try
        {
            PrepareOperationTime(work, now);
            if (!work.Owners.TryGetValue(attack.Caster, out var owner)
                || !work.Owners.ContainsKey(attack.Target)) throw new Gap("attack-macro-owner-unavailable");
            if (!attack.CanReceiveDamage || attack.ResolvedDamage <= 0
                || attack.Outcome == CandidateOrdinaryMeleeOutcome.Miss || attack.HpAfter == 0)
                return CreateProposal(work, expected, []);
            owner = work.Write(attack.Caster);
            foreach (var (definition, instance) in sourceTransitionsOnly || incomingOnly || attack.OutgoingProcDepth > 0 ? [] : AttackDefinitions(owner).ToArray())
            {
                var compiled = instance?.Definition.RuntimeProgram ?? programs(definition.EffectId).Program;
                // Source-owned passive events installed in the immutable scene
                // plan have one dispatcher/cooldown owner. Other attack macros
                // on that source and actual active-instance events stay here.
                if (!(instance is null && owner.ScenePassiveEvents.Contains(definition.EffectId))
                    && !definition.IsEventProjection && compiled?.EventProgram is { Trigger: 1 or 2 or 16 })
                {
                    var trigger = compiled!.EventProgram!;
                    if (owner.EventCooldowns.GetValueOrDefault(definition.EffectId) <= now && Draw(100) < trigger.Probability)
                    {
                        var eventResult = ApplyRoot(work, new(definition.EffectId, attack.Caster, trigger.Trigger == 2 ? attack.Target : attack.Caster,
                            instance?.Level ?? owner.ActorLevel, 1, trigger.DurationTenths)
                            { ProgramOverride = trigger.Program, AttackContext = derivedAttack,
                                SpellSource = attack.SpellSource, SkillOrigin = attack.SkillOrigin }, now);
                        if (!eventResult.Accepted && !eventResult.Suppressed) throw new Gap(eventResult.Reason ?? "event-projection-refused");
                        if (eventResult.Accepted && !eventResult.Suppressed)
                            owner.EventCooldowns[definition.EffectId] = now + TimeSpan.FromMilliseconds(trigger.CooldownTenths * 100L);
                    }
                }
                foreach (var macro in definition.OrdinaryMacros.Where(m => m.Kind is 2031 or 2032 or 2144))
                {
                    var p = AttackParameters(macro);
                    if (macro.Kind is 2031 or 2032)
                    {
                        if (p[0] is < 0 or > 100 || p[1] is < 0 or > 999
                            || (macro.Kind == 2031 ? p.Skip(2).Any(v => v != 0)
                                : p[2] is not (0 or 100) || p[3] is < 0 or > 999 || p[2] == 0 && p[3] != 0
                                    || p[4] is < 0 or > 100 || p[5] != 0))
                            throw new Gap("attack-multistroke-parameters-unmapped");
                        if (macro.Kind == 2032 && p[4] != 0)
                        {
                            if (attack.ActualDamage is not { } actual || actual < 0
                                || publishingScene is not SharedSceneInstance scene)
                                throw new Gap("attack-multistroke-prehit-health-unavailable");
                            var maximum = scene.ReadEffectHealth(attack.Target).Maximum;
                            var before = (ulong)attack.HpAfter + (uint)actual;
                            if (maximum == 0 || before > maximum) throw new Gap("attack-multistroke-prehit-health-domain");
                            // Current120234 explicitly says target HP below40;
                            // the corresponding P5 is40. Local strict pre-hit
                            // policy; do not grant an execute bonus merely
                            // because this leading attack crossed the threshold.
                            if (before * 100 >= (ulong)maximum * (uint)p[4]) continue;
                        }
                        ExecuteMultiStroke(work, new(macro.SourceSlot, definition.EffectId,
                            [new((ushort)p[0], (double)p[1]), macro.Kind == 2032 ? new((ushort)p[2], (double)p[3]) : new(0, 0),
                                new(0, 0)]), attack.Caster, attack.Target, instance);
                    }
                    else
                    {
                        ExecuteCriticalAttackBuff(work, attack, macro, instance?.Level ?? owner.ActorLevel, now);
                    }
                }
            }
            var receiving = work.Write(attack.Target);
            foreach (var (definition, instance) in AttackDefinitions(receiving).Where(p => !p.Definition.IsEventProjection).ToArray())
            {
                if (instance is null && receiving.ScenePassiveEvents.Contains(definition.EffectId)) continue;
                var compiled = instance?.Definition.RuntimeProgram ?? programs(definition.EffectId).Program;
                if (compiled?.EventProgram is not { Trigger: 3 or 4 } trigger
                    || sourceTransitionsOnly && !trigger.ReplacesSourceInstance
                    || receiving.EventCooldowns.GetValueOrDefault(definition.EffectId) > now || Draw(100) >= trigger.Probability) continue;
                var caster = instance?.Caster ?? attack.Target;
                if (trigger.ReplacesSourceInstance && (instance is null
                    || !receiving.Effects.TryGetInstance(instance.InstanceId, out _)))
                    throw new Gap("incoming-event-source-instance-unavailable");
                var eventResult = ApplyRoot(work, new(definition.EffectId, caster, trigger.Trigger == 4 ? attack.Caster : attack.Target,
                    instance?.Level ?? receiving.ActorLevel, 1, trigger.DurationTenths)
                    { ProgramOverride = trigger.Program, AttackContext = derivedAttack,
                        SpellSource = attack.SpellSource, SkillOrigin = attack.SkillOrigin }, now);
                if (!eventResult.Accepted && !eventResult.Suppressed) throw new Gap(eventResult.Reason ?? "incoming-event-projection-refused");
                if (eventResult.Accepted && !eventResult.Suppressed)
                {
                    receiving.EventCooldowns[definition.EffectId] = now + TimeSpan.FromMilliseconds(trigger.CooldownTenths * 100L);
                    if (trigger.ReplacesSourceInstance)
                    {
                        var liveOwner = work.Write(attack.Target);
                        var projected = eventResult.Changes.Where(change => change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed)
                            .Select(change => change.After ?? change.Before).LastOrDefault(after =>
                                after.Definition.IsEventProjection && after.Definition.EffectId == definition.EffectId);
                        if (projected is null || trigger.SourceReplacementEndEffectId == 0
                            || !liveOwner.Effects.TryGetInstance(instance!.InstanceId, out var original)
                            || original.Caster != caster || original.Definition.IsEventProjection
                            || !liveOwner.Effects.TryGetInstance(projected.InstanceId, out _))
                            throw new Gap("incoming-event-exact-source-handoff-unavailable");
                        // End's literal level1 marker must not be refused by
                        // its own higher-level event view. Keep the view's
                        // real contributions/clock, temporarily detach only
                        // its conflict indices, then attach that same view.
                        var heldProjection = liveOwner.Effects.Detach(projected.InstanceId);
                        var removed = liveOwner.Effects.RemoveInstance(original.InstanceId);
                        if (removed is not [{ Kind: CandidateEffectChangeKind.Removed, Before: { } removedInstance }]
                            || removedInstance.InstanceId != original.InstanceId)
                            throw new Gap("incoming-event-exact-source-removal-missing");
                        var beforeEnd = work.Changes.Count;
                        Cleanup(work, attack.Target, liveOwner, removed);
                        liveOwner = work.Write(attack.Target);
                        if (liveOwner.Effects.TryGetInstance(original.InstanceId, out _)
                            || !work.Changes.Skip(beforeEnd).Any(change => change.Owner == attack.Target
                                && change.Change.Kind is CandidateEffectChangeKind.Removed or CandidateEffectChangeKind.Expired
                                && change.Change.Before.InstanceId == original.InstanceId)
                            || !work.Changes.Skip(beforeEnd).Any(change => change.Owner == attack.Target
                                && change.Change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed
                                && (change.Change.After ?? change.Change.Before).Definition.EffectId == trigger.SourceReplacementEndEffectId)
                            || !liveOwner.Effects.Snapshot.Any(active => active.Definition.EffectId == trigger.SourceReplacementEndEffectId))
                            throw new Gap("incoming-event-source-removal-or-formal-end-not-complete");
                        liveOwner.Effects.Attach(heldProjection);
                    }
                }
            }
            if (!sourceTransitionsOnly && attack.ResolvedDamage > 0)
                AdvanceHurtCounts(work, attack.Target, now);
            return CreateProposal(work, expected, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    internal bool HasIncomingSourceTransition(CombatEffectEntity target, TimeSpan now)
        => owners.TryGetValue(target, out var owner) && owner.Effects.Snapshot.Any(instance => !instance.Definition.IsEventProjection
            && (instance.ExpiresAt is null || instance.ExpiresAt > now)
            && ProgramOf(instance)?.EventProgram is { Trigger: 3, ReplacesSourceInstance: true });

    private void AdvanceHurtCounts(Work work, CombatEffectEntity bearer, TimeSpan now)
    {
        var owner = work.Write(bearer);
        foreach (var (key, state) in owner.HurtCounts.ToArray())
        {
            if (!owner.Effects.TryGetInstance(key.Instance, out var instance)) continue;
            var count = checked(state.Count + 1);
            owner.HurtCounts[key] = (state.Command, count < state.Command.Hits ? count : 0);
            if (count < state.Command.Hits) continue;
            var command = state.Command;
            var result = ApplyRoot(work, new(command.ChildId, command.AtBearer ? instance.Caster : bearer,
                command.AtBearer ? bearer : instance.Caster, command.ForceZeroLevel ? (ushort)0 : instance.Level,
                1, command.DurationTenths), now);
            if (!result.Accepted && !result.Suppressed) throw new Gap(result.Reason ?? "hurt-count-child-refused");
        }
    }

    private void ExecuteCriticalAttackBuff(Work work, CandidateEffectAttackContext attack,
        CurrentCombatEffectMacro macro, ushort level, TimeSpan now)
    {
        if (!attack.CanReceiveDamage || attack.Outcome != CandidateOrdinaryMeleeOutcome.Critical) return;
        var p = AttackParameters(macro);
        if (p[0] is < 1 or > 100 || p[1] is < 1 or > uint.MaxValue || p[2] is < 1 or > short.MaxValue
            || p[3] is not (0 or 1) || p.Skip(4).Any(v => v != 0)) throw new Gap("critical-trigger-parameters-unmapped");
        if (Draw(100) >= p[0]) return;
        var child = Apply(work, (uint)p[1], attack.Caster, p[3] == 1 ? attack.Target : attack.Caster,
            level, 1, (int)p[2], now);
        // A proc can legitimately encounter a live nonrepeatable, stronger or
        // higher-priority instance. Keep that instance unchanged and continue
        // the hit proposal; unknown admission failures still reject the work.
        if (!child.Accepted && !IsExpectedTriggeredRootRefusal(child))
            throw new Gap(child.Reason ?? "critical-trigger-child-unavailable");
    }

    public CandidateEffectBatchProposal PrepareDamageReflection(CandidateEffectAttackContext attack,
        IReadOnlyCollection<CandidateCombatEffectInstance> capturedInstances, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        try
        {
            if (!work.Owners.TryGetValue(attack.Target, out var owner) || !work.Owners.ContainsKey(attack.Caster))
                throw new Gap("reflection-participant-owner-unavailable");
            if (attack.ResolvedDamage <= 0 || attack.Outcome == CandidateOrdinaryMeleeOutcome.Miss)
                return CreateProposal(work, revision, []);
            // Keep the definition/stack captured at the damaging hit, even if
            // another queued hit refreshed that instance before dispatch.
            foreach (var instance in capturedInstances)
                foreach (var macro in instance.Definition.OrdinaryMacros.Where(m => m.Kind == 2037))
                {
                    var p = AttackParameters(macro);
                    if (p[0] is < 0 or > 100 || p[1] is < 0 or > 100 || p.Skip(2).Any(v => v != 0))
                        throw new Gap("damage-reflection-parameters-unmapped");
                    // V15 AECC80: strict probability, stack-scaled chance/rate,
                    // integer damage*rate/100; reflection cannot retrigger itself.
                    var chance = unchecked((short)(p[0] * instance.Stack));
                    if (Draw(100) >= chance) continue;
                    int damage = checked((int)((long)attack.ResolvedDamage * unchecked((short)(p[1] * instance.Stack)) / 100));
                    if (damage <= 0) continue;
                    if (publishingScene is not SharedSceneInstance scene)
                    {
                        if (work.Owners[attack.Caster].DeathProtections.Count != 0) throw new Gap("reflection-health-scene-unavailable");
                        damage = checked((int)AbsorbShieldDamage(work, attack.Caster, (uint)damage));
                        work.WorldActions.Add(new(attack.Target, attack.Caster,
                            new CandidateEffectMultiStrokeHit(macro.SourceSlot, instance.Definition.EffectId, damage)));
                        continue;
                    }
                    var live = scene.ReadEffectHealth(attack.Caster);
                    var health = ResolveHealthChange(work, attack.Caster, live.Hp, live.Maximum, -(long)damage,
                        new(attack.Target, instance.Definition.EffectId, macro.SourceSlot, false));
                    AddResolvedHealth(work, attack.Target, attack.Caster, macro.SourceSlot, instance.Definition.EffectId, health);
                }
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    private IEnumerable<(CurrentCombatEffectDefinition Definition, CandidateCombatEffectInstance? Instance)> AttackDefinitions(Owner owner)
    {
        foreach (var instance in owner.Effects.Snapshot.ToArray()) yield return (instance.Definition, instance);
        foreach (var id in owner.PassiveMarkers)
            if (programs(id).Program is { } program) yield return (program.Definition, null);
    }
    private static IReadOnlyList<decimal> AttackParameters(CurrentCombatEffectMacro macro)
        => macro.Command?.Parameters is { Count: 6 } p && p.All(v => v == decimal.Truncate(v))
            ? p : throw new Gap("attack-trigger-numeric-domain");

    private void NotifyBuffAdded(Work work, CombatEffectEntity target, CandidateCombatEffectInstance added, TimeSpan now)
    {
        if (added.Definition.ConflictGroup == 0) return;
        var owner = work.Owners[target];
        foreach (var (definition, source) in AttackDefinitions(owner).ToArray())
            foreach (var macro in definition.Macros.Where(m => m.Kind == 2149))
            {
                var p = AttackParameters(macro);
                if (p[0] != added.Definition.ConflictGroup) continue;
                if (p[1] is < 1 or > 100 || p[2] is < 1 or > uint.MaxValue || p[3] is < 1 or > short.MaxValue
                    || p.Skip(4).Any(v => v != 0)) throw new Gap("buff-add-trigger-parameters-unmapped");
                if (Draw(100) >= p[1]) continue;
                var result = Apply(work, (uint)p[2], target, target, source?.Level ?? owner.ActorLevel, 1, (int)p[3], now);
                if (!result.Accepted && !result.Suppressed) throw new Gap(result.Reason ?? "buff-add-trigger-child-unavailable");
            }
    }
}
