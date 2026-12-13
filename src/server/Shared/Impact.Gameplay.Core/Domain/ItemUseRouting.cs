namespace Impact.Server.Domain;

[Flags]
public enum ItemUseFamily
{
    None = 0, EffectGraph = 1, PersonalCurrency = 2, RewardContainer = 4,
    OptionalRewardContainer = 8, NativeSubsystem = 16, WeaponClassReset = 32
}

public enum ItemUseRequestKind { Normal, Batch }
public enum ItemUseRoute { Unsupported, HpRecovery, PersonalCurrency, TargetTool, RewardContainer, SelfEvent, WeaponClassReset, SelfBuff, NativeWindow }

// Bit1's nonconsumption behavior is a V15 candidate mapped onto the current
// static flags field. It is independent of effect lifetime and item cooldown.
public enum ItemUseConsumption { ConsumeOne, ReusableCandidate }

public sealed record ItemUseEffectInspection(uint EffectId, IReadOnlyList<uint> MacroKinds,
    string DurationRaw, string? Diagnostic);

public sealed record ItemUseInspection(uint ItemId, string Source, int SourceRow, uint ItemType,
    ulong StaticFlags, uint TargetMode, uint CastTimeRaw, uint CooldownUnitRaw,
    uint CooldownValueRaw, ushort CooldownGroup, int StackLimit,
    ItemUseConsumption Consumption, ItemUseFamily Families,
    IReadOnlyList<ItemUseEffectInspection> Effects, IReadOnlyList<string> ControlParametersRaw,
    string? Diagnostic)
{
    public bool HasUseFlag => (StaticFlags & 1) != 0;
}

public sealed record ItemUsePlan(ItemUseRoute Route, ItemUseDefinition? Recovery,
    ItemBatchUseDefinition? Currency, string? Diagnostic)
{
    public TargetToolDefinition? TargetTool { get; init; }
    public SelfEventItemDefinition? SelfEvent { get; init; }
    public ItemRewardContainerDefinition? RewardContainer { get; init; }
    public WeaponClassResetDefinition? WeaponClassReset { get; init; }
    public uint? NativeWindow { get; init; }
    public bool Supported => Route != ItemUseRoute.Unsupported;
}

// Current type57, self-use effect macro9002/2. Only the mapped secondary
// selector is admitted; the legacy type9002 item branch is not a data source.
public sealed record WeaponClassResetDefinition(uint ItemId, byte RequiredLevel,
    byte MaximumLevel, uint ClassMask, int MaximumStack);
