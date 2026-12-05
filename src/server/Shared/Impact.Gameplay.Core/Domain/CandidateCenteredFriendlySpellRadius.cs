namespace Impact.Server.Domain;

public static class CandidateCenteredFriendlySpellRadius
{
    // Current party-buff rows normally store their radius in original41. A
    // second current complete shape leaves41 empty and has only original40.
    // Mapping that positive source distance to the centered party radius is
    // an explicit local business candidate, not a field semantic promotion.
    public static bool TrySelect(CurrentTargetedSkillDefinition definition, out float radius)
    {
        radius = 0;
        if (definition.TargetMode != 3 || definition.AreaShapeMode != 0 || definition.Damage.Attribute != 7
            || definition.RawFields.Count != 87 || !float.IsFinite(definition.AreaShapeExtent)
            || definition.AreaShapeExtent < 0) return false;
        if (definition.AreaShapeExtent > 0)
        { radius = definition.AreaShapeExtent; return true; }
        if (definition.RawFields[40].Length != 0 || definition.RawFields[39].Length == 0
            || !float.IsFinite(definition.MaximumRange) || definition.MaximumRange <= 0) return false;
        radius = definition.MaximumRange;
        return true;
    }
}
