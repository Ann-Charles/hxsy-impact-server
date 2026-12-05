using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

// Catalog/contract cases registered for the concentrated phase. No developer
// feature delivery invokes this test or writes PG data.
internal static class CurrencyItemCatalogTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index);
        var catalog = new ClientItemUseCatalog(resources);
        foreach (var (id,key) in new (uint,ushort)[] { (40335,9),(40673,21),(40847,22),(42098,25),(43365,26),(43366,27) })
        {
            var normal = catalog.Plan(id,ItemUseRequestKind.Normal);
            var batch = catalog.Plan(id,ItemUseRequestKind.Batch);
            Require(normal.Route == ItemUseRoute.PersonalCurrency && batch.Route == ItemUseRoute.PersonalCurrency
                && normal.Currency!.CurrencyAwards.Single().CurrencyKey == key
                && normal.Currency.CurrencyAwards.Single().Amount == 1 && normal.Currency.AllowsBatch,
                "Mall coin coupon lost its source-qualified effect, real key or quantity path.");
        }
        var divine = catalog.Plan(40440,ItemUseRequestKind.Normal).Currency;
        Require(divine is { CastTenths:10,AllowsBatch:false } && divine.CurrencyAwards.Single() == new ItemCurrencyAward(11,20000,200000)
            && !catalog.Plan(40440,ItemUseRequestKind.Batch).Supported,
            "Plain divine points must keep their one-second cast and cannot enter the quantity selector.");
        var golden = catalog.Plan(41103,ItemUseRequestKind.Normal).Currency;
        Require(golden is {CastTenths:10} && golden.CurrencyAwards.Single() == new ItemCurrencyAward(18,10000,200000),
            "Golden divine balance was replaced by ordinary divine points or an accumulated-score macro.");
        var housing = catalog.Plan(40623,ItemUseRequestKind.Normal).Currency;
        Require(housing is {MaximumStack:1,CooldownMilliseconds:1000,AllowsBatch:false}
            && housing.CooldownKey == (0x80000000u|40623) && !catalog.Plan(40623,ItemUseRequestKind.Batch).Supported,
            "Single-use currency coupon lost its own-item cooldown or incorrectly enabled batch use.");
        Require(catalog.LookupBatch(40205).Definition is { AllowsBatch: false } lp
            && lp.CurrencyAwards.Single() == new ItemCurrencyAward(3, 10, 99999),
            "LP coupon lost its real character ledger or incorrectly enabled the quantity selector.");
        foreach (var (id, key) in new (uint, ushort)[] { (13561, 11), (40313, 11), (17560, 18), (40577, 18) })
            Require(catalog.LookupBatch(id).Definition is { DivinePointAccumulation: not null } crystal
                && crystal.CurrencyAwards.Single().CurrencyKey == key
                && crystal.CurrencyAwards.Single().AccumulatesDivinePoints,
                "DKP crystal lost its ordinary/golden branch or was downgraded to a plain coupon.");
        Require(catalog.LookupBatch(65011).UnsupportedReason == "server-account-wallet-producer-unavailable",
            "Unknown server-account wallet was guessed into a character currency key.");
        Require(CurrentCurrencies.Get(21)!.SupportsFixedItemAward && !CurrentCurrencies.Get(21)!.SupportsQuestReward
            && !CurrentCurrencies.Get(5)!.SupportsFixedItemAward && !CurrentCurrencies.Get(102)!.SupportsFixedItemAward
            && !CurrentCurrencies.Get(201)!.SupportsFixedItemAward,
            "Item capability widened quest rewards, guild currency or XP ownership.");
        return Task.CompletedTask;
    }
    private static void Require(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
}
