namespace Impact.Server.Domain;

public sealed record StatPointAttributeContribution(int DamageBasisPoints, int HpBasisPoints,
    int Critical, int Speed, int Defence, int Dodge)
{
    public int Compose(int axis, int value, float percentage)
    {
        if (!float.IsFinite(percentage)) throw new InvalidDataException("Nonfinite basic attribute percentage.");
        percentage = Math.Max(-100f, percentage);
        var fixedPoints = axis switch { 1 => Critical, 2 => Speed, 4 => Defence, 5 => Dodge, _ => 0 };
        var basis = axis switch { 0 => DamageBasisPoints, 3 => HpBasisPoints, _ => 0 };
        if (basis == 0)
            return checked((int)MathF.Round((value + fixedPoints) * ((100f + percentage) / 100f), MidpointRounding.AwayFromZero));
        if (axis == 3)
        {
            var hundredths = (checked((long)value * (10000 + basis) * 1000) + 50000) / 100000;
            var rate = checked((int)MathF.Round((100f + percentage) * 100f, MidpointRounding.AwayFromZero));
            return checked((int)((checked(hundredths * 100 * rate) + 50000000) / 100000000));
        }
        return ComposeDamage(value, percentage, basis);
    }

    // Current native point coefficient is hundredths of a percent. Keep it before
    // the outer actor percentage and round once, including skill-specific rates.
    public static int ComposeDamage(int value, float percentage, int basisPoints)
    {
        if (!float.IsFinite(percentage)) throw new InvalidDataException("Nonfinite damage attribute percentage.");
        percentage = Math.Max(-100f, percentage);
        if (basisPoints == 0)
            return checked((int)MathF.Round(value * ((100f + percentage) / 100f), MidpointRounding.AwayFromZero));
        var rate = checked((int)MathF.Round((100f + percentage) * 100f, MidpointRounding.AwayFromZero));
        return checked((int)((checked((long)value * (10000 + basisPoints) * rate) + 50000000) / 100000000));
    }
}
