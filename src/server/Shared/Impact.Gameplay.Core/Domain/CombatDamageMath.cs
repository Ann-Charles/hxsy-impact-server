namespace Impact.Server.Domain;

// Shared numeric primitives. Branch-specific evaluation order and strict
// hit/critical boundaries remain explicit in the internal formula strategies.
internal static class CombatDamageMath
{
    internal static float DefenceReduction(int defence, float demand, CandidatePlayerMeleeParameters parameters)
    {
        float ratio = defence / demand;
        if (ratio < 75f) return Math.Clamp(ratio, 0f, 75f);
        float overflow = (defence - demand * 75f) / (demand * MathF.Max(parameters.DefenceOverflowStep, 1f));
        return 75f + MathF.Min(parameters.DefenceOverflowCap, MathF.Max(0f, overflow));
    }

    internal static int Round(float value)
    {
        float rounded = MathF.Round(value, MidpointRounding.AwayFromZero);
        if (!float.IsFinite(rounded) || rounded < -2147483648f || rounded >= 2147483648f)
            throw new ArgumentOutOfRangeException(nameof(value), "Combat output does not fit native signed32.");
        return (int)rounded;
    }

    internal static int Draw(ICandidateOrdinaryMeleeRandom random, int bound)
    {
        if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
        int value = random.Next(bound);
        if (value < 0 || value >= bound) throw new InvalidOperationException("Server random result is outside its exclusive bound.");
        return value;
    }
}
