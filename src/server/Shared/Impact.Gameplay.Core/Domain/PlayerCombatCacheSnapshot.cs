using System.Diagnostics.CodeAnalysis;

namespace Impact.Server.Domain;

// Current .58 S8825 writes PlayerData+36/+40; EquipmentWnd reads these as
// signed Defence/Dodge. This copies the persisted local baseline, not the
// unimplemented native equipment/effect attribute calculation.
public sealed record PlayerCombatCacheSnapshot
{
    public const string ClientSha256 = "2800d548e6ad9c4a2e71bc1ace97c1c0585b6962c4cf28fd598cb1a1ba843247";
    public const string SupportedProfileProvenance = "Impact58ObservedLevelOneClass4";

    private PlayerCombatCacheSnapshot(ushort level, uint defenceRaw, uint dodgeRaw, string profileProvenance,
        PlayerEquipmentAttributeBaseline? attributeBaseline)
    {
        Level = level;
        DefenceRaw = defenceRaw;
        DodgeRaw = dodgeRaw;
        ProfileProvenance = profileProvenance;
        AttributeBaseline = attributeBaseline;
    }

    public ushort Level { get; }
    public uint DefenceRaw { get; }
    public uint DodgeRaw { get; }
    public int Defence => checked((int)DefenceRaw);
    public int Dodge => checked((int)DodgeRaw);
    public string ProfileProvenance { get; }
    public PlayerEquipmentAttributeBaseline? AttributeBaseline { get; }

    public static bool TryCreate(CharacterInitialProfile profile,
        [NotNullWhen(true)] out PlayerCombatCacheSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(profile);
        snapshot = null;
        // Other classes/levels require an explicit captured baseline.
        // A signed-negative wire value is unknown, not a silently clamped zero.
        if (!(profile.ClassMask == 4 && profile.Level == 1 && profile.Provenance == SupportedProfileProvenance)
            && !PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile))
            return false;
        if (profile.EquipmentAttributeBaseline is not null
            && !PlayerEquipmentAttributeBaseline.HasQualifiedCapturedBaseline(profile))
            return false;
        if (profile.DerivedField36 > int.MaxValue || profile.DerivedField40 > int.MaxValue)
            return false;
        snapshot = new(profile.Level, profile.DerivedField36, profile.DerivedField40, profile.Provenance,
            profile.EquipmentAttributeBaseline);
        return true;
    }

    public static bool TryCreate(CharacterInitialProfile profile, PlayerEquipmentAttributeBaseline baseline,
        [NotNullWhen(true)] out PlayerCombatCacheSnapshot? snapshot)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(baseline);
        return TryCreate(profile with { EquipmentAttributeBaseline = baseline }, out snapshot);
    }

    // ValidLevel is a separately qualified server input. Never infer it from
    // Level, packet sentinels or cache availability.
    public CandidateOrdinaryMeleeTarget ToCandidateTarget(short serverValidatedValidLevel)
    {
        if (serverValidatedValidLevel is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(serverValidatedValidLevel));
        return new(checked((byte)Level), serverValidatedValidLevel, Defence, Dodge);
    }
}
