namespace Impact.Server.Domain;

public static class CandidateEffectEventCapabilities
{
    internal static bool IsFiniteAttributeOnlyEvent(CandidateCombatEffectProgram program)
        => program.Definition is { Kind: 1 or 2, IsEventProjection: true, PeriodTenths: 0, EventKind: 0 }
            && program.Gaps.Count == 0 && program.Definition.EventMacroSlots.Count == 0
            && program.Conditions.Count == 0 && program.ActorConditions.Count == 0
            && program.Once.Count == 0 && program.End.Count == 0 && program.PeriodicCommands.Count == 0
            && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0
            && program.Forms.Count == 0 && program.Rides.Count == 0 && program.Shields.Count == 0
            && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.PetModifiers.Count == 0 && program.SpellHits.Count == 0 && program.GeneratedStart.Count == 0
            && program.Movement.Count == 0 && program.SpellGroups.Count == 0 && program.PeriodicHealth.Count == 0
            && program.PassiveSourceLifecycle is null && program.EventProgram is null
            && (program.Start.Count != 0 || program.BasicAttributes.Count != 0)
            && program.BasicAttributes.Where(macro => macro.Kind == 2115).All(CombatElementBonusTransfers.IsCompleteCommand)
            // These macros retain executable attack state behind a marker;
            // they are not an attribute-only lifetime even without Once.
            && program.BasicAttributes.All(macro => macro.Kind is not (2031 or 2032 or 2037 or 2144 or 2148 or 2149));

    public static IReadOnlyList<CurrentCombatEffectMacro> OrdinarySourceMacros(CurrentCombatEffectDefinition source,
        CandidateCombatEffectProgram projected)
    {
        static bool Same(CurrentCombatEffectMacro first, CurrentCombatEffectMacro second)
            => first.SourceSlot == second.SourceSlot && first.Kind == second.Kind
                && first.RawParameters.SequenceEqual(second.RawParameters);
        if (!projected.Definition.IsEventProjection || projected.Definition.EffectId != source.EffectId
            || projected.Definition.SourceSha256 != source.SourceSha256
            || !projected.Definition.RawFields.SequenceEqual(source.RawFields)
            || projected.Definition.Macros.Any(macro => !source.Macros.Any(candidate => Same(macro, candidate))))
            throw new InvalidDataException("event-projected-source-macro-ownership-unavailable");
        return Array.AsReadOnly(source.Macros.Where(macro => !projected.Definition.Macros.Any(candidate => Same(macro, candidate))).ToArray());
    }

    // An owned resource may carry a future attack/healing/cast modifier event.
    // Installing that carrier never applies the event's victim-side values to
    // the caster. This complete class owns only element/group contributions;
    // executable children, HP, scene actions and other state need their own
    // separately qualified participant/lifecycle capability.
    public static bool IsPureModifierEventCarrier(CandidateCombatEffectProgram program)
        => program.Definition is { Kind: 1, PeriodTenths: 0 }
            && program.Definition.EventMacroSlots.Count != 0 && program.Definition.Macros.Count != 0
            && program.Definition.Macros.All(macro => program.Definition.EventMacroSlots.Contains(macro.SourceSlot))
            && program.Gaps.Count == 0 && HasNoOwnedCommands(program) && program.Start.Count == 0
            && program.SpellGroups.Count == 0
            && program.EventProgram is { Trigger: 1 or 2 or 3 or 4 or 8 or 10 or 12 or 16, Program: { } projected }
            && projected.Definition is { Kind: 1 or 2, PeriodTenths: 0, IsEventProjection: true }
            && projected.Gaps.Count == 0 && projected.EventProgram is null && HasNoOwnedCommands(projected)
            && (projected.Start.Count != 0 || projected.SpellGroups.Count != 0 || projected.BasicAttributes.Count != 0);

    private static bool HasNoOwnedCommands(CandidateCombatEffectProgram program)
        => program.Once.Count == 0 && program.End.Count == 0 && program.PeriodicCommands.Count == 0
            && program.BasicAttributes.All(macro => macro.Kind == 2115
                ? CombatElementBonusTransfers.IsCompleteCommand(macro) : CombatAdditionalElementSnapshot.IsCompleteCommand(macro))
            && program.Forms.Count == 0 && program.Rides.Count == 0
            && program.Shields.Count == 0 && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0 && program.GeneratedStart.Count == 0
            && program.PetModifiers.Count == 0 && program.SpellHits.Count == 0 && program.Movement.Count == 0
            && program.PeriodicHealth.Count == 0 && program.PassiveSourceLifecycle is null;

    internal static bool IsCriticalConsumedAttributeStack(CandidateCombatEffectProgram program)
        => program.Definition.RawMaximumStack > 1 && program.End.Count is > 0 and <= 4
            && program.End.All(command => command is CandidateEffectTargetChildCommand
                { TargetMode: 1 or 6, InclusiveProbability: 100, DurationTenths: > 0 })
            && IsFiniteAttributeOnlyEvent(program with { End = [] });

    // A kind0 event carrier executes an already compiled command vector once.
    // It owns no Buff, end phase, clock, event map or attribute contribution.
    public static bool IsDirectCommandOnlyCarrier(CandidateCombatEffectProgram program)
        => program.Definition is { Kind: 0, IsEventProjection: true, PeriodTenths: 0, EventKind: 0 }
            && program.Definition.EventMacroSlots.Count == 0 && program.Gaps.Count == 0
            && program.Once.Count != 0 && program.End.Count == 0 && program.PeriodicCommands.Count == 0
            && program.BasicAttributes.Count == 0 && program.Start.Count == 0 && program.Forms.Count == 0
            && program.Rides.Count == 0 && program.Shields.Count == 0 && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0 && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0
            && program.GeneratedStart.Count == 0 && program.PetModifiers.Count == 0 && program.SpellGroups.Count == 0
            && program.SpellHits.Count == 0 && program.Movement.Count == 0 && program.PeriodicHealth.Count == 0
            && program.EventProgram is null && program.PassiveSourceLifecycle is null;

    // Only the complete event decoder installs this immutable projection.
    // An arbitrary kind0 definition or a phase with different source macros
    // cannot claim its capability by supplying a non-null runtime pointer.
    public static bool IsQualifiedDirectCarrier(CurrentCombatEffectDefinition definition)
        => definition is { Kind: 0, IsEventProjection: true, RuntimeProgram: { } program }
            && program.Definition.EffectId == definition.EffectId
            && program.Definition.Macros.SequenceEqual(definition.Macros)
            && program.Definition.RawFields.SequenceEqual(definition.RawFields)
            && IsDirectCommandOnlyCarrier(program);
}
