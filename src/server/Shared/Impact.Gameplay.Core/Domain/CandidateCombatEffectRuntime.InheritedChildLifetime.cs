namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private sealed record InheritedChildLifetimeScope(CombatEffectEntity Owner, Guid SourceInstance,
        uint SourceEffect, TimeSpan Deadline, IReadOnlySet<uint> CleanupEffects);
    private sealed record InheritedChildLifetimeBinding(InheritedChildLifetimeScope Source, Guid ChildInstance);
    private sealed record InheritedChildRefreshWitness(CandidateCombatEffectInstance Before,
        InheritedChildLifetimeScope Source, CandidateCombatEffectInstance Ancestor,
        Guid ChildGeneration, Guid AncestorGeneration);

    // Local current-data candidate, not a general negative-time conversion.
    // Admission-only -3 children share a finite self ancestor's resolved TTL
    // only when that ancestor's complete End graph explicitly removes them.
    // Exact scene-memory dependencies also unwind through ordinary Cleanup,
    // even when a later NoBuff counter refuses the original End wrapper.
    private InheritedChildLifetimeScope QualifyInheritedChildLifetime(Work work, uint child,
        CombatEffectEntity caster, CombatEffectEntity target, CandidateCombatEffectInstance? parent, TimeSpan now)
    {
        if (caster != target || parent is null || parent.Caster != target || parent.Definition.IsEventProjection
            || parent.InstanceId == Guid.Empty || parent.AppliedAt != now || parent.ExpiresAt is not { } deadline
            || deadline <= now || work.PersistSelfEffect || !work.Owners.TryGetValue(target, out var owner)
            || owner.PersistentInstances.Contains(parent.InstanceId))
            throw new Gap($"inherited-child-finite-self-admission-source-unavailable/effect{child}");
        var ticks = (deadline - now).Ticks;
        var tenth = TimeSpan.TicksPerMillisecond * 100L;
        if (ticks % tenth != 0 || ticks / tenth is < 1 or > int.MaxValue)
            throw new Gap($"inherited-child-exact-deadline-domain/effect{child}");
        var scope = work.InheritedChildScope;
        if (scope is null)
        {
            var program = ProgramOf(parent);
            if (program is not { Gaps.Count: 0 } || !TryReadInheritedCleanup(program, out var cleanup))
                throw new Gap($"inherited-child-complete-ancestor-end-unavailable/effect{child}");
            scope = new(target, parent.InstanceId, parent.Definition.EffectId, deadline, cleanup);
        }
        if (scope.Owner != target || scope.Deadline != deadline || !scope.CleanupEffects.Contains(child))
            throw new Gap($"inherited-child-ancestor-cleanup-or-deadline-unqualified/effect{child}");
        return scope;
    }

    private bool TryReadInheritedCleanup(CandidateCombatEffectProgram source, out IReadOnlySet<uint> effects)
    {
        var removed = new HashSet<uint>();
        var path = new HashSet<uint>();
        var remainingNodes = 256;
        effects = removed;
        if (source.Definition.RawFields.Count != 63 || source.Definition.SourceSha256.Length != 64
            || source.Definition.IsEventProjection || source.Definition.PeriodTenths != 0 || source.End.Count == 0) return false;
        foreach (var command in source.End)
        {
            if (command is CandidateEffectRemoveCommand direct)
            {
                removed.UnionWith(direct.EffectIds);
                continue;
            }
            if (command is not CandidateEffectTargetChildCommand
                {
                    TargetMode: 1 or 6 or 13, Friendship: 1, InclusiveProbability: 100,
                    DurationTenths: > 0, InheritFiniteParentLifetime: false
                } cleanup || cleanup.ChildId == source.Definition.EffectId
                || programs(cleanup.ChildId).Program is not { Gaps.Count: 0 } program
                || !TryCollectInheritedCleanupGraph(program, removed, path, ref remainingNodes)) return false;
        }
        return removed.Count != 0;
    }

    // A cleanup wrapper can relay to another finite self cleanup wrapper.
    // Prove every source slot and edge, not just its direct removal slots.
    // This is an inert qualification view: the original End/Once graph still
    // executes normally; only its exact-instance cleanup dependency is bound.
    private bool TryCollectInheritedCleanupGraph(CandidateCombatEffectProgram program, HashSet<uint> removed,
        HashSet<uint> path, ref int remainingNodes)
    {
        var id = program.Definition.EffectId;
        if (--remainingNodes < 0 || path.Count >= 32 || !path.Add(id)) return false;
        try
        {
            // Preserve the original complete direct-removal wrapper family.
            // Its existing kind/metadata policy is not narrowed by adding
            // support for finite relay edges below.
            if (program.Gaps.Count == 0 && program.Definition.RawFields.Count == 63
                && program.Definition.SourceSha256.Length == 64 && !program.Definition.IsEventProjection
                && program.Definition.PeriodTenths == 0 && program.Definition.Macros.Count != 0
                && program.Definition.Macros.All(macro => macro.Kind == 1823)
                && program.Once.Count == program.Definition.Macros.Count
                && program.Once.All(command => command is CandidateEffectRemoveCommand))
            {
                foreach (var removal in program.Once.Cast<CandidateEffectRemoveCommand>())
                    removed.UnionWith(removal.EffectIds);
                return true;
            }
            var slots = program.Once.Select(command => command.SourceSlot).ToHashSet();
            if (program.Gaps.Count != 0 || program.Definition.RawFields.Count != 63
                || program.Definition.SourceSha256.Length != 64 || program.Definition.Kind != 1
                || program.Definition.IsEventProjection || program.Definition.EventMacroSlots.Count != 0
                || program.Definition.PeriodTenths != 0 || program.EventProgram is not null
                || program.Definition.Macros.Count == 0 || slots.Count != program.Once.Count
                || slots.Count != program.Definition.Macros.Count
                || program.Definition.Macros.Any(macro => !slots.Contains(macro.SourceSlot))
                || program.Conditions.Count != 0 || program.ActorConditions.Count != 0
                || program.Start.Count != 0 || program.End.Count != 0 || program.BasicAttributes.Count != 0
                || program.PeriodicCommands.Count != 0 || program.PeriodicHealth.Count != 0
                || program.Controls.Count != 0 || program.Movement.Count != 0 || program.Forms.Count != 0
                || program.Rides.Count != 0 || program.AttributeOverrides.Count != 0 || program.SpellGroups.Count != 0
                || program.Shields.Count != 0 || program.DeathProtections.Count != 0 || program.HealthFloors.Count != 0
                || program.DamageTransfers.Count != 0 || program.LinearBlocks.Count != 0 || program.SkillBlocks.Count != 0
                || program.PetModifiers.Count != 0 || program.SpellHits.Count != 0 || program.GeneratedStart.Count != 0
                || program.GrantedSkills.Count != 0 || program.SwappedSkills.Count != 0 || program.LimitedSkillGrants.Count != 0
                || program.OwnedSummonControlPhases is not null) return false;
            foreach (var command in program.Once)
            {
                if (command is CandidateEffectRemoveCommand removal)
                {
                    removed.UnionWith(removal.EffectIds);
                    continue;
                }
                if (command is not CandidateEffectChildCommand
                    {
                        ChildIds.Count: 1, DurationTenths: > 0, Probability: 100,
                        RandomChoice: false, SwapParticipants: false, ForceZeroLevel: false, SaveSelfEffect: not true
                    } child || programs(child.ChildIds[0]).Program is not { Gaps.Count: 0 } nested
                    || !TryCollectInheritedCleanupGraph(nested, removed, path, ref remainingNodes)) return false;
            }
            return true;
        }
        finally { path.Remove(id); }
    }

    // Capture before Apply detaches/resets the child and replaces its clock.
    // A returned Refreshed transition alone cannot reconstruct this old owner.
    private InheritedChildRefreshWitness? CaptureInheritedChildRefresh(Work work, CombatEffectEntity entity,
        uint effect, InheritedChildLifetimeScope source)
    {
        var owner = work.Owners[entity];
        var candidates = owner.Effects.Snapshot.Where(instance => instance.Definition.EffectId == effect
            && !instance.Definition.IsEventProjection && instance.Caster == entity).ToArray();
        if (candidates is not [var before]
            || !owner.InheritedChildLifetimes.TryGetValue(before.InstanceId, out var previous)
            || previous.SourceInstance == source.SourceInstance || previous.Owner != entity
            || !previous.CleanupEffects.Contains(effect) || before.InstanceId == previous.SourceInstance
            || owner.PersistentInstances.Contains(before.InstanceId)
            || before.ExpiresAt is not { } expiry || expiry <= work.Now || expiry > previous.Deadline
            || !owner.Effects.TryGetInstance(previous.SourceInstance, out var ancestor)
            || ancestor.Caster != entity || ancestor.Definition.EffectId != previous.SourceEffect
            || ancestor.Definition.IsEventProjection || ancestor.Definition.PeriodTenths != 0
            || ancestor.ExpiresAt is not { } end || end <= work.Now || expiry > end
            || owner.PersistentInstances.Contains(ancestor.InstanceId)
            || owner.Clock.ReadGeneration(before.InstanceId) is not { } childGeneration
            || owner.Clock.ReadGeneration(ancestor.InstanceId) is not { } ancestorGeneration
            || owner.Clock.Deadline(before.InstanceId) != expiry || owner.Clock.Deadline(ancestor.InstanceId) != end
            || ProgramOf(ancestor) is not { Gaps.Count: 0 } program
            || program.Definition.EffectId != ancestor.Definition.EffectId
            || program.Definition.IsEventProjection != ancestor.Definition.IsEventProjection
            || program.Definition.SourceSha256 != ancestor.Definition.SourceSha256
            || !program.Definition.RawFields.SequenceEqual(ancestor.Definition.RawFields)
            || !TryReadInheritedCleanup(program, out var cleanup) || !cleanup.SetEquals(previous.CleanupEffects))
            return null;
        return new(before, previous, ancestor, childGeneration, ancestorGeneration);
    }

    private static bool IsInheritedChildRefreshTransfer(Work work, Owner owner, CombatEffectEntity entity,
        InheritedChildLifetimeScope previous, InheritedChildLifetimeScope source,
        CandidateEffectChange change, InheritedChildRefreshWitness? witness)
    {
        if (witness is null || !ReferenceEquals(previous, witness.Source)
            || previous.Owner != entity || source.Owner != entity
            || previous.SourceInstance == source.SourceInstance
            || change.Kind != CandidateEffectChangeKind.Refreshed || change.After is not { } after
            || !ReferenceEquals(change.Before, witness.Before)
            || change.Before.InstanceId != after.InstanceId || change.Before.Caster != entity || after.Caster != entity
            || change.Before.Definition.EffectId != after.Definition.EffectId
            || change.Before.Definition.IsEventProjection || after.Definition.IsEventProjection
            || change.Before.Definition.SourceSha256 != after.Definition.SourceSha256
            || !change.Before.Definition.RawFields.SequenceEqual(after.Definition.RawFields)
            || after.AppliedAt != work.Now || after.ExpiresAt != source.Deadline || source.Deadline <= work.Now
            || owner.PersistentInstances.Contains(after.InstanceId)
            || !owner.Effects.TryGetInstance(witness.Ancestor.InstanceId, out var ancestor)
            || !ReferenceEquals(ancestor, witness.Ancestor)
            || owner.PersistentInstances.Contains(ancestor.InstanceId)
            || ancestor.ExpiresAt is not { } end || end <= work.Now
            || owner.Clock.ReadGeneration(ancestor.InstanceId) != witness.AncestorGeneration
            || owner.Clock.Deadline(ancestor.InstanceId) != end
            || !owner.Effects.TryGetInstance(after.InstanceId, out var live)
            || live.Caster != after.Caster || live.Level != after.Level || live.Stack != after.Stack
            || live.AppliedAt != after.AppliedAt || live.ExpiresAt != after.ExpiresAt
            || live.Definition.EffectId != after.Definition.EffectId
            || live.Definition.IsEventProjection != after.Definition.IsEventProjection
            || live.Definition.SourceSha256 != after.Definition.SourceSha256
            || !live.Definition.RawFields.SequenceEqual(after.Definition.RawFields)
            || owner.Clock.ReadGeneration(after.InstanceId) is not { } generation
            || generation == witness.ChildGeneration || owner.Clock.Deadline(after.InstanceId) != after.ExpiresAt)
            return false;
        return true;
    }

    private static void BindInheritedChildLifetime(Work work, CombatEffectEntity entity,
        InheritedChildLifetimeScope source, CandidateEffectChange change, InheritedChildRefreshWitness? refresh)
    {
        var child = change.After ?? change.Before;
        var owner = work.Write(entity);
        if (source.Owner != entity || child.Caster != entity || child.InstanceId == source.SourceInstance
            || owner.PersistentInstances.Contains(child.InstanceId)
            || child.ExpiresAt is not { } expiry || expiry > source.Deadline)
            throw new Gap($"inherited-child-instance-binding-unqualified/effect{child.Definition.EffectId}");
        if (owner.InheritedChildLifetimes.TryGetValue(child.InstanceId, out var previous))
        {
            // Same-source refresh keeps its original path (the root may still
            // be detached). A different live root needs the exact pre-Apply
            // witness and real singleton Refresh; it cannot adopt an old Buff.
            if (previous.Owner != source.Owner || previous.SourceInstance != source.SourceInstance
                || previous.SourceEffect != source.SourceEffect
                || !previous.CleanupEffects.SetEquals(source.CleanupEffects))
            {
                if (!IsInheritedChildRefreshTransfer(work, owner, entity, previous, source, change, refresh))
                    throw new Gap($"inherited-child-instance-source-overlap/effect{child.Definition.EffectId}");
            }
        }
        else if (change.Kind != CandidateEffectChangeKind.Added)
            throw new Gap($"inherited-child-existing-unbound-instance/effect{child.Definition.EffectId}");
        var ancestor = source.SourceInstance;
        var visited = new HashSet<Guid> { child.InstanceId };
        while (owner.InheritedChildLifetimes.TryGetValue(ancestor, out var inherited))
        {
            if (!visited.Add(ancestor)) throw new Gap("inherited-child-instance-dependency-cycle");
            ancestor = inherited.SourceInstance;
        }
        if (ancestor == child.InstanceId) throw new Gap("inherited-child-instance-dependency-cycle");
        owner.InheritedChildLifetimes[child.InstanceId] = source;
        work.InheritedChildBindings.Add(new(source, child.InstanceId));
    }

    private void CleanupInheritedChildren(Work work, CombatEffectEntity entity, Owner owner, Guid source)
    {
        // Remove this instance's own edge first, then take a fixed exact-GUID
        // set. Child End commands can remove siblings through the same public
        // Cleanup entry without double-owning or replaying their transition.
        owner.InheritedChildLifetimes.Remove(source);
        var children = owner.InheritedChildLifetimes.Where(pair => pair.Value.Owner == entity
            && pair.Value.SourceInstance == source).Select(pair => pair.Key).ToArray();
        foreach (var child in children)
        {
            owner.InheritedChildLifetimes.Remove(child);
            Cleanup(work, entity, owner, owner.Effects.RemoveInstance(child));
        }
    }

    private bool AdvanceInheritedExpiryGroup(Work work, CombatEffectEntity entity, Owner owner,
        CandidateEffectClockDispatch current, IReadOnlyList<CandidateEffectClockDispatch> dispatches, TimeSpan now)
    {
        var anchor = owner.InheritedChildLifetimes.TryGetValue(current.InstanceId, out var dependency)
            ? dependency.SourceInstance : current.InstanceId;
        if (!owner.InheritedChildLifetimes.Any(pair => pair.Value.Owner == entity && pair.Value.SourceInstance == anchor)
            || !owner.Effects.TryGetInstance(anchor, out var parent)
            || parent.ExpiresAt is not { } expiry || expiry > now) return false;
        if (parent.Caster != entity || parent.Definition.PeriodTenths != 0 || parent.Definition.IsEventProjection)
            throw new Gap("inherited-child-expiry-anchor-unqualified");
        var anchorDispatch = dispatches.FirstOrDefault(dispatch => dispatch.InstanceId == anchor);
        if (anchorDispatch is null || !owner.Clock.IsCurrent(anchorDispatch))
            throw new Gap("inherited-child-expiry-anchor-dispatch-unavailable");
        var finals = new List<CandidateCombatEffectInstance>();
        // Use the one real TakeDue cut. Every due periodic child receives at
        // most its existing one payment; delayed ticks do not catch up. A
        // source refresh/removal invalidates this group's captured generation.
        foreach (var dispatch in dispatches)
        {
            if (!owner.Clock.IsCurrent(anchorDispatch)) break;
            if (!dispatch.ExecutePeriodic || !owner.Clock.IsCurrent(dispatch)
                || !owner.InheritedChildLifetimes.TryGetValue(dispatch.InstanceId, out var source)
                || source.Owner != entity || source.SourceInstance != anchor
                || !owner.Effects.TryGetInstance(dispatch.InstanceId, out var instance)) continue;
            var program = ProgramOf(instance) ?? throw new Gap("periodic-effect-program-unavailable");
            EmitPeriodic(work, owner, entity, instance, program, now);
            // Payment can actually refresh/remove this child or its source.
            // Only this still-current generation can settle its old dispatch.
            if (!owner.Clock.Complete(dispatch, now, true)) continue;
            if (dispatch.Final) finals.Add(instance);
            else owner.Effects.SetDeadline(dispatch.InstanceId, owner.Clock.Deadline(dispatch.InstanceId));
        }
        if (owner.Clock.IsCurrent(anchorDispatch))
        {
            // All due payments are staged. Remove the exact nonperiodic root
            // before child End wrappers can recursively remove that same root.
            Cleanup(work, entity, owner, owner.Effects.RemoveInstance(anchor, CandidateEffectChangeKind.Expired));
        }
        else
        {
            // A real periodic command changed the source generation. Preserve
            // that new source and settle only paid final child instances that
            // were not themselves refreshed. Unpaid dispatches retain the
            // original per-dispatch path below, without a second payment.
            foreach (var instance in finals)
                if (owner.Effects.TryGetInstance(instance.InstanceId, out var live) && ReferenceEquals(live, instance))
                    Cleanup(work, entity, owner, owner.Effects.RemoveInstance(instance.InstanceId, CandidateEffectChangeKind.Expired));
        }
        return !owner.Clock.IsCurrent(current);
    }

    private static string? InheritedChildLifetimeFailure(Work work)
    {
        // An unrelated owner's overdue clock is not part of this operation.
        // Written owners carry all existing dependencies into both the first
        // proposal and its rebase; their actual surviving sources are strict.
        var participants = work.WrittenOwners.Concat(work.InheritedChildBindings.Select(binding => binding.Source.Owner)).Distinct();
        foreach (var entity in participants)
        {
            if (!work.Owners.TryGetValue(entity, out var owner)) continue;
            foreach (var (instance, source) in owner.InheritedChildLifetimes)
            {
                if (source.Owner != entity || source.SourceInstance == instance
                    || !owner.Effects.TryGetInstance(instance, out var child))
                    return "inherited-child-final-instance-or-owner-unavailable";
                if (!owner.Effects.TryGetInstance(source.SourceInstance, out var parent)
                    || parent.Definition.EffectId != source.SourceEffect || parent.Caster != entity
                    || parent.Definition.IsEventProjection || child.Caster != entity || child.Definition.IsEventProjection
                    || parent.Definition.PeriodTenths != 0
                    || owner.PersistentInstances.Contains(instance) || owner.PersistentInstances.Contains(source.SourceInstance)
                    || !source.CleanupEffects.Contains(child.Definition.EffectId)
                    || parent.ExpiresAt is not { } parentDeadline || parentDeadline <= work.Now
                    || child.ExpiresAt is not { } expiry || expiry <= work.Now
                    || expiry > source.Deadline || expiry > parentDeadline)
                    return $"inherited-child-final-source-or-lifetime-unavailable/effect{child.Definition.EffectId}/source{source.SourceEffect}";
            }
            foreach (var binding in work.InheritedChildBindings.Where(binding => binding.Source.Owner == entity))
                if (owner.Effects.TryGetInstance(binding.ChildInstance, out _)
                    && !owner.InheritedChildLifetimes.ContainsKey(binding.ChildInstance))
                    return "inherited-child-final-binding-missing";
        }
        return null;
    }
}
