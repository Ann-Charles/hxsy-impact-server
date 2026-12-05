namespace Impact.Server.Domain;

// A current1999 link may name an unlearnable kind6 NPC spell. Its resolver
// requires the actual biology template and inherited effect reference; this
// command never grants a player input, learned skill or weapon capability.
public sealed record CandidateEffectGeneratedBiologySpellCommand(int Slot, ushort Skill,
    Func<uint, ushort, SceneMonsterSkillAction> Resolve,
    Func<SceneKnownEnchantState, PlayerBattleAttributeSnapshot?, CurrentUnmodifiedSpellSourceQualification?> QualifySource)
    : CandidateEffectOnceCommand(Slot)
{
    public bool NativeSecondFlag { get; init; }
    public string EffectSourceSha256 { get; init; } = "";
}

internal sealed class CandidateGeneratedBiologySpellCast(SceneMonsterSkillAction action,
    CombatEffectEntity caster, ScenePoint aim)
{
    internal SceneMonsterSkillAction Action { get; } = action;
    internal CombatEffectEntity Caster { get; } = caster;
    internal ScenePoint Aim { get; } = aim;
}

internal static class CandidateGeneratedBiologySpellCapabilities
{
    internal static void RequireDefinition(CurrentTargetedSkillDefinition spell)
    {
        if (spell.RawFields.Count != 87 || spell.Kind != 6 || spell.WeaponMask != 0 || spell.DefinitionFlags != 0
            || spell.TargetMode != 0 || spell.AreaShapeMode != 0 || spell.AnimationSelector == 0
            || !float.IsFinite(spell.AreaShapeExtent) || spell.AreaShapeExtent <= 0
            || !float.IsFinite(spell.MaximumRange) || spell.MaximumRange < 0
            || spell.AdditionalRootEffects is not null || spell.PairedChargeEffects is not null || spell.GroundField is not null
            || spell.Damage.Attribute is < 0 or > 6 || spell.Damage.AttackOffset < 0
            || spell.Damage.AttackOffset == 0 && spell.Damage.Damage == 0 || spell.Damage.AttrPlusRate != 0
            || spell.EffectIds.Distinct().Count() != spell.EffectIds.Count
            || spell.SpellSha256.Length != 64 || spell.FormulaSha256.Length != 64)
            throw new InvalidDataException("generated-biology-spell-current-centered-damage-shape-unqualified/" + spell.SkillId);
        // No held/projectile/repeat/linked/secondary or special-control owner is
        // acquired by this immediate1999 class. Retain unknown original values.
        int[] zeroColumns = [5, 6, 8, 19, 24, 32, 34, 35, 36, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53,
            66, 67, 68, 69, 70, 71, 72, 73, 74, 76, 80, 81, 82, 83, 84];
        foreach (var column in zeroColumns)
            if (spell.RawFields[column - 1] is not ("" or "0"))
                throw new InvalidDataException($"generated-biology-spell-original{column}-extra-control-unqualified/{spell.SkillId}");
        if (spell.EffectIds.Count != 0 && spell.RootEffects is not { CandidateProbabilityPercent: >= 1 and <= 100,
                CandidateDurationTenths: >= 0 and <= short.MaxValue })
            throw new InvalidDataException("generated-biology-spell-root-probability-or-duration-unqualified/" + spell.SkillId);
    }

    internal static bool IsCompletePureTargetRoot(CandidateCombatEffectProgram program, string sourceSha256)
        => sourceSha256.Length == 64 && program.Definition.SourceSha256 == sourceSha256
            && program.Definition.RawFields.Count == 63 && program.Definition.Kind is 1 or 2
            && !program.Definition.IsEventProjection && program.Definition.PeriodTenths == 0
            && program.Definition.EventMacroSlots.Count == 0 && program.Definition.EventKind == 0
            && program.Definition.EventProbability == 0 && program.Gaps.Count == 0 && program.EventProgram is null
            && program.PassiveSourceLifecycle is null
            && program.Start.Count == 0 && program.Once.Count == 0 && program.End.Count == 0
            && program.PeriodicCommands.Count == 0 && program.PeriodicHealth.Count == 0
            && program.Movement.Count == 0 && program.GeneratedStart.Count == 0 && program.Forms.Count == 0
            && program.Rides.Count == 0 && program.Shields.Count == 0 && program.DeathProtections.Count == 0
            && program.HealthFloors.Count == 0 && program.DamageTransfers.Count == 0 && program.LinearBlocks.Count == 0
            && program.SkillBlocks.Count == 0 && program.SpellHits.Count == 0 && program.SpellGroups.Count == 0
            && program.PetModifiers.Count == 0 && program.GrantedSkills.Count == 0 && program.SwappedSkills.Count == 0
            && program.LimitedSkillGrants.Count == 0;
}
