namespace Impact.Server.Domain;

public enum ExperienceRewardKind { Character, WeaponExpert }
public enum ExperienceRewardSource { Direct, Monster, Quest }

// Frozen by the award owner before publication. Base is the original source
// amount, not an already multiplied grant or the post-level-up XP remainder.
public sealed record ExperienceRewardBreakdown(ExperienceRewardKind Kind, ExperienceRewardSource Source,
    ulong BaseExperience, int RuntimeBasisPoints, int AttributeBonusBasisPoints,
    ulong ExpectedExperience, ulong CreditedExperience)
{
    public decimal TotalMultiplier => RuntimeBasisPoints / 10000m * (10000m + AttributeBonusBasisPoints) / 10000m;
    public ulong DiscardedExperience => checked(ExpectedExperience - CreditedExperience);
    public ExperienceRewardBreakdown Credit(ulong credited) => credited <= ExpectedExperience
        ? this with { CreditedExperience = credited }
        : throw new InvalidDataException("Experience credit exceeds its frozen calculated reward.");
}
