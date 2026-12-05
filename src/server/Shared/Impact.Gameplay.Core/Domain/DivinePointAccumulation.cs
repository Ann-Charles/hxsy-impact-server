namespace Impact.Server.Domain;

public sealed record DivinePointTier(uint Threshold, ItemDefinition Reward, ushort Quantity);
public sealed record DivinePointAccumulationDefinition(IReadOnlyList<DivinePointTier> Tiers);
public sealed record DivinePointProgress(int Period, uint Points, byte AwardedTier)
{
    public static DivinePointProgress Empty { get; } = new(0, 0, 0);
    public void Validate()
    {
        if (Period == 0 ? Points != 0 || AwardedTier != 0
            : Period is < 197001 or > 999912 || Period % 100 is < 1 or > 12 || AwardedTier > 5)
            throw new InvalidDataException("divine-point-progress-invalid");
    }
}
public sealed record DivinePointAccumulationPlan(DivinePointProgress After, IReadOnlyList<DivinePointTier> Rewards);

public sealed record DivinePointAccumulationPolicy(bool PerCharacter = true, int ResetDay = 1,
    int ResetHour = 0, int ResetMinute = 0, int UtcOffsetMinutes = 480)
{
    public void Validate()
    {
        if (!PerCharacter || ResetDay is < 1 or > 25 || ResetHour is < 0 or > 23
            || ResetMinute is < 0 or > 59 || UtcOffsetMinutes is < -840 or > 840)
            throw new InvalidDataException("divine-point-policy-invalid-or-account-mode-unimplemented");
    }
}

// V15 AccumulateDKP9DF5E0 character mode: one shared normal/golden score,
// five thresholds, clamp at tier5 and award every newly crossed tier once.
// User's2026-10-16 local policy: per character, reset each month at01 00:00
// UTC+8. This reset policy is not inferred from an absent client parameter.
public static class CandidateDivinePointAccumulation
{
    public static int Period(long nowUtcMs, DivinePointAccumulationPolicy policy)
    {
        policy.Validate();
        var local = DateTimeOffset.FromUnixTimeMilliseconds(nowUtcMs).ToOffset(TimeSpan.FromMinutes(policy.UtcOffsetMinutes));
        var boundary = new DateTimeOffset(local.Year, local.Month, policy.ResetDay,
            policy.ResetHour, policy.ResetMinute, 0, local.Offset);
        if (local < boundary) local = local.AddMonths(-1);
        return checked(local.Year * 100 + local.Month);
    }

    public static void ValidateDefinition(DivinePointAccumulationDefinition definition)
    {
        if (definition.Tiers.Count != 5)
            throw new InvalidDataException("divine-point-accumulation-definition-invalid");
        uint last = 0;
        foreach (var tier in definition.Tiers)
        {
            if (tier.Threshold <= last || tier.Quantity == 0 || tier.Reward.Id == 0)
                throw new InvalidDataException("divine-point-tier-definition-invalid");
            last = tier.Threshold;
        }
    }

    public static DivinePointAccumulationPlan Plan(DivinePointProgress before, ulong requestedGain,
        long nowUtcMs, DivinePointAccumulationDefinition definition, DivinePointAccumulationPolicy policy)
    {
        before.Validate(); ValidateDefinition(definition);
        if (nowUtcMs < 0 || requestedGain == 0) throw new InvalidDataException("divine-point-gain-or-time-invalid");
        var last = definition.Tiers[^1].Threshold;
        var period = Period(nowUtcMs, policy);
        if (before.Period > period) throw new InvalidDataException("divine-point-period-moved-backwards");
        var current = before.Period == period ? before : new(period, 0, 0);
        if (current.Points > last || current.AwardedTier != definition.Tiers.Count(tier => tier.Threshold <= current.Points))
            throw new InvalidDataException("divine-point-progress-does-not-match-tier-table");
        var after = checked((uint)(current.Points + Math.Min(requestedGain, last - current.Points)));
        var crossed = definition.Tiers.Skip(current.AwardedTier).TakeWhile(tier => tier.Threshold <= after).ToArray();
        return new(new(period, after, checked((byte)(current.AwardedTier + crossed.Length))), Array.AsReadOnly(crossed));
    }
}
