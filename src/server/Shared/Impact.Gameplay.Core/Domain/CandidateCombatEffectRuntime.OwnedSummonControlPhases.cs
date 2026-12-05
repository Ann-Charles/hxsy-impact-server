namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private void ExecuteProgramOnce(Work work, CandidateCombatEffectProgram program, CombatEffectEntity caster,
        CombatEffectEntity target, ushort level, TimeSpan now, CandidateCombatEffectInstance? parent = null,
        CandidateLinkedCommandOrigin? diagnosticOrigin = null)
    {
        // Only this exact linked root's Once commands receive the diagnostic
        // origin. End/event callers keep their default null context.
        var origin = diagnosticOrigin is { } supplied && supplied.RootEffectId == program.Definition.EffectId
            && supplied.ChildSkillId == work.SpellSource?.SkillId ? supplied : null;
        if (program.OwnedSummonControlPhases is { } phases
            && phases.Constructions.Any(construction => program.Once.Contains(construction.Command)))
        {
            // A charge common-program view can remove every construction and
            // use its ordinary cleanup alone. A partial construction projection
            // must never silently acquire the controller's phase permission.
            if (caster != target || level == 0 || !program.Once.SequenceEqual(phases.OriginalOnce)
                || string.IsNullOrWhiteSpace(phases.Provenance))
                throw new Gap("owned-summon-control-phase-projection-or-owner-mismatch");
            foreach (var construction in phases.Constructions)
            {
                CurrentTargetedSkillDefinition spell;
                try { spell = construction.Command.Resolve(level); }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { throw new Gap($"owned-summon-control-selected-reference-unavailable/skill{construction.Command.Skill}/level{level}: {error.Message}"); }
                if (!spell.IsEffectOnlySelf || spell.AdditionalRootEffects is not null
                    || spell.RootEffects is not { CandidateDurationTenths: > 0, CandidateProbabilityPercent: 100 }
                    || !spell.EffectIds.SequenceEqual(construction.RootIds))
                    throw new Gap($"owned-summon-control-selected-reference-unqualified/skill{construction.Command.Skill}/level{level}");
            }
            foreach (var cleanup in phases.PreCleanup) ExecuteOnce(work, cleanup, caster, target, level, now, parent, origin);
            foreach (var command in program.Once)
                if (!phases.PreCleanup.Any(cleanup => ReferenceEquals(cleanup, command)))
                    ExecuteOnce(work, command, caster, target, level, now, parent, origin);
            return;
        }
        foreach (var command in program.Once) ExecuteOnce(work, command, caster, target, level, now, parent, origin);
    }

    private string? OwnedSummonSourceFailure(Work work)
    {
        foreach (var summon in work.WorldActions.Select(action => action.Command).OfType<CandidateEffectSummonCommand>()
            .Where(summon => !summon.IndependentLifetime && (summon.IsOwned || summon.FixedEmitterProfile is not null)))
        {
            if (!ReferenceEquals(summon.OwnerRuntime, this) || summon.SourceInstanceId is not { } source
                || !work.Owners.ContainsKey(summon.OwnedOwner)
                || !work.Owners.TryGetValue(summon.LifetimeOwner, out var owner))
                return $"owned-summon-final-source-owner-unavailable/effect{summon.SourceEffectId}/instance{summon.SourceInstanceId:N}";
            var instance = owner.Effects.Snapshot.FirstOrDefault(instance => instance.InstanceId == source);
            if (instance is null || instance.Definition.EffectId != summon.SourceEffectId
                || instance.ExpiresAt is { } expiry && expiry <= work.Now
                    && !IsCurrentFixedEmitterAdmission(work, summon, instance))
                return $"owned-summon-final-source-retired/effect{summon.SourceEffectId}/instance{source:N}/at{work.Now.TotalMilliseconds:F0}";
        }
        return null;
    }

    private static bool IsCurrentFixedEmitterAdmission(Work work, CandidateEffectSummonCommand summon,
        CandidateCombatEffectInstance instance)
        // A fixed prop's explicit finite summon time owns its birth graph.
        // Its freshly admitted zero-time command carrier may end this turn;
        // it is not the lifetime-owning Buff used by ordinary owned pets.
        // Only the exact surviving admission in this proposal qualifies. A
        // stale/removed source or another command family retains the old gate.
        => !summon.IsOwned && summon.FixedEmitterProfile is { BirthEffectEmitterOnly: true, Gaps.Count: 0 }
            && summon.LifetimeTenths > 0 && instance.AppliedAt == work.Now && instance.ExpiresAt == work.Now
            && work.Changes.Any(transition => transition.Owner == summon.LifetimeOwner
                && transition.Change.Kind is CandidateEffectChangeKind.Added or CandidateEffectChangeKind.Refreshed
                && (transition.Change.After ?? transition.Change.Before).InstanceId == instance.InstanceId);
}
