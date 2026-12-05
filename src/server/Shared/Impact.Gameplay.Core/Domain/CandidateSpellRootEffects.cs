namespace Impact.Server.Domain;

// Impact .58 parser 1411EC750: original64 is BYTE+560, original65
// is DWORD+564. V15 AA2350 sign-extends the probability byte; 982110
// consumes the duration DWORD as an int. Those consumers are candidates.
public sealed record CurrentSpellRootEffectFields(byte ProbabilityByte, uint DurationBits, string Provenance)
{
    public sbyte CandidateProbabilityPercent => unchecked((sbyte)ProbabilityByte);
    public int CandidateDurationTenths => unchecked((int)DurationBits);
}

// A complete owner must explicitly provide known zero when no adjustment
// exists. Player's per-spell addition precedes spell-group kind3 addition.
public sealed record CandidateSpellRootDurationModifiers(int? SpellAdditionTenths, int? GroupAdditionTenths,
    string Provenance)
{
    public double Multiplier { get; init; } = 1;
    public IReadOnlyDictionary<ushort, int> GroupAdditions { get; init; } = new Dictionary<ushort, int>();
}

public static class CandidateSpellRootDuration
{
    public static int Resolve(CurrentSpellRootEffectFields fields, CandidateSpellRootDurationModifiers modifiers)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(modifiers);
        if (string.IsNullOrWhiteSpace(fields.Provenance) || string.IsNullOrWhiteSpace(modifiers.Provenance)
            || modifiers.SpellAdditionTenths is not { } spell || modifiers.GroupAdditionTenths is not { } group)
            throw new InvalidDataException("spell-root-duration-owner-unavailable");
        // Native adds DWORD registers without a clamp or sentinel exception.
        var result = unchecked(fields.CandidateDurationTenths + spell + group);
        if (!double.IsFinite(modifiers.Multiplier) || modifiers.Multiplier < 0)
            throw new InvalidDataException("spell-root-duration-multiplier-unavailable");
        return result < 0 ? result : checked((int)(result * modifiers.Multiplier));
    }
}

// Known template/type exclusion and CanCastTarget/result admission occur before the roll;
// kind2's player-state refusal follows a successful roll (V15 A99B00).
// Adapters must independently map the current conditions, not copy V15 bits.
public sealed record CandidateSpellRootEffectEligibility(bool BeforeRollEligible, bool AfterRollEligible,
    string Provenance);
public sealed record CandidateSpellRootEffectAdmission(CandidateSpellRootEffectEligibility Eligibility,
    sbyte ProbabilityPercent, string Provenance)
{
    // Capture owner inputs now; resolve only after admission and probability,
    // at the native SpellDuration phase. Refused effects need no duration read.
    public CandidateSpellRootDurationModifiers? DurationModifiers { get; init; }
}

public static class CandidatePlayerSpellEffectRoots
{
    // V15 CheckCanCast selects SSpellReference; Generate stores that exact
    // pointer at ISpell+18, and OnHit copies its first WORD to the effect level.
    // Impact's registered selection and current Formula row provide the
    // corresponding candidate reference level. Never use actor level or rank
    // supplied by a request, or an unregistered catalog preview.
    public static IReadOnlyList<CandidateCombatEffectApplication> CreateRegistered(
        CurrentTargetedSkillDefinition definition, CombatEffectEntity caster, CombatEffectEntity target,
        CandidateSpellRootDurationModifiers durationModifiers,
        IReadOnlyDictionary<uint, CandidateSpellRootEffectEligibility> eligibility,
        CandidateEffectAttackContext? attackContext = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var selection = definition.RegisteredFormulaSelection;
        if (selection is null || selection.SkillId != definition.SkillId
            || selection.SkillKind != definition.Kind || definition.Kind is not (2 or 18) && !definition.IsSelfMovementUtility
                && !(definition.Kind == 4 && definition.EidolonCombo?.SkillId == definition.SkillId)
            || selection.FormulaKey == 0 || selection.FormulaKey != definition.FormulaKey
            || string.IsNullOrWhiteSpace(definition.SpellSha256)
            || string.IsNullOrWhiteSpace(definition.FormulaSha256)
            || selection.Modifiers is not { GlobalLevel: not null, SpellGroupLevel: not null, SkillKindLevel: not null }
            || string.IsNullOrWhiteSpace(selection.Modifiers.Provenance))
            throw new InvalidDataException("spell-root-registered-reference-unavailable");
        return Create(definition, caster, target, selection.FormulaKey, durationModifiers, eligibility, attackContext);
    }

    // Low-level adapter: the caller explicitly qualifies the selected reference
    // level. The historical masterLevel parameter name is retained for callers.
    public static IReadOnlyList<CandidateCombatEffectApplication> Create(CurrentTargetedSkillDefinition definition,
        CombatEffectEntity caster, CombatEffectEntity target, ushort masterLevel,
        CandidateSpellRootDurationModifiers durationModifiers,
        IReadOnlyDictionary<uint, CandidateSpellRootEffectEligibility> eligibility,
        CandidateEffectAttackContext? attackContext = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(eligibility);
        var ids = definition.EffectIds.Count != 0 ? definition.EffectIds
            : definition.EnchantId != 0 ? new[] { definition.EnchantId } : Array.Empty<uint>();
        if (!ids.Any(id => id != 0)) return Array.Empty<CandidateCombatEffectApplication>();
        var fields = definition.RootEffects ?? throw new InvalidDataException("current-spell-root-fields-unavailable");
        if (masterLevel == 0) throw new InvalidDataException("spell-root-master-level-unavailable");
        ArgumentNullException.ThrowIfNull(durationModifiers);
        durationModifiers = durationModifiers with { GroupAdditionTenths = checked(durationModifiers.GroupAdditionTenths!.Value
            + durationModifiers.GroupAdditions.GetValueOrDefault(definition.SpellGroup)) };
        var roots = new List<CandidateCombatEffectApplication>();
        foreach (var id in ids)
        {
            if (id == 0) continue;
            if (!eligibility.TryGetValue(id, out var gate) || gate is null || string.IsNullOrWhiteSpace(gate.Provenance))
                throw new InvalidDataException("spell-root-admission-owner-unavailable");
            roots.Add(new(id, caster, target, masterLevel, 1, fields.CandidateDurationTenths)
            { SpellSource = definition, AttackContext = attackContext,
                RootAdmission = new(gate, fields.CandidateProbabilityPercent, fields.Provenance)
                { DurationModifiers = durationModifiers } });
        }
        return Array.AsReadOnly(roots.ToArray());
    }
}
