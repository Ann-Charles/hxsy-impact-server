namespace Impact.Server.Domain;

public sealed partial class CandidateCombatEffectRuntime
{
    private void ExecuteEmitterRetirement(Work work, CandidateEffectRetireEmitterCommand command,
        CombatEffectEntity caster, CombatEffectEntity target, CandidateCombatEffectInstance? parent)
    {
        if (publishingScene is not SharedSceneInstance scene)
            throw new Gap("fixed-emitter-self-retirement-source-unqualified");
        // The existing finite emitter retires itself. Its scene-side exact
        // emitter/runtime/placement qualification remains unchanged.
        if (caster == target)
        {
            work.WorldActions.Add(new(caster, target, command with { Runtime = this }));
            return;
        }
        // A current owned trap's1999 hit spell may use1081 to return a pure
        // retirement root to the spell caster. The reversed participants are
        // not a generic right to kill another actor or another owned pet.
        var retirementRoot = parent?.Definition ?? work.DirectOnceProgram?.Definition;
        if (retirementRoot is null || retirementRoot.Kind != 1 || retirementRoot.IsEventProjection
            || retirementRoot.Macros is not { Count: 1 } macros || macros[0].Kind != 1092
            || macros[0].SourceSlot != command.SourceSlot
            || macros[0].Command?.Parameters is not { Count: 6 } values || values.Any(value => value != 0)
            || work.SpellSource is not { Kind: 2 or 18, TargetMode: 4 } spell)
            throw new Gap("owned-trap-retirement-root-or-current-spell-unqualified");
        var trace = work.ExecutedSpells.LastOrDefault(value => value.Skill == spell.SkillId
            && value.Caster == target && value.Target == caster
            && value.ParentInstance is null && value.DirectParentEffect is not null && value.AreaSource is not null);
        if (trace is null || trace.DirectParentEffect is not { } directTrigger || trace.AreaSource is not { } area
            || area.Runtime != this || area.Caster != target || area.Bearer != target || area.ChildEffect != directTrigger
            || programs(directTrigger).Program is not { Gaps.Count: 0 } trigger
            || !trigger.Once.OfType<CandidateEffectTriggeredSpellCommand>().Any(value =>
                value.Skill == trace.Skill && value.SourceSlot == trace.SourceSlot))
            throw new Gap("owned-trap-retirement-triggered-spell-invocation-unavailable");
        var reversedRoot = spell.EffectIds.Select(effect => programs(effect).Program).Any(root =>
            root is { Gaps.Count: 0 } && root.Definition.SourceSha256 == retirementRoot.SourceSha256
            && root.Once.OfType<CandidateEffectChildCommand>().Any(child => child is
                { SwapParticipants: true, AtCaster: false, RandomChoice: false, Probability: 100 }
                && child.ChildIds.Count == 1 && child.ChildIds[0] == retirementRoot.EffectId));
        if (!reversedRoot)
            throw new Gap($"owned-trap-retirement-reversed-root-unavailable/skill{spell.SkillId}/root{retirementRoot.EffectId}");
        var retirement = scene.ReadOwnedTrapRetirement(this, target, area, out var diagnostic);
        if (retirement is null)
            throw new Gap($"owned-trap-retirement-exact-source-unavailable/trap{target.ActorId:X8}/{diagnostic}");
        work.WorldActions.Add(new(caster, target, command with { Runtime = this, OwnedTrap = retirement }));
    }
}
