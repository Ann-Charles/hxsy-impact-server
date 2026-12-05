namespace Impact.Server.Domain;

public sealed record ItemContainerReward(uint ItemId, ushort Quantity, uint PropertyId,
    EquipmentGenerationDefinition? Equipment = null)
{
    // A qualified static reward uses the common base factory and bag planner.
    // Equipment retains its independent random generation for each instance.
    public ItemDefinition? StaticTemplate { get; init; }
}

// Business qualification precedes this plan. Draw uses the documented source
// strategy (static draw count remains a candidate); selection matches both IDs.
public sealed record ItemRewardContainerDefinition(uint ItemId, bool RequiresSelection,
    IReadOnlyList<ItemContainerReward> Rewards,
    Func<Func<long, long>, IReadOnlyList<ItemContainerReward>>? Draw,
    string Source);
