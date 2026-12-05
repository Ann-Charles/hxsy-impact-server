namespace Impact.Server.Domain;

// Pre-equipment input, supplied independently of yesterday's derived profile.
// A local candidate must carry its own profile identity and evidence; resource
// presence or a fallback Create() profile is not a qualified class-growth input.
public sealed record PlayerEquipmentAttributeBaseline(uint ClassMask, ushort Level,
    EquipmentAttributeValues CoreAttributes, int SecondaryAttackCore,
    float CriticalDamagePercent, float HitRatePercent, float HealingPercent,
    ushort UnarmedAttackIntervalTenths, string AcceptedProfileProvenance, string Provenance)
{
    // Source identity shared by the legacy level-one and explicit normal-growth policies.
    public const string LevelOneCandidateSourceSha256 = "371a155dde61327d3ce93eaa08d9b7750c1eeb8dd4ba2b0cc2634136cbcfc51d";
    public const string FallbackProfileProvenance = "LocalFallbackUnverifiedClass";
    public const string LevelGrowthProfileProvenance = "LocalImpact58NormalLevelGrowthV1";
    public const string LevelGrowthCandidatePolicy = "Impact58NormalLevelGrowthV1";

    public bool IsLocalCandidate { get; init; }
    public string SourceTable { get; init; } = "";
    public uint SourceClientId { get; init; }
    public string SourceSha256 { get; init; } = "";
    public string SourceColumns { get; init; } = "";
    public bool InitializeFallbackHealth { get; init; }
    public string CandidatePolicy { get; init; } = "";

    public static bool HasQualifiedCapturedBaseline(CharacterInitialProfile profile)
    {
        if (profile.EquipmentAttributeBaseline is not { } baseline) return false;
        try { baseline.ValidateFor(profile); return true; }
        catch (InvalidDataException) { return false; }
    }

    public void ValidateFor(CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (ClassMask == 0 || ClassMask > 0x100000 || (ClassMask & (ClassMask - 1)) != 0
            || ClassMask != profile.ClassMask || Level is < 1 or > 100 || Level != profile.Level
            || string.IsNullOrWhiteSpace(AcceptedProfileProvenance)
            || AcceptedProfileProvenance != profile.Provenance || string.IsNullOrWhiteSpace(Provenance)
            || CoreAttributes is null || CoreAttributes.Attack is < 0 or > 99999999
            || SecondaryAttackCore is < 0 or > 99999999
            || CoreAttributes.Critical is < 0 or > 99999 || CoreAttributes.Speed is < 0 or > 99999
            || CoreAttributes.MaxHp is < 1 or > 99999999 || CoreAttributes.Defence < 0 || CoreAttributes.Dodge < 0
            || !Integral(CriticalDamagePercent, 100, 300) || !Integral(HitRatePercent, 0, 75)
            || !float.IsFinite(HealingPercent) || HealingPercent < 0 || UnarmedAttackIntervalTenths < 5
            || (IsLocalCandidate && (SourceTable != "C_Level.ini"
                || SourceSha256 != LevelOneCandidateSourceSha256
                || SourceColumns != "4..9" || !QualifiedCandidateIdentity())))
            throw new InvalidDataException("The supplied pre-equipment attribute baseline is not qualified for this profile.");
    }

    private bool QualifiedCandidateIdentity() =>
        (SourceClientId == 1 && Level == 1 && ClassMask != 4 && CandidatePolicy == ""
            && AcceptedProfileProvenance == FallbackProfileProvenance)
        || (SourceClientId == Level && Level is >= 2 and <= 100
            && CandidatePolicy == LevelGrowthCandidatePolicy
            && AcceptedProfileProvenance == LevelGrowthProfileProvenance);

    private static bool Integral(float value, float minimum, float maximum) =>
        float.IsFinite(value) && value >= minimum && value <= maximum && MathF.Truncate(value) == value;
}
