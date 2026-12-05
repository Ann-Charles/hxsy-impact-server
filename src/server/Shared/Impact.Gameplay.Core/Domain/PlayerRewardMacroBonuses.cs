namespace Impact.Server.Domain;

public static class PlayerRewardMacroBonuses
{
    public static ulong Experience(ulong basis, int runtimeBasisPoints, double bonusPercent)
        => Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Direct, basis, runtimeBasisPoints, bonusPercent).ExpectedExperience;

    public static ExperienceRewardBreakdown Describe(ExperienceRewardKind kind, ExperienceRewardSource source,
        ulong basis, int runtimeBasisPoints, double bonusPercent)
    {
        if (!double.IsFinite(bonusPercent)) throw new InvalidDataException("reward-experience-bonus-unqualified");
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(source)) throw new InvalidDataException("reward-experience-kind-unqualified");
        var bonus = checked((int)(Math.Max(-100, bonusPercent) * 100));
        var scaled = ServerRuntimePolicy.ScaleExperience(basis, runtimeBasisPoints);
        var amount = ServerRuntimePolicy.ScaleExperience(scaled, checked(10000 + bonus));
        return new(kind, source, basis, runtimeBasisPoints, bonus, amount, amount);
    }
}
