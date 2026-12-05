namespace Impact.Server.Domain;

// Impact .58 source ordinals are mapped by parser 0x1411EC750 and SkillMainWnd.
// Field72 keeps its source name. Current own-player registration supplies the
// Formula base in 1407E14F0; CurrentPlayerSkillFormula applies its separate modifiers.
public sealed record PlayerSkillDefinition(ushort SkillId, string Name, uint Kind, ulong Flags,
    uint ClassMask, ushort MainRequiredLevel, ushort SubRequiredLevel,
    ushort Field72, ushort MasteryValue, SkillTargetingDefinition? Targeting = null)
{
    // Independent of target-field parsing: an unusable target input must not lose
    // the definition's source identity or make it appear learned/usable.
    public PlayerSkillSource? Source { get; init; }
    public EidolonComboBinding? EidolonCombo { get; init; }
    public ushort? SpellGroup => Source?.RawFields is { Count: 87 } fields
        ? fields[74].Length == 0 ? (ushort)0
            : ushort.TryParse(fields[74], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var group) ? group : null
        : null;
}

public sealed record PlayerSkillSource(string ClientKey, int SourceRow, string SourceTable,
    string SourceVersion, string SourceSha256, string ResourceHash, IReadOnlyList<string> RawFields);

public enum PlayerSkillWeaponSeat { Common, Main, Sub }

// RegisteredValues is an authoritative server snapshot. A value is preserved as
// raw u16; this layer never turns it into a combat level or Formula key.
// SubWeaponMask null means unknown, zero means explicitly no secondary weapon.
public sealed record PlayerSkillLearningContext(ushort Level, uint MainWeaponMask, uint? SubWeaponMask,
    IReadOnlyDictionary<ushort, ushort> RegisteredValues);

public enum PlayerSkillLearningStatus
{
    UnknownDefinition,
    NotRegistered,
    InvalidWeaponMask,
    SubWeaponStateUnavailable,
    OtherProfession,
    BelowRequiredLevel,
    KnownConditionsMet
}

// KnownConditionsMet covers only source existence, registration, weapon and
// level conditions. Runtime must still qualify shape/flags, effects, resources,
// targets and cast state; this result does not grant execution capability.
public sealed record PlayerSkillLearningAssessment(PlayerSkillDefinition? Definition,
    ushort? RegisteredRawValue, PlayerSkillWeaponSeat? Seat, ushort? RequiredLevel,
    PlayerSkillLearningStatus Status)
{
    public bool MeetsKnownConditions => Status == PlayerSkillLearningStatus.KnownConditionsMet;
}

// .58 column40 -> float+408 -> current target-distance consumer 0x1403C1950.
// This is the unmodified template input: current effects can override/add range,
// and client prediction does not prove the server's final cast acceptance rule.
public sealed record SkillTargetingDefinition(uint SourceTargetMode, uint TargetMode,
    float BaseMaximumRange, bool BaseMaximumRangeWasEmpty, float AreaShapeExtent, bool AreaShapeExtentWasEmpty,
    string ClientKey, int SourceRow, string SourceTable, string SourceVersion,
    string SourceSha256, string ResourceHash, IReadOnlyList<string> RawFields)
{
    public string Interpretation => "Current target mode normalization and base maximum-range input confirmed; warning geometry extent is shape-dependent; final server range and target inclusion remain separate policies.";
}

public sealed record SkillTargetingLoadIssue(ushort SkillId, string ClientKey, int SourceRow,
    int SourceColumn, string RawValue, string Detail);

public sealed record PlayerSkillClass(uint ClassMask, string Name,
    IReadOnlyList<PlayerSkillDefinition> Skills);
