namespace Impact.Server.Domain;

/// <summary>A current-client fixed, immediate currency award, with its C_Parameter limit.</summary>
public sealed record ItemCurrencyAward(ushort CurrencyKey, uint Amount, uint MaximumBalance)
{
    public bool AccumulatesDivinePoints { get; init; }
}

/// <summary>
/// Fixed coin-map self-use definitions; C5016 accepts only AllowsBatch.
/// Each source item awards the entire effect list; unsupported mixed lists produce no definition.
/// </summary>
public sealed record ItemBatchUseDefinition(uint ItemId, byte RequiredLevel, uint ClassMask,
    int MaximumStack, IReadOnlyList<ItemCurrencyAward> CurrencyAwards)
{
    public ushort CastTenths { get; init; }
    public uint CooldownKey { get; init; }
    public int CooldownMilliseconds { get; init; }
    public DivinePointAccumulationDefinition? DivinePointAccumulation { get; init; }
    public bool AllowsBatch => MaximumStack > 1 && CastTenths == 0 && CooldownMilliseconds == 0;
}

public sealed record ItemBatchUseLookupResult(uint ItemId, ItemBatchUseDefinition? Definition,
    string? UnsupportedReason)
{
    public bool Supported => Definition is not null;
}

/// <summary>An absolute, durably committed extended-property balance, suitable for S30580.</summary>
public sealed record ItemCurrencyBalance(ushort CurrencyKey, ulong Before, ulong After);
