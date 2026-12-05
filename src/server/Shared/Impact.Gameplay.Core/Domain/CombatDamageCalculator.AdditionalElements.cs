namespace Impact.Server.Domain;

public static partial class CombatDamageCalculator
{
    private static (CombatDamageAttributes? Source, CombatDamageAttributes? Target, CombatElementSelection? Selection)
        SelectAdditionalElements(short primary, CombatDamageAttributes? source, CombatDamageAttributes? target)
    {
        var outgoing = source is null ? default : CombatAdditionalElementSnapshot.Read(source.Snapshot).Outgoing;
        var recipient = target is null ? default : CombatAdditionalElementSnapshot.Read(target.Snapshot).Recipient;
        if (outgoing.IsEmpty && recipient.IsEmpty) return (source, target, null);
        var attacks = CombatElementSet.Single(primary).Union(outgoing);
        // Preserve the existing2164 split: immutable target identity selects
        // against-target conditions, active override selects same-element.
        // Added2162 memberships participate in both, without erasing either.
        if (source is null || source.Context.TargetAttribute is not { } template)
            throw new InvalidDataException("additional-element-target-baseline-unavailable");
        var actual = CombatElementSet.Single(template);
        if (target is not null && target.Snapshot.Channels.TryGetValue("buff.attribute-override", out var attribute))
        {
            if (attribute.Value != Math.Truncate(attribute.Value) || attribute.Value is < 0 or > 6
                || attribute.Rule.Merge != AttributeMerge.Latest)
                throw new InvalidDataException("additional-element-target-override-unqualified");
            actual = CombatElementSet.Single((int)attribute.Value);
        }
        actual = actual.Union(recipient);
        var against = CombatElementSet.Single(template).Union(recipient);
        var resistance = actual;
        if (PerceivedTargetAttribute(source) is { } perceived)
            against = resistance = CombatElementSet.Single(perceived);
        source = source with { Context = source.Context with { SkillElements = attacks, TargetAttributes = against } };
        if (target is not null) target = target with { Context = target.Context with { SkillElements = attacks } };
        return (source, target, new(attacks, actual, against, resistance, CombatAdditionalElementSnapshot.Provenance));
    }

    internal static (CandidatePlayerSkillDamageInputs Inputs, CombatDamageAttributes? Source, CombatDamageAttributes? Target)
        PrepareAdditionalElementInputs(CandidatePlayerSkillDamageInputs inputs,
            CombatDamageAttributes? source, CombatDamageAttributes? target)
    {
        var selected = SelectAdditionalElements(inputs.Attribute, source, target);
        return (ApplyAdditionalElementSelection(inputs, selected.Selection, selected.Source), selected.Source, selected.Target);
    }

    private static CandidatePlayerSkillDamageInputs ApplyAdditionalElementSelection(
        CandidatePlayerSkillDamageInputs spell, CombatElementSelection? selection, CombatDamageAttributes? source)
    {
        if (selection is null) return spell;
        var baseline = spell.ElementModifiers
            ?? throw new InvalidDataException("additional-element-damage-baseline-unavailable");
        return spell with
        {
            ElementSelection = selection,
            ElementModifiers = baseline with
            {
                AdditionalElementalIdentity = (selection.Attacks.Mask & 0x7e) != 0,
                WeaponMatchesSpellElement = AdditionalWeaponMatches(selection, source),
                TargetMatchesSpellElement = (selection.Attacks.Mask & 0x7e & selection.ResistanceTarget.Mask) != 0,
                Provenance = baseline.Provenance + "; " + selection.Provenance
            }
        };
    }

    private static bool AdditionalWeaponMatches(CombatElementSelection selection, CombatDamageAttributes? source)
    {
        if (source?.Snapshot.Core?.Biology is not null) return false;
        if (source?.Snapshot.Core is not { MainWeaponElement: <= 6 } core)
            throw new InvalidDataException("additional-element-weapon-identity-owner-unavailable");
        return core.MainWeaponElement is >= 1 and <= 6 && selection.Attacks.Contains(core.MainWeaponElement.Value);
    }

    // Explicit local candidate reuses the ordinary skill identity baseline
    // already supplied by scene producers. Skill-only rate channels stay out
    // of physical melee; no extra hit, formula branch or RNG is introduced.
    private static int ApplyAttackElementIdentity(int damage, CombatElementSelection? selection,
        CombatDamageAttributes? source, bool againstAlreadyConsumed)
    {
        if (selection is null || damage <= 0) return damage;
        short against = source is not null && !againstAlreadyConsumed ? ReadRole(source, CombatAttributeRole.AgainstTargetRate) : (short)0;
        var modifiers = new CandidatePlayerSkillElementModifiers(AdditionalWeaponMatches(selection, source), 20,
            0, against, against == 0 ? (short)0 : ReadLimit(source!, "combat.against-target-element.rate-limit"),
            0, 0, 0, (selection.Attacks.Mask & 0x7e & selection.ResistanceTarget.Mask) != 0,
            25, 0, 0, selection.Provenance + "; explicit ordinary identity20/25 baseline")
            { AdditionalElementalIdentity = (selection.Attacks.Mask & 0x7e) != 0 };
        return CandidatePlayerSkillElementDamage.Apply(damage, 0, modifiers);
    }
}
