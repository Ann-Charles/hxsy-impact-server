namespace Impact.Server.Domain;

// V15 ZoneServer 988910 candidate. Feeding increments are separate from combat base stats.
public static class EidolonScore
{
    public static uint Calculate(ushort level, byte star, EquipmentAttributeValues feeding)
    {
        if (level is 0 or > 127 || star is < 1 or > 4 ||
            new[] { feeding.Attack, feeding.MaxHp, feeding.Critical, feeding.Speed, feeding.Defence, feeding.Dodge }.Any(v => v < 0))
            throw new InvalidDataException("Unqualified eidolon level, star or feeding attributes.");
        long attributes = (long)feeding.Attack + feeding.MaxHp + 3L *
            (feeding.Critical + (long)feeding.Speed + feeding.Defence + feeding.Dodge);
        // V15 Reset9A79C0 initializes evolution rank1 and six feeding values0.
        float basis = attributes + (level * level + 100f);
        if (!float.IsFinite(basis) || basis >= int.MaxValue)
            throw new InvalidDataException("Eidolon score exceeds the native signed intermediate.");
        return checked((uint)((star + 2L) * (int)basis));
    }
}
