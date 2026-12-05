namespace Impact.Server.Domain;

// V15 988068 float32/truncate; 9876B8 int32 product/truncate division.
// Target kind18 executes after defence and before element/minimum/critical.
public static class CandidateSpellGroupDamage
{
    public static int Apply(int damage, int percentagePoints, bool biologyAttacker)
    {
        if (percentagePoints == 0) return damage;
        var factor = checked(100 + percentagePoints);
        if (biologyAttacker) return checked(damage * factor) / 100;
        float value = (float)damage * .01f * factor;
        if (!float.IsFinite(value) || value < int.MinValue || value >= 2147483648f)
            throw new InvalidDataException("spell-group-damage-domain-unavailable");
        return (int)value;
    }
}
