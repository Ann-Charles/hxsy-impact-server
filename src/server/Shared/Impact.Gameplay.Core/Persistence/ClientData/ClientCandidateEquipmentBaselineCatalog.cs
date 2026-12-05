using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// Explicit local normal-growth policy. Current C_Level six-axis UI inputs are mapped,
// but the full server growth composition and per-class contributions are unresolved.
// This candidate does not assert official naked or final character attributes.
public sealed class ClientCandidateEquipmentBaselineCatalog(ClientResourceCatalog resources)
{
    public const string FallbackProfileProvenance = PlayerEquipmentAttributeBaseline.FallbackProfileProvenance;
    public const string LevelSourceSha256 = PlayerEquipmentAttributeBaseline.LevelOneCandidateSourceSha256;
    private readonly ClientCharacterGrowthCatalog growth = new(resources);

    public PlayerEquipmentAttributeBaseline? GetBaseline(CharacterInitialProfile profile,
        PlayerEquipmentAttributeBaseline? observedLevelOne = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.ClassMask == 0 || profile.ClassMask > 0x100000
            || (profile.ClassMask & (profile.ClassMask - 1)) != 0)
            return null;
        bool initial = profile.ClassMask != 4 && profile.Level == 1 && profile.Provenance == FallbackProfileProvenance;
        bool upgraded = profile.Level is >= 2 and <= 100
            && profile.Provenance == PlayerEquipmentAttributeBaseline.LevelGrowthProfileProvenance;
        if (!initial && !upgraded) return null;
        var level = growth.GetDefinition(profile.Level);
        var core = level.Attributes;
        var secondary = core.Attack;
        float hitRate = 0, healing = 100;
        ushort unarmedInterval = 10;
        if (profile.ClassMask == 4)
        {
            if (observedLevelOne is null || observedLevelOne.IsLocalCandidate) return null;
            observedLevelOne.ValidateFor(CharacterInitialProfile.Create(4));
            var first = growth.GetDefinition(1).Attributes;
            var anchor = observedLevelOne.CoreAttributes;
            core = new(checked(anchor.Attack + core.Attack - first.Attack),
                checked(anchor.Critical + core.Critical - first.Critical),
                checked(anchor.Speed + core.Speed - first.Speed),
                checked(anchor.MaxHp + core.MaxHp - first.MaxHp),
                checked(anchor.Defence + core.Defence - first.Defence),
                checked(anchor.Dodge + core.Dodge - first.Dodge));
            secondary = checked(observedLevelOne.SecondaryAttackCore + level.Attributes.Attack - first.Attack);
            hitRate = observedLevelOne.HitRatePercent;
            healing = observedLevelOne.HealingPercent;
            unarmedInterval = observedLevelOne.UnarmedAttackIntervalTenths;
        }
        return new(profile.ClassMask, profile.Level, core, secondary,
            CharacterInitialProfile.BaseCriticalDamagePercent, hitRate, healing, unarmedInterval,
            profile.Provenance,
            "LocalCandidateLevelGrowthV1: current C_Level raw4..9; class4 uses calibrated level-one anchor plus source delta; "
            + "current six-axis level inputs mapped; official final class growth not confirmed")
        {
            IsLocalCandidate = true,
            SourceTable = "C_Level.ini",
            SourceClientId = profile.Level,
            SourceSha256 = LevelSourceSha256,
            SourceColumns = "4..9",
            InitializeFallbackHealth = initial,
            CandidatePolicy = upgraded ? PlayerEquipmentAttributeBaseline.LevelGrowthCandidatePolicy : ""
        };
    }
}
