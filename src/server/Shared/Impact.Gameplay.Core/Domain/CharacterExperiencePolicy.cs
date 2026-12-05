namespace Impact.Server.Domain;

public sealed record CharacterExperienceAdvance(ushort Level, ulong Experience,
    ulong DiscardedExperience, bool LeveledUp, bool AtLevelCap);

// V15 GainExp A05970: one ordinary level per accepted grant, then clamp the remainder
// below the next threshold. Current thresholds/level keys come from Impact C_Level.
// Cap100 and one level per grant remain local policies. Operating XP multipliers
// are applied by the reward producers before this shared growth algorithm.
public static class CharacterExperiencePolicy
{
    public const ushort MaximumNormalLevel = 100;

    public static CharacterExperienceAdvance Advance(ushort level, ulong experience, ulong amount,
        Func<ushort, ulong> requiredExperience)
    {
        ArgumentNullException.ThrowIfNull(requiredExperience);
        if (level is < 1 or > MaximumNormalLevel || amount == 0 || amount > long.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(amount), "Expected a supported level and positive signed64 reward.");
        if (level == MaximumNormalLevel)
        {
            if (experience != 0) throw new InvalidDataException("A capped normal character must have zero remainder.");
            return new(level, 0, amount, false, true);
        }
        var required = requiredExperience(level);
        if (required == 0 || experience >= required)
            throw new InvalidDataException("The normal experience remainder or threshold is invalid.");
        var total = checked(experience + amount);
        if (total < required) return new(level, total, 0, false, false);
        var nextLevel = checked((ushort)(level + 1));
        var remainder = total - required;
        if (nextLevel == MaximumNormalLevel) return new(nextLevel, 0, remainder, true, true);
        var nextRequired = requiredExperience(nextLevel);
        if (nextRequired == 0) throw new InvalidDataException("The next normal level lacks an experience threshold.");
        var retained = Math.Min(remainder, nextRequired - 1);
        return new(nextLevel, retained, remainder - retained, true, false);
    }
}
