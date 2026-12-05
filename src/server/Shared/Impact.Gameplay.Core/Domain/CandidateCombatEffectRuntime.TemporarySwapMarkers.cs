namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private CandidateExpertMarkerDefinitions? temporarySwapMarkerDefinitions;

    internal void ConfigureTemporarySwapMarkers(CandidateExpertMarkerDefinitions definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var previous = Interlocked.CompareExchange(ref temporarySwapMarkerDefinitions, definitions, null);
        if (previous is null || ReferenceEquals(previous, definitions)) return;
        if (previous.ExpertSha256 != definitions.ExpertSha256 || previous.ExpertResourceHash != definitions.ExpertResourceHash
            || previous.EffectSha256 != definitions.EffectSha256 || previous.EffectResourceHash != definitions.EffectResourceHash
            || !previous.Effects.SetEquals(definitions.Effects))
            throw new InvalidDataException("temporary-swap-expert-marker-identity-changed");
    }

    // A previously admitted/restored pure permanent self swap may outlive the
    // specialization that qualified it. Retire only that exact contribution;
    // generic Buff conditions retain their admission-only interpretation.
    internal CandidateEffectBatchProposal? PrepareTemporarySwapMarkerRefresh(CombatEffectEntity entity, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (temporarySwapMarkerDefinitions is not { } definitions || !owners.TryGetValue(entity, out var current)) return null;
        var stale = current.Effects.Snapshot.Where(instance => instance.Caster == entity && instance.ExpiresAt is null
                && ProgramOf(instance) is { } program && IsExpertMarkerSwap(program, definitions)
                && program.Conditions.Any(condition => condition.RequirePresent != current.PassiveMarkers.Contains(condition.EffectId)))
            .Select(instance => instance.InstanceId).ToArray();
        if (stale.Length == 0) return null;
        var work = Fork(); work.Now = now;
        try
        {
            var owner = work.Write(entity);
            foreach (var instance in stale)
                Cleanup(work, entity, owner, owner.Effects.RemoveInstance(instance));
            // Normal Cleanup withdraws the swap and its persistent membership.
            // The common proposal commits those removals and original source
            // publications; NoBuff must not prevent withdrawing an old source.
            work.SkillSourceChanges.Add(entity);
            return CreateProposal(work, revision, []);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }

    private static bool IsExpertMarkerSwap(CandidateCombatEffectProgram program, CandidateExpertMarkerDefinitions definitions)
    {
        var source = program.Definition;
        if (program.Gaps.Count != 0 || source.Kind != 1 || source.IsEventProjection || source.PeriodTenths != 0
            || source.RawFields.Count != 63 || source.SourceSha256 != definitions.EffectSha256
            || source.EventMacroSlots.Count != 0 || program.SwappedSkills.Count == 0 || program.Conditions.Count == 0
            || source.Macros.Any(macro => macro.Kind is not (2304 or 3103 or 3104))
            || program.Conditions.Count != source.Macros.Count(macro => macro.Kind is 3103 or 3104)) return false;
        foreach (var macro in source.Macros.Where(macro => macro.Kind is 3103 or 3104))
        {
            if (macro.Command?.Parameters is not { Count: 6 } parameters || parameters[0] != decimal.Truncate(parameters[0])
                || parameters[0] is <= 0 or > uint.MaxValue || parameters.Skip(1).Any(value => value != 0)
                || !definitions.Effects.Contains((uint)parameters[0])) return false;
        }
        return program.Conditions.All(condition => definitions.Effects.Contains(condition.EffectId)
            && !condition.ByType && !condition.SubjectCaster && !condition.SubjectOwner && !condition.ActiveEventInstanceOnly
            && condition.MinimumStack == 1 && condition.MaximumStack == 1);
    }
}
