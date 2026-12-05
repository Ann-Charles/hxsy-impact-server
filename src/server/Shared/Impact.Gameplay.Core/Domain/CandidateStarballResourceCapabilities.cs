namespace Impact.Server.Domain;

public static class CandidateStarballResourceCapabilities
{
    public const uint ClassMask = 0x80000;

    public static bool IsFiniteOwnerTerminalDefinition(CurrentCombatEffectDefinition definition)
    {
        var resets = definition.Macros.Where(macro => macro.Kind == 3037).ToArray();
        var gains = definition.Macros.Where(macro => macro.Kind == 3036).ToArray();
        if (resets.Length != 1 || gains.Length != 1) return false;
        var reset = resets[0];
        var gain = gains[0];
        return definition.RawFields.Count == 63 && definition.SourceSha256.Length == 64
            && definition.Kind == 1 && definition.Flags == 0x1000
            && definition.PeriodTenths is > 0 and <= (uint)short.MaxValue
            && definition.ConflictGroup == 0 && definition.Priority == 0 && definition.RawMaximumStack <= 1
            && definition.EventMacroSlots.Count == 0 && definition.Macros.Count == 2
            && reset.Command is { Parameters.Count: 6 } resetMacro && resetMacro.Parameters.All(value => value == 0)
            && gain.Command is { Parameters.Count: 6 } gainMacro
            && gainMacro.Parameters[0] is > 0 and <= CandidateCombatEffectRuntime.MaximumDestiny
            && gainMacro.Parameters[0] == decimal.Truncate(gainMacro.Parameters[0])
            && gainMacro.Parameters.Skip(1).All(value => value == 0);
    }

    public static bool IsFiniteOwnerTerminal(CandidateCombatEffectProgram program, int childDurationTenths)
    {
        if (!IsFiniteOwnerTerminalDefinition(program.Definition) || program.Gaps.Count != 0
            || childDurationTenths <= 0 || childDurationTenths != program.Definition.CandidatePeriodTenths
            || program.Once.Count != 2) return false;
        var resets = program.Once.OfType<CandidateEffectCooldownResetCommand>().ToArray();
        var gains = program.Once.OfType<CandidateEffectDestinyGainCommand>().ToArray();
        if (resets.Length != 1 || gains.Length != 1) return false;
        var reset = resets[0];
        var gain = gains[0];
        return reset is { RequiredProfessionMask: ClassMask, ClearDestinyReleaseGate: false, Skills.Count: > 0 }
            && reset.Skills.Distinct().Count() == reset.Skills.Count
            && gain is { Gain: > 0 and <= CandidateCombatEffectRuntime.MaximumDestiny }
            && gain.MaximumLifetimeTenths == childDurationTenths
            && program.Definition.Macros.Any(macro => macro.SourceSlot == reset.SourceSlot && macro.Kind == 3037)
            && program.Definition.Macros.Any(macro => macro.SourceSlot == gain.SourceSlot && macro.Kind == 3036
                && macro.Command!.Parameters[0] == gain.Gain)
            && program.Conditions.Count == 0 && program.Start.Count == 0 && program.BasicAttributes.Count == 0
            && program.End.Count == 0 && program.EventProgram is null && program.PeriodicCommands.Count == 0
            && program.PeriodicHealth.Count == 0 && program.Movement.Count == 0 && program.Controls.Count == 0
            && program.AttributeOverrides.Count == 0 && program.SpellGroups.Count == 0 && program.Forms.Count == 0
            && program.Rides.Count == 0 && program.Shields.Count == 0 && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0
            && program.SkillBlocks.Count == 0 && program.ActorConditions.Count == 0 && program.PetModifiers.Count == 0
            && program.SpellHits.Count == 0 && program.GeneratedStart.Count == 0 && program.GrantedSkills.Count == 0
            && program.SwappedSkills.Count == 0 && program.LimitedSkillGrants.Count == 0;
    }
}
