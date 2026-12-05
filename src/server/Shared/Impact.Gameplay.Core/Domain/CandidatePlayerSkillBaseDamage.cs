namespace Impact.Server.Domain;

// Values belong to the pre-inaccuracy stage, distinct from the post-defence
// element rates/fixed values in CandidatePlayerSkillElementModifiers.
// Null represents an unavailable owner input, never a known zero.
public sealed record CandidatePlayerSkillBaseDamageModifiers(ushort AttributeSelector,
    int? SelectedBaseAbility, int? SpellGroupFlat, int? SpellElementFlat, string Provenance);

public static class CandidatePlayerSkillBaseDamage
{
    public static void Validate(CandidatePlayerSkillDamageInputs spell,
        CandidatePlayerSkillBaseDamageModifiers modifiers)
    {
        ArgumentNullException.ThrowIfNull(spell);
        ArgumentNullException.ThrowIfNull(modifiers);
        if (string.IsNullOrWhiteSpace(modifiers.Provenance)
            || modifiers.AttributeSelector != spell.AttrPlus || spell.AttrPlus > 6
            || modifiers.SpellGroupFlat is null
            || spell.Attribute is >= 1 and <= 6 && modifiers.SpellElementFlat is null
            || spell.Attribute is not (>= 1 and <= 6) && modifiers.SpellElementFlat is not (null or 0)
            || spell.AttrPlus is >= 2 and <= 6 && modifiers.SelectedBaseAbility is null
            || modifiers.SelectedBaseAbility is < 0 or > 99999999
            || spell.AttrPlus is 0 or 1 && modifiers.SelectedBaseAbility is not null)
            throw new ArgumentException("Explicit selector, group and applicable element owner inputs are required.", nameof(modifiers));
    }

    public static float Apply(float damage, CandidatePlayerSkillAttacker attacker,
        CandidatePlayerSkillDamageInputs spell, CandidatePlayerSkillBaseDamageModifiers modifiers)
    {
        Validate(spell, modifiers);
        // V15 988024..98805A: selector1 reuses GetMagicDamage(spell), other
        // selectors call GetBaseAbility. Rate is movzx WORD, not signed16.
        if (spell.AttrPlus != 0)
        {
            float ability = spell.AttrPlus == 1 ? attacker.FinalMagicDamage : modifiers.SelectedBaseAbility!.Value;
            float product = spell.AttrPlusRate * ability;
            float addition = product / 100f;
            damage = addition + damage;
        }
        // V15 987F1D/987F36 adds group kind2, despite its misleading log text.
        // 987F55..987F8C then adds the spell's element fixed value (1..6).
        if (modifiers.SpellGroupFlat!.Value != 0) damage = modifiers.SpellGroupFlat.Value + damage;
        if (spell.Attribute is >= 1 and <= 6 && modifiers.SpellElementFlat!.Value != 0)
            damage = damage + modifiers.SpellElementFlat.Value;
        return damage;
    }
}
