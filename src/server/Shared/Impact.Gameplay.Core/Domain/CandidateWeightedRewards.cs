namespace Impact.Server.Domain;

// V15 GenerateDrop 0x4BFF50: one-based roll, strict upper_bound and an
// unawarded tail. Callers choose their documented draw-count policy.
public static class CandidateWeightedRewards
{
    public const long NormalDenominator = 100_000_000;

    public static int? Draw(IReadOnlyList<long> weights, Func<long, long> randomBelow)
    {
        long total = 0;
        foreach (var weight in weights)
        {
            if (weight < 0) throw new InvalidDataException("Negative reward weight.");
            total = checked(total + weight);
        }
        if (total == 0) return null;
        var range = Math.Max(total, NormalDenominator);
        var random = randomBelow(range);
        if (random < 0 || random >= range) throw new InvalidDataException("Reward random value is outside its range.");
        var roll = random + 1;
        long cumulative = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            cumulative += weights[i];
            if (cumulative > roll) return i;
        }
        return null;
    }
}
