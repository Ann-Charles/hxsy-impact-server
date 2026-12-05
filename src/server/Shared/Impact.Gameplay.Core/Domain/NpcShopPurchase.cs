namespace Impact.Server.Domain;

// The context is created from a server-selected dialogue option, never from C56923.
public sealed record NpcShopContext(uint ActorId, uint BiologyId, Guid ActorIncarnation,
    ScenePlayerLease PlayerLease, SceneInstanceKey Scene, ushort StoreId, string ShopType)
{
    public bool Matches(SharedSceneObservation observation, bool visible, ScenePlayerLease lease,
        SceneInstanceKey scene, Guid incarnation) => MatchesBinding(lease, scene, incarnation)
        && NpcInteractionState.ValidateTarget(observation, ActorId, visible, BiologyId) is not null;
    public bool Matches(SharedSceneActor player, SharedSceneActor? target, bool visible, ScenePlayerLease lease,
        SceneInstanceKey scene, Guid incarnation) => MatchesBinding(lease, scene, incarnation)
        && NpcInteractionState.ValidateTarget(player, target, ActorId, visible, BiologyId) is not null;
    private bool MatchesBinding(ScenePlayerLease lease, SceneInstanceKey scene, Guid incarnation)
        => PlayerLease == lease && Scene == scene && ActorIncarnation != Guid.Empty && ActorIncarnation == incarnation;
}

public readonly record struct NpcShopBuyRequest(ushort Index, ushort Number, byte Mode);

public static class NpcShopPurchasePricing
{
    // One quote algorithm for the qualified ordinary-store definition. Native
    // NUMBER is stack quantity, never the Store row's default multiplier.
    public static (int Quantity, long GoldSpent) Quote(NpcShopGoodsDefinition goods, ItemDefinition definition,
        NpcShopBuyRequest request)
    {
        if (request.Index != goods.NativeIndex || definition.Id != goods.TemplateId)
            throw new NpcShopPurchaseException(NpcShopPurchaseError.UnknownGoods);
        if (request.Mode != 0) throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidMode);
        if (request.Number == 0) throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidQuantity);
        if (goods.PriceType != 1 || goods.UnsupportedReason is not null)
            throw new NpcShopPurchaseException(NpcShopPurchaseError.UnsupportedGoods);
        var quantity = goods.RawStack > 1 ? request.Number : 1;
        if (goods.RawStack > 1 && quantity > goods.RawStack || quantity > definition.MaxStack)
            throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidQuantity);
        var rounded = MathF.Floor(goods.BasePrice + 0.5f);
        if (!float.IsFinite(rounded) || rounded < 1 || rounded > int.MaxValue)
            throw new NpcShopPurchaseException(NpcShopPurchaseError.UnsupportedGoods);
        var spent = checked((long)rounded * quantity);
        if (spent > int.MaxValue) throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidQuantity);
        return (quantity, spent);
    }
}

public sealed record ItemQualityComboCandidate(uint ReferenceId, ushort UniqueKey, int Weight);

// AttributeMax is inclusive; ComboRatioMaxExclusive follows the separate native
// combo roll. Empty canonical pools are valid and produce empty combo slots.
public sealed record NpcShopEquipmentCreationPolicy(ushort QualityCode, byte AttributeMin, byte AttributeMax,
    IReadOnlyList<ItemQualityComboCandidate> Category0, IReadOnlyList<ItemQualityComboCandidate> Category1,
    byte ComboRatioMin, byte ComboRatioMaxExclusive)
{
    public byte Category0DrawCount { get; init; } = 1;
    public byte Category1DrawCount { get; init; } = 3;
}

public sealed record NpcShopGoodsDefinition(ushort NativeIndex, int OriginalSlot, uint TemplateId,
    ushort DefaultQuantity, ushort RawStack, uint PriceType, float BasePrice, ulong SourceFlags,
    int ItemType, bool PlainInstance, string? UnsupportedReason, string SourceTable, int SourceRow)
{
    public NpcShopEquipmentCreationPolicy? EquipmentCreationPolicy { get; init; }
    public ushort? CostumeQualityCode { get; init; }
    // Fixed non-ordinary families retain template quality without equipment rolls.
    public ushort? FixedQualityCode { get; init; }
}

public sealed record NpcShopDefinition(ushort StoreId, uint Field3Unknown,
    IReadOnlyList<NpcShopGoodsDefinition> Goods, bool NativeIndicesResolved, IReadOnlyList<string> Issues);

public enum NpcShopPurchaseError
{
    InvalidContext, InvalidMode, InvalidQuantity, UnknownStore, UnresolvedIndices, UnknownGoods,
    UnsupportedGoods, InvalidProfile, NotEnoughGold, NotEnoughSpace
}

public sealed class NpcShopPurchaseException(NpcShopPurchaseError error)
    : Exception($"NPC shop purchase failed: {error}.")
{
    public NpcShopPurchaseError Error { get; } = error;
}

public sealed record NpcShopPurchaseReceipt(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, uint TemplateId, int Quantity, long GoldSpent);
