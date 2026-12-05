namespace Impact.Server.Domain;

public static class CandidatePlayerMovement
{
    // V15 CCharFormula::Movement97F9F0, normal unmounted branch, only
    // AttrMovement p1/p3; p2 selects the minimum active fixed percentage,
    // bypassing ordinary rate/total additions (V15 97F9F0).
    public static float Speed(float baseSpeed, float percentagePoints, float totalPercentagePoints = 0, float? fixedPercentage = null)
    {
        if (!float.IsFinite(baseSpeed) || baseSpeed <= 0 || !float.IsFinite(percentagePoints) || !float.IsFinite(totalPercentagePoints))
            throw new InvalidDataException("Unqualified movement baseline or contribution.");
        if (fixedPercentage is { } fixedRate)
        {
            if (!float.IsFinite(fixedRate) || fixedRate is <= 0 or > 1000)
                throw new InvalidDataException("Unqualified fixed movement contribution.");
            return baseSpeed * Math.Clamp(fixedRate, 50f, 9999f) / 100f;
        }
        var rate = Math.Clamp(100f + percentagePoints, 50f, 9999f) / 100f;
        rate = Math.Min(rate, 10f);
        return baseSpeed * Math.Clamp(rate * (100f + totalPercentagePoints) / 100f, 0.5f, 50f);
    }
}
