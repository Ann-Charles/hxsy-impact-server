using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class NpcShopPurchaseTests
{
    internal static async Task Run()
    {
        var fixture = new Fixture(2);
        var initial = fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(0, 2, 0));
        Require(initial.Quantity == 2 && initial.GoldSpent == 2 && initial.Profile.Level == 1
            && initial.After.Items.Single().Quantity == 2, "Ordinary material purchase used required level or defaultQuantity as an entry gate/multiplier.");
        var merged = fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(0, 3, 0));
        Require(merged.After.Items.Single().Quantity == 5 && merged.After.Items.Single().InstanceId == initial.After.Items.Single().InstanceId,
            "Purchase did not merge into the compatible authoritative instance.");
        var single = fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(1, 9, 0));
        Require(single.Quantity == 1 && single.GoldSpent == 5 && single.After.Items.Single(item => item.TemplateId == 30711).Quantity == 1,
            "Nonstackable purchase did not preserve V15 single-instance/unit-price behavior.");
        Require(fixture.Scalar("SELECT balance FROM character_currency_balances WHERE ledger_kind=0 AND currency_key=1;") == 990
            && fixture.Scalar("SELECT json_extract(profile_json,'$.FutureShopTestField') FROM character_progress;") == 73,
            "Purchase lost coin consistency or an unrelated future profile field.");
        var receipt = new PacketReader(NpcInteractionPackets.BuyComplete());
        Require(receipt.U16() == 49136, "Shop completion ID differs from the Impact registry."); receipt.End();
        var updates = InventoryPackets.Updates(single.Before, single.After, Define);
        Require(updates.Count == 1, "Purchase did not produce exactly the changed authoritative bag slot.");
        var before = fixture.Inventory.Get(fixture.Account, fixture.Character.Id);
        Reject(() => fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(0, 1000, 0)), NpcShopPurchaseError.InvalidQuantity);
        Reject(() => fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(0, 0, 0)), NpcShopPurchaseError.InvalidQuantity);
        Reject(() => fixture.Store.Purchase(fixture.Account, fixture.Character.Id, Context(), new(0, 1, 1)), NpcShopPurchaseError.InvalidMode);
        Require(fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.SequenceEqual(before.Items), "Invalid request mutated inventory.");

        var full = new Fixture(1, 995);
        Reject(() => full.Store.Purchase(full.Account, full.Character.Id, Context(), new(0, 10, 0)), NpcShopPurchaseError.NotEnoughSpace);
        Require(full.Inventory.Get(full.Account, full.Character.Id).Items.Single().Quantity == 995
            && full.Scalar("SELECT balance FROM character_currency_balances WHERE ledger_kind=0 AND currency_key=1;") == 1000,
            "Bag overflow did not roll back both a partial stack merge and coin balance.");

        var lastCoin = new Fixture(1, gold: 1);
        async Task<bool> BuyLast() => await Task.Run(() =>
        {
            try { lastCoin.Store.Purchase(lastCoin.Account, lastCoin.Character.Id, Context(), new(0, 1, 0)); return true; }
            catch (NpcShopPurchaseException error) when (error.Error == NpcShopPurchaseError.NotEnoughGold) { return false; }
        });
        Require((await Task.WhenAll(BuyLast(), BuyLast())).Count(ok => ok) == 1
            && lastCoin.Inventory.Get(lastCoin.Account, lastCoin.Character.Id).Items.Single().Quantity == 1,
            "Concurrent purchases duplicated the last coin.");
        CheckCurrentCatalog();
    }

    private static void CheckCurrentCatalog()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return;
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(path, game, index);
        var items = new ClientItemCatalog(new ClientDataCatalog(path, game, index), resources);
        var shop = new ClientNpcShopCatalog(resources, items).GetStore(151);
        Require(shop is { NativeIndicesResolved: true } && shop.Goods.Select(value => value.TemplateId).SequenceEqual(new uint[] { 30702, 30703, 30711 })
            && shop.Goods.All(value => value.UnsupportedReason is null && value.PlainInstance),
            "Current opened store151 did not retain all three purchasable native indices.");
        var equipment = new ClientNpcShopCatalog(resources, items).GetStore(514);
        Require(equipment is { NativeIndicesResolved: true } && equipment.Goods.Select(value => value.TemplateId)
            .SequenceEqual(new uint[] { 110183, 110177, 110178, 110179, 110180, 110181, 110184, 110182,
                110185, 110186, 110187, 110189, 110190, 110191, 110192, 110193, 110194, 110196 }),
            "Current store514 indices differ from the native global class-mask filter.");
    }

    private static NpcShopContext Context() => new(0x80001000, 10836, Guid.NewGuid(),
        new(1, Guid.NewGuid()), new("S002"), 151, "item_shop");

    private static ItemDefinition? Define(uint id) => id switch
    {
        30702 => new(id, 999, 0, null, null, "Material") { ItemType = 58, RequiredLevel = 8 },
        30711 => new(id, 1, 0, null, null, "Recipe") { ItemType = 57, RequiredLevel = 8 },
        _ => null
    };

    private sealed class Fixture
    {
        internal string Path { get; } = System.IO.Path.Combine("work", "tmp", "tests", "shop-" + Guid.NewGuid().ToString("N"), "business.db");
        internal long Account { get; }
        internal Character Character { get; }
        internal InventoryStore Inventory { get; }
        internal NpcShopPurchaseStore Store { get; }
        internal Fixture(ushort capacity, int quantity = 0, int gold = 1000)
        {
            var characters = new CharacterStore(Path); characters.Initialize();
            Account = characters.GetOrCreateLocalAccount("shop-test");
            Character = characters.Create(Account, 0, "商店测试", 4, new byte[32]);
            new CharacterProgressStore(Path).GetOrCreate(Character);
            using (var connection = new SqliteConnection($"Data Source={Path}"))
            {
                connection.Open(); using var command = connection.CreateCommand();
                command.CommandText = "UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureShopTestField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,$gold,0 FROM character_progress;";
                command.Parameters.AddWithValue("$gold", gold); command.ExecuteNonQuery();
            }
            Inventory = new(Path, Define);
            Inventory.EnsureInitial(Account, Character.Id, "shop-test", [new(0, capacity)],
                quantity == 0 ? [] : [new(0, 0, 30702, quantity, Field58: 1)]);
            Store = new(Path, Inventory, id => id == 151 ? new(151, 0,
                [new(0, 0, 30702, 7, 999, 1, 1, 8, 58, true, null, "test", 1),
                    new(1, 1, 30711, 1, 1, 1, 5, 8, 57, true, null, "test", 2)], true, []) : null);
        }
        internal long Scalar(string sql)
        {
            using var connection = new SqliteConnection($"Data Source={Path}"); connection.Open();
            using var command = connection.CreateCommand(); command.CommandText = sql; return (long)command.ExecuteScalar()!;
        }
    }

    private static void Reject(Action action, NpcShopPurchaseError error)
    {
        try { action(); } catch (NpcShopPurchaseException actual) when (actual.Error == error) { return; }
        throw new InvalidOperationException($"Expected shop failure {error}.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
