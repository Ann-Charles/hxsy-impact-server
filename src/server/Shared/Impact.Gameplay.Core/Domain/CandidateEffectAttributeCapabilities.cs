namespace Impact.Server.Domain;

// Attribute-only caster riders can be represented by the shared attribute
// factory or by typed elemental Start contributions. Qualify complete source
// slot coverage, rather than treating one compiler output list as the family.
public static class CandidateEffectAttributeCapabilities
{
    // The compiler retains the bound required by these complete attribute
    // families. It is projection input, not another recipient or executable
    // action. Zero coefficients still retain their source and bound.
    public static bool HasCompleteProjectionMetadata(CandidateCombatEffectProgram program)
    {
        var damageBound = program.BasicAttributes.Any(macro => macro.Kind is 2033 or 2305 or 2107);
        var againstBound = program.BasicAttributes.Any(macro => macro.Kind is 2046 or 2062);
        return (damageBound ? program.AttributeDamageRateLimit is >= 0 : program.AttributeDamageRateLimit is null)
            && (againstBound ? program.AttributeAgainstTargetRateLimit is >= 0 : program.AttributeAgainstTargetRateLimit is null);
    }

    public static bool IsPureSelfModifier(CandidateCombatEffectProgram program)
    {
        var slots = program.BasicAttributes.Select(macro => macro.SourceSlot)
            .Concat(program.Start.Select(command => command.SourceSlot)).ToHashSet();
        return program.Gaps.Count == 0 && program.Definition.Kind == 1 && program.Definition.PeriodTenths == 0
            && program.BasicAttributes.Where(macro => macro.Kind is 2115 or 2162 or 2163)
                .All(CombatElementBonusTransfers.IsCompleteSpecialAttribute)
            && program.Definition.EventMacroSlots.Count == 0 && program.EventProgram is null
            && slots.Count > 0 && program.Definition.Macros.Count == slots.Count
            && program.Definition.Macros.All(macro => slots.Contains(macro.SourceSlot))
            && program.Once.Count == 0 && program.End.Count == 0 && program.Conditions.Count == 0
            && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            && program.Movement.Count == 0 && program.Controls.Count == 0 && program.AttributeOverrides.Count == 0
            && program.SpellGroups.Count == 0 && program.Forms.Count == 0 && program.Rides.Count == 0
            && program.Shields.Count == 0 && program.DeathProtections.Count == 0 && program.HealthFloors.Count == 0
            && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0 && program.SkillBlocks.Count == 0
            && program.ActorConditions.Count == 0 && program.PetModifiers.Count == 0 && program.SpellHits.Count == 0
            && program.GeneratedStart.Count == 0 && program.GrantedSkills.Count == 0 && program.SwappedSkills.Count == 0
            && program.LimitedSkillGrants.Count == 0;
    }
}
