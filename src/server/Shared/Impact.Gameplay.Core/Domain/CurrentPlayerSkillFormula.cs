namespace Impact.Server.Domain;

// Impact .58 own-player 1407E14F0: SelfData+2196, group14 and kind0.
// Null is unavailable. These are distinct from cooldown or damage bonuses.
public sealed record CurrentPlayerSkillFormulaModifiers(int? GlobalLevel,
    short? SpellGroupLevel, short? SkillKindLevel, string Provenance)
{
    public IReadOnlyDictionary<ushort, int> WeaponGroupLevels { get; init; } = new Dictionary<ushort, int>();
}

public sealed record CurrentPlayerSkillFormulaSelection(ushort SkillId, ushort RegisteredRawValue,
    uint SkillKind, short SignedLevelBeforeFloor, ushort FormulaKey,
    CurrentPlayerSkillFormulaModifiers Modifiers);

// The complete current owner snapshot proves absence of these specific
// contributions; it does not qualify damage, cooldown, immunity or the graph.
public sealed record CurrentUnmodifiedSpellSourceQualification(SceneKnownEnchantState State,
    CurrentPlayerSkillFormulaModifiers Formula, CandidateSpellRootDurationModifiers Duration);

public static class CurrentPlayerSkillFormula
{
    public static bool TrySelect(PlayerSkillLearningAssessment registration,
        CurrentPlayerSkillFormulaModifiers? modifiers,
        out CurrentPlayerSkillFormulaSelection? selection, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(registration);
        selection = null;
        reason = "current-registered-skill-formula-inputs-unavailable";
        if (!registration.MeetsKnownConditions || registration.RegisteredRawValue is not { } raw
            || registration.Definition is not { } definition
            || definition.Kind is not (2 or 18) && definition is not { Kind: 13, ClassMask: 0, Targeting.TargetMode: 1 }
                && !(definition.Kind == 4 && definition.EidolonCombo?.SkillId == definition.SkillId)) return false;
        if (modifiers is not { GlobalLevel: not null, SpellGroupLevel: not null, SkillKindLevel: not null }
            || string.IsNullOrWhiteSpace(modifiers.Provenance)) return false;
        // Native add ax/add r12w at 1407E1845..184B, then signed jge at
        // 1407E184F..1856. Wrap to WORD before the signed minimum of one.
        var signed = unchecked((short)(raw + modifiers.GlobalLevel.Value
            + modifiers.SpellGroupLevel.Value + modifiers.SkillKindLevel.Value));
        var effective = Math.Max(1, (int)signed);
        if (definition.Kind is 2 or 18 && definition.ClassMask != 0 && modifiers.WeaponGroupLevels.Count != 0)
        {
            if (definition.SpellGroup is not { } group)
            { reason = "current-skill-level-group-source-unavailable"; return false; }
            var addition = modifiers.WeaponGroupLevels.GetValueOrDefault((ushort)0)
                + (group == 0 ? 0 : modifiers.WeaponGroupLevels.GetValueOrDefault(group));
            if (addition != 0) effective = checked((int)Math.Clamp((long)signed + addition, 1, 150));
        }
        selection = new(definition.SkillId, raw, definition.Kind, signed,
            checked((ushort)effective), modifiers);
        reason = null;
        return true;
    }
}
