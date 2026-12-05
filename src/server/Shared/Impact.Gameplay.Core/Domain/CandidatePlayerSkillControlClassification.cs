namespace Impact.Server.Domain;

// Current C_Spell column29 is already mapped as definition.Kind. This is a
// V15 candidate business rule, not a current wire enum or an element/physical
// damage classification. Native kind2 generates hurt flags8 (InitHurtType),
// and CheckCanCast checks NoMagic for flags&0x68 before NoKungfu for flags4.
// Impact kind18 is not in that native mapping; retain an unknown qualifier.
public static class CandidatePlayerSkillControlClassification
{
    public static ScenePlayerSkillControlQualification? Resolve(CurrentTargetedSkillDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Kind == 2 && definition.RawFields.Count == 87 && definition.RawFields[28] == "2"
            && !string.IsNullOrWhiteSpace(definition.SpellSha256) ? new(CandidateSpellControlKind.Magic,
            $"Impact C_Spell col29/definition+356 kind2 ({definition.SpellSha256}); "
            + "V15 ZoneServer 363784bd kind2 InitHurtType A99670 -> flags8, CheckCanCast 5EE759/5EEB61 candidate") : null;
    }
}
