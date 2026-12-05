namespace Impact.Server.Domain;

// V15 985E60/986890 inputs. Each value is supplied by an independently mapped
// equipment/effect owner; a missing owner is never an implicit empty array.
public sealed record CandidatePlayerSkillElementModifiers(bool WeaponMatchesSpellElement,
    float MatchingWeaponBonusPercent, short SelfSpellElementRate,
    short AttackAgainstTargetElementRate, short AttackAgainstTargetElementLimit,
    short TargetSpellElementRate, short AttackAgainstTargetElementFixed,
    short TargetSpellElementFixed, bool TargetMatchesSpellElement,
    float MatchingTargetReductionPercent, short SpellElementCriticalRate,
    short SpellElementCriticalDamagePercent, string Provenance)
{
    public bool AdditionalElementalIdentity { get; init; }
}

// Compose an already qualified baseline with the actual effect contribution
// ledger. Target element and the received-side minimum/clamp branch are inputs
// supplied by the current owner; neither is guessed from the spell's element.
public static class CandidateCombatEffectElementComposition
{
    // V15 985E60's against-target selector and 986890's biology attribute
    // matcher are independent. An override changes only the latter here;
    // the former must come from its separately mapped target definition.
    public static CandidatePlayerSkillElementModifiers ComposeWithTargetAttribute(short spellElement,
        byte? attackAgainstTargetElement, CurrentBiologyAttributeInputs templates, CandidateEffectAttributeSnapshot attribute,
        CandidatePlayerSkillElementModifiers baseline, CandidateEffectElementSnapshot source,
        CandidateEffectElementSnapshot target, bool receivedRateIsAdditive, string provenance)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(baseline);
        if (attackAgainstTargetElement is not { } against)
            throw new InvalidDataException("attack-against-target-element-owner-unavailable");
        if (!attribute.Qualified) throw new InvalidDataException("effect-target-attribute-state-unqualified");
        var selection = attribute.Resolve(templates);
        if (!selection.Qualified) throw new InvalidDataException(selection.Gap ?? "effect-target-attribute-unavailable");
        var code = checked((byte)selection.Code!.Value);
        var composed = Compose(spellElement, against,
            baseline with { TargetMatchesSpellElement = spellElement is >= 1 and <= 6 && code == spellElement },
            source, target, receivedRateIsAdditive, provenance);
        return composed with { Provenance = composed.Provenance + "; " + attribute.Provenance };
    }

    public static CandidatePlayerSkillElementModifiers Compose(short spellElement, byte targetElement,
        CandidatePlayerSkillElementModifiers baseline, CandidateEffectElementSnapshot source,
        CandidateEffectElementSnapshot target, bool receivedRateIsAdditive, string provenance)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        CandidatePlayerSkillElementDamage.Validate(spellElement, baseline);
        if (spellElement is < 0 or > 6 || targetElement > 6 || !receivedRateIsAdditive
            || string.IsNullOrWhiteSpace(baseline.Provenance) || string.IsNullOrWhiteSpace(provenance))
            throw new ArgumentException("Current element identities and an explicitly qualified additive received-rate baseline are required.");
        var element = checked((byte)spellElement);
        return baseline with
        {
            SelfSpellElementRate = Add(baseline.SelfSpellElementRate, source.Get(CandidateEffectElementField.SelfSpellRate, element)),
            AttackAgainstTargetElementRate = Add(baseline.AttackAgainstTargetElementRate, source.Get(CandidateEffectElementField.AttackAgainstElementRate, targetElement)),
            TargetSpellElementRate = Add(baseline.TargetSpellElementRate, target.Get(CandidateEffectElementField.ReceivedSpellRate, element)),
            SpellElementCriticalRate = Add(baseline.SpellElementCriticalRate, source.Get(CandidateEffectElementField.CriticalRate, element)),
            SpellElementCriticalDamagePercent = Add(baseline.SpellElementCriticalDamagePercent, source.Get(CandidateEffectElementField.CriticalDamage, element)),
            Provenance = baseline.Provenance + "; " + provenance
        };
    }

    private static short Add(short baseline, short contribution) => unchecked((short)(baseline + contribution));
}

public static class CandidatePlayerSkillElementDamage
{
    public static void Validate(short spellElement, CandidatePlayerSkillElementModifiers inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (spellElement is < 0 or > 6 || string.IsNullOrWhiteSpace(inputs.Provenance)
            || !float.IsFinite(inputs.MatchingWeaponBonusPercent)
            || !float.IsFinite(inputs.MatchingTargetReductionPercent))
            throw new ArgumentException("Explicit current element identity and qualified finite modifier inputs are required.");
    }

    public static int Apply(int damage, short spellElement, CandidatePlayerSkillElementModifiers inputs)
    {
        Validate(spellElement, inputs);
        var elemental = spellElement is >= 1 and <= 6 || inputs.AdditionalElementalIdentity;
        float value = damage;
        if (elemental)
        {
            if (inputs.WeaponMatchesSpellElement)
                value = value * inputs.MatchingWeaponBonusPercent / 100f + value;
            value = (float)inputs.SelfSpellElementRate * value / 100f + value;
        }
        var against = Math.Min(inputs.AttackAgainstTargetElementRate, inputs.AttackAgainstTargetElementLimit);
        var received = elemental ? inputs.TargetSpellElementRate : 0;
        float extra = against != 0 || received != 0 ? (float)(against + received) * value / 100f : 0f;
        value = extra + value;
        value += inputs.AttackAgainstTargetElementFixed;
        if (elemental) value += inputs.TargetSpellElementFixed;
        var adjusted = Round(value);
        // 986890 rounds the amount removed, not the remaining damage. Keep it
        // separate from 985E60's final rounding and the caller's minimum roll.
        if (elemental && inputs.TargetMatchesSpellElement)
            adjusted = checked(adjusted - Round((float)adjusted * inputs.MatchingTargetReductionPercent / 100f));
        return adjusted;
    }

    private static int Round(float value)
        => CombatDamageMath.Round(value);
}
