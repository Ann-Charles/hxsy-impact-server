namespace Impact.Server.Domain;

/// <summary>
/// A bounded local HP-over-time schedule resolved from a supported C_Enchant effect.
/// Tick timing is server policy; it does not execute unknown client effect families.
/// </summary>
public sealed record HpRecoveryEffect(uint EffectId, uint HpPerTick, int TickCount,
    int TickIntervalMilliseconds);

/// <summary>
/// A validated consumable definition. Unsupported or mixed effect lists must not produce one.
/// Item IDs and effect IDs are original client IDs, never reference-database row IDs.
/// </summary>
public sealed record ItemUseDefinition(uint ItemId, byte RequiredLevel, uint ClassMask,
    uint CooldownGroup, int CooldownMilliseconds, IReadOnlyList<HpRecoveryEffect> RecoveryEffects)
{
    public ItemUseConsumption Consumption { get; init; } = ItemUseConsumption.ConsumeOne;
}

/// <summary>A derived support marker; the original reference database remains immutable.</summary>
public sealed record ItemUseLookupResult(uint ItemId, ItemUseDefinition? Definition, string? UnsupportedReason)
{
    public bool Supported => Definition is not null;
}
