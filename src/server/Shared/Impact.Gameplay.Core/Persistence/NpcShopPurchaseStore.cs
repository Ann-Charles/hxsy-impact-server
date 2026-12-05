using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// V15 coin1 ordinary BuyItems flow; current fields and IDs are mapped independently.
// Strict fallback commits first. Online Preview reuses the same definition and creation rules; its owner saves asynchronously.
public sealed class NpcShopPurchaseStore(BusinessDatabaseTarget databasePath, InventoryStore inventory,
    Func<ushort, NpcShopDefinition?> stores)
{
    public NpcShopPurchaseReceipt Purchase(long accountId, long characterId, NpcShopContext context,
        NpcShopBuyRequest request)
    {
        var (goods, definition, quantity, spent) = Resolve(context, request);

        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction();
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var rawProfile = ReadProfile(connection, transaction, characterId);
        var profile = JsonSerializer.Deserialize<CharacterInitialProfile>(rawProfile)
            ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidProfile);
        profile = CharacterCurrencyStore.Hydrate(connection, transaction, characterId, profile);
        if (profile.CurrentHp == 0) Reject(NpcShopPurchaseError.InvalidProfile);
        // RequiredLevel belongs to equip/use. V15 BuyItems does not impose it on purchasing;
        // the current ShopWnd gives a confirmation dialogue for unmet item requirements.
        var gold = profile.ExtendedProperties.GetValueOrDefault((ushort)1);
        if (gold > int.MaxValue) Reject(NpcShopPurchaseError.InvalidProfile);
        if (gold < (ulong)spent) Reject(NpcShopPurchaseError.NotEnoughGold);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        InventorySnapshot after;
        var prototype = CreatePrototype(definition, characterId, goods);

        try { after = inventory.AddItems(connection, transaction, characterId, quantity, prototype, before); }
        catch (InventoryOperationException error) when (error.Error is InventoryError.StackFull or InventoryError.UnknownContainer)
        { throw new NpcShopPurchaseException(NpcShopPurchaseError.NotEnoughSpace); }
        var balance = CharacterCurrencyStore.DebitKnownBalance(connection, transaction, characterId, 1, gold, checked((ulong)spent));
        var committed = WithGold(profile, balance);
        transaction.Commit();
        return new(before, after, committed, goods.TemplateId, quantity, spent);
    }

    public NpcShopPurchaseReceipt Preview(CharacterAssetSnapshot state, long characterId, NpcShopContext context,
        NpcShopBuyRequest request, uint liveHp, Func<long> allocate, Func<int, int>? randomBelow = null)
    {
        var (goods, definition, quantity, spent) = Resolve(context, request);
        if (liveHp == 0) Reject(NpcShopPurchaseError.InvalidProfile);
        var gold = state.Profile.ExtendedProperties.GetValueOrDefault((ushort)1);
        if (gold > int.MaxValue) Reject(NpcShopPurchaseError.InvalidProfile);
        if (gold < (ulong)spent) Reject(NpcShopPurchaseError.NotEnoughGold);
        var prototype = CreatePrototype(definition, characterId, goods, randomBelow);
        try
        {
            var plan = InventoryDeliveryPlanner.Plan(state.Inventory, definition, quantity, prototype, inventory.GetDefinition, allocate);
            return new(state.Inventory, plan.After, WithGold(state.Profile, CharacterCurrencyStore.PreviewDebit(gold, (ulong)spent)),
                goods.TemplateId, quantity, spent);
        }
        catch (InventoryOperationException error) when (error.Error is InventoryError.StackFull or InventoryError.UnknownContainer)
        { throw new NpcShopPurchaseException(NpcShopPurchaseError.NotEnoughSpace); }
    }

    private (NpcShopGoodsDefinition Goods, ItemDefinition Definition, int Quantity, long Spent) Resolve(
        NpcShopContext context, NpcShopBuyRequest request)
    {
        if (context.ActorId == 0 || context.BiologyId == 0 || context.StoreId == 0
            || context.ActorIncarnation == Guid.Empty || context.PlayerLease.Token == Guid.Empty
            || context.ShopType is not ("item_shop" or "equipment_shop")) Reject(NpcShopPurchaseError.InvalidContext);
        if (request.Mode != 0) Reject(NpcShopPurchaseError.InvalidMode);
        if (request.Number == 0) Reject(NpcShopPurchaseError.InvalidQuantity);
        var shop = stores(context.StoreId) ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.UnknownStore);
        if (shop.StoreId != context.StoreId) Reject(NpcShopPurchaseError.UnknownStore);
        if (!shop.NativeIndicesResolved) Reject(NpcShopPurchaseError.UnresolvedIndices);
        var goods = shop.Goods.SingleOrDefault(value => value.NativeIndex == request.Index)
            ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.UnknownGoods);
        if (goods.UnsupportedReason is not null || (!goods.PlainInstance && goods.EquipmentCreationPolicy is null
            && goods.CostumeQualityCode is null && goods.FixedQualityCode is null) || goods.PriceType != 1)
            Reject(NpcShopPurchaseError.UnsupportedGoods);
        var definition = inventory.GetDefinition(goods.TemplateId)
            ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.UnknownGoods);
        // V15 stackable: NUMBER is the item quantity, never a multiplier of Store defaultQuantity.
        // Nonstackable purchase creates exactly one instance for one unit price.
        var quote = NpcShopPurchasePricing.Quote(goods, definition, request);
        return (goods, definition, quote.Quantity, quote.GoldSpent);
    }

    private static InventoryItem CreatePrototype(ItemDefinition definition, long characterId, NpcShopGoodsDefinition goods,
        Func<int, int>? randomBelow = null)
    {
        var prototype = InventoryItemFactory.CreateBase(definition, characterId);
        if (goods.EquipmentCreationPolicy is { } policy)
            prototype = CandidateNpcEquipmentCreation.Create(prototype, policy, randomBelow);
        else if ((goods.CostumeQualityCode ?? goods.FixedQualityCode) is { } fixedQuality)
            // V15 BuyItems retains the template quality. RandPlusParameter returns
            // zero outside ordinary equipment; no combo flag means four empty slots.
            prototype = prototype with
            {
                QualityCode = fixedQuality,
                AttributeQuality = default(ItemAttributeQuality),
                QualityCombos = default(ItemQualityCombos)
            };
        return prototype;
    }

    private static CharacterInitialProfile WithGold(CharacterInitialProfile profile, ulong balance)
    {
        var balances = new Dictionary<ushort, ulong>(profile.ExtendedProperties) { [1] = balance };
        return profile with { ExtendedProperties = new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, ulong>(balances) };
    }

    private static string ReadProfile(BusinessConnection connection, BusinessTransaction transaction, long characterId)
    {
        using var command = Command(connection, transaction, characterId,
            "SELECT profile_json FROM character_profile_snapshots WHERE character_id=@character;");
        return command.ExecuteScalar() as string
            ?? throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidProfile);
    }

    private static BusinessCommand Command(BusinessConnection connection, BusinessTransaction transaction, long characterId, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("@character", characterId);
        return command;
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Reject(NpcShopPurchaseError error) => throw new NpcShopPurchaseException(error);
}
