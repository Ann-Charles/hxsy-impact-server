namespace Impact.Server.Domain;

public sealed record CandidateSummonSelectionFamily(uint ClassMask, uint TemplateGroup, int Capacity, IReadOnlyList<uint> Effects);

public sealed partial class CandidateCombatEffectRuntime
{
    public ushort ResolveSummonTemplate(CombatEffectEntity owner, ushort template)
        => owners.TryGetValue(owner, out var state) ? ResolveSummonTemplate(state, template) : template;

    private static ushort ResolveSummonTemplate(Owner owner, ushort template)
        => owner.PetModifiers.Values.Where(v => template >= v.Command.FirstTemplate && template <= v.Command.LastTemplate)
            .OrderBy(v => v.Sequence).Select(v => v.Command.Replacement).FirstOrDefault(template);

    private static ushort ConsumeSummonTemplate(Owner owner, ushort template)
    {
        var next = owner.PetModifiers.Where(p => template >= p.Value.Command.FirstTemplate && template <= p.Value.Command.LastTemplate)
            .OrderBy(p => p.Value.Sequence).FirstOrDefault();
        if (next.Value.Command is null) return template;
        // V15 GetModifySummonPet 9ED690 moves the first matching entry to
        // the tail. Rotate only the detached owner; rejected births do not advance it.
        owner.PetModifiers[next.Key] = (next.Value.Command, checked(++owner.PetModifierSequence));
        return next.Value.Command.Replacement;
    }

    public CandidateEffectBatchProposal PrepareSummonSelection(CombatEffectEntity entity,
        CandidateSummonSelectionFamily family, uint selected, uint removed, TimeSpan now)
    {
        RequireNoBatchCommit();
        if (!owners.TryGetValue(entity, out var owner) || (owner.ProfessionMask & family.ClassMask) == 0
            || !family.Effects.Contains(selected) || selected == removed
            || removed != 0 && !family.Effects.Contains(removed)) return RejectedProposal("summon-selection-request-unqualified");
        if (!owner.External.IsComplete || owner.External.Stacks.Keys.Any(family.Effects.Contains))
            return RejectedProposal("summon-selection-external-owner-unavailable");
        var current = owner.Effects.Snapshot.Where(i => family.Effects.Contains(i.Definition.EffectId)).ToArray();
        if (current.Any(i => i.Caster != entity) || current.Any(i => i.Definition.EffectId == selected))
            return RejectedProposal("summon-selection-duplicate-or-foreign-source");
        var replacing = current.Any(i => i.Definition.EffectId == removed);
        if (!replacing && current.Length >= family.Capacity) return RejectedProposal("summon-selection-capacity");
        return PrepareReplacement(entity, replacing ? [removed] : [],
            new(selected, entity, entity, 1, 1, -2) { PersistSelfEffect = true }, now);
    }

    // Selection removes old form contributions and installs the new effect in
    // one detached graph. A rejected new form cannot erase the previous form.
    public CandidateEffectBatchProposal PrepareReplacement(CombatEffectEntity entity, IEnumerable<uint> removedIds,
        CandidateCombatEffectApplication replacement, TimeSpan now)
    {
        RequireNoBatchCommit();
        var work = Fork(); work.Now = now;
        if (replacement.Target != entity || replacement.Caster != entity || !work.Owners.TryGetValue(entity, out var owner))
            return RejectedProposal("effect-replacement-owner-unavailable");
        try
        {
            owner = work.Write(entity);
            Cleanup(work, entity, owner, owner.Effects.RemoveIds(removedIds));
            var mutation = ApplyRoot(work, replacement, now);
            if (!mutation.Accepted || mutation.Suppressed) return RejectedProposal(mutation.Reason ?? "effect-replacement-suppressed");
            return CreateProposal(work, revision, [new(replacement, mutation.Accepted, mutation.Suppressed, mutation.Reason)]);
        }
        catch (Gap error) { return RejectedProposal(error.Message); }
    }
}
