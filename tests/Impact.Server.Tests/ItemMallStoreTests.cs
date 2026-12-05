using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ItemMallStoreTests
{
    internal static async Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "mall.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("mall-test");
        var other = characters.GetOrCreateLocalAccount("mall-other");
        var character = characters.Create(account, 0, "商城事务", 4, []);
        var second = characters.Create(account, 1, "商城满包", 4, []);
        var foreign = characters.Create(other, 0, "商城隔离", 4, []);
        ItemDefinition? Define(uint id) => id switch
        {
            1001 => new(id, 5, 0, null, null, "Synthetic potion"),
            1002 => new(id, 1, 100, 2, null, "Synthetic equipment") { WireUsesDurability = true },
            _ => null
        };
        var inventory = new InventoryStore(path, Define);
        inventory.EnsureInitial(account, character.Id, "mall", [new(0, 5)], [new(0, 0, 1001, 4, Field58: 1)]);
        inventory.EnsureInitial(account, second.Id, "mall", [new(0, 2)],
            [new(0, 0, 1001, 4, Field58: 1), new(0, 1, 1002, 1)]);
        inventory.EnsureInitial(other, foreign.Id, "mall", [new(0, 5)], []);
        var catalog = new ItemMallCatalog(2, [new(101, 1, 1001, 1, 5), new(101, 2, 1002, 1, 50)]);
        var mall = new ItemMallStore(path, inventory, catalog, 100);
        Require(mall.GetBalance(account) == new ItemMallBalance(100, 0), "Initial local credits differ");
        var request = new ItemMallPurchaseRequest(101, 1, 8, 2);
        Require(mall.Purchase(account, character.Id, request).Balance.Primary == 60, "Purchase did not debit once");
        Require(inventory.Get(account, character.Id).Items.Single().Quantity == 4, "Purchase delivered before claim");
        var delivery = mall.Pending(account).Single();
        Require(delivery.TemplateId == 1001 && delivery.Quantity == 8 && mall.Pending(other).Count == 0,
            "Pending orders leaked or changed quantity");
        Require(new ItemMallStore(path, inventory, catalog, 100).GetBalance(account).Primary == 60,
            "Re-login reissued local test credits");
        Require(mall.Purchase(account, character.Id, request with { Version = 1 }).Status == 99 &&
            mall.Purchase(account, character.Id, request with { Category = 109, Position = 2 }).Status == 99 &&
            mall.Purchase(account, character.Id, request with { Position = 99 }).Status == 99 &&
            mall.Purchase(account, character.Id, request with { Quantity = 0 }).Status == 99 &&
            mall.Purchase(account, character.Id, request with { HasGiftFields = true }).Status == 99,
            "Forged/stale/gift requests were accepted");
        Require(mall.Purchase(account, character.Id, request with { Quantity = 13 }).Status == 1,
            "Insufficient balance was accepted");
        Expect<InvalidDataException>(() => mall.Purchase(other, character.Id, request));
        Expect<InvalidDataException>(() => mall.Claim(other, character.Id, delivery.Id));
        Require(mall.Claim(other, foreign.Id, delivery.Id).Status == 99, "Foreign order was claimed");
        var fullBefore = inventory.Get(account, second.Id);
        Require(mall.Claim(account, second.Id, delivery.Id).Status == 25, "Full bag claim was not rejected");
        Require(inventory.Get(account, second.Id).Items.SequenceEqual(fullBefore.Items) && mall.Pending(account).Count == 1,
            "Full bag failure committed a partial merge or consumed the order");
        var claims = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            mall.Claim(account, character.Id, delivery.Id))));
        Require(claims.Count(c => c.Status == 0) == 1 && mall.Pending(account).Count == 0,
            "Concurrent/replayed claims delivered multiple times");
        var after = inventory.Get(account, character.Id);
        Require(after.Items.Sum(i => i.Quantity) == 12 && after.Items.All(i => i.Quantity <= 5),
            "Claim did not merge/split according to stack limit");
        Require(mall.Claim(account, character.Id, delivery.Id).Status == 99, "Repeated claim succeeded");
        // Twelve simultaneous buys cost exactly 60; the remainder must fail without overdraft or extra orders.
        var purchases = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() =>
            mall.Purchase(account, character.Id, request with { Quantity = 1 }))));
        Require(purchases.Count(p => p.Status == 0) == 12 && mall.GetBalance(account).Primary == 0 &&
            mall.Pending(account).Count == 12, "Concurrent purchases overspent or lost orders");
        Require(new ItemMallStore(path, inventory, catalog, 100).Pending(account).Count == 12 &&
            mall.GetBalance(account).Primary == 0, "Orders or exhausted balance did not persist");
        var cached = mall.Pending(account);
        Require(cached.Select(d => d.Id).SequenceEqual(cached.Select(d => d.Id).OrderDescending()),
            "Native pending cache requires newest-first ordering.");
        Require(mall.Pending(account, new(9, cached[^1].Cursor, cached[0].Cursor)).Count == 0 &&
            mall.Pending(account, new(1, cached[^2].Cursor, cached[0].Cursor)).Single() == cached[^1] &&
            mall.Pending(account, new(1, cached[^1].Cursor, cached[1].Cursor)).Single() == cached[0] &&
            mall.Pending(account, new(21, cached[0].Cursor, cached[^1].Cursor)).Count == 0 &&
            mall.Pending(account, new(21, "untrusted", cached[0].Cursor)).Count == 0,
            "Incremental cursors duplicated cached rows or crossed a local query boundary");
        // Reproduce real .58 behaviour: after two buys the client sends tail=older, head=newer.
        // Each subsequent success must become visible on its first incremental query, without reopening.
        var continuousAccount = characters.GetOrCreateLocalAccount("mall-continuous");
        var continuousCharacter = characters.Create(continuousAccount, 0, "商城连续购买", 4, []);
        var clientCache = new List<ItemMallDelivery>();
        for (var index = 0; index < 8; index++)
        {
            Require(mall.Purchase(continuousAccount, continuousCharacter.Id, request with { Quantity = 1 }).Status == 0,
                "Continuous purchase failed before its native pending query.");
            var query = new ItemMallReceivableRequest((ushort)(21 - clientCache.Count),
                clientCache.Count == 0 ? "" : clientCache[^1].Cursor,
                clientCache.Count == 0 ? "" : clientCache[0].Cursor);
            var incoming = mall.Pending(continuousAccount, query);
            Require(incoming.Count == 1 && clientCache.All(row => row.Id != incoming[0].Id),
                "A successful purchase disappeared behind reversed cache cursors or duplicated an old row.");
            clientCache.InsertRange(0, incoming);
            Require(mall.Pending(continuousAccount, new((ushort)(21 - clientCache.Count),
                clientCache[^1].Cursor, clientCache[0].Cursor)).Count == 0,
                "An unchanged native cache received already-displayed rows again.");
        }
        Require(clientCache.Count == 8 && mall.Pending(continuousAccount).SequenceEqual(clientCache)
            && mall.GetBalance(continuousAccount).Primary == 60,
            "Continuous list sync changed orders, quantities or purchase debits.");
        Require(mall.Pending(continuousAccount, new(1, clientCache[2].Cursor, clientCache[1].Cursor))
            .Single() == clientCache[0], "Mixed older/newer delta did not put newest deliveries first.");
        // The UI displays at most twenty pending entries; reject a twenty-first buy before debit.
        var rich = new ItemMallStore(path, inventory, catalog, 1000);
        for (var index = 0; index < 20; index++)
            Require(rich.Purchase(other, foreign.Id, request with { Quantity = 1 }).Status == 0, "Pending limit rejected early");
        var cappedBalance = rich.GetBalance(other);
        Require(rich.Purchase(other, foreign.Id, request with { Quantity = 1 }).Status == 99 &&
            rich.GetBalance(other) == cappedBalance && rich.Pending(other).Count == 20,
            "Pending cap debited or created an undisplayed order");
        var durableAccount = characters.GetOrCreateLocalAccount("mall-durable");
        var durableCharacter = characters.Create(durableAccount, 0, "商城耐久", 4, []);
        inventory.EnsureInitial(durableAccount, durableCharacter.Id, "mall-durable", [new(0, 2)], []);
        Require(mall.Purchase(durableAccount, durableCharacter.Id, new(101, 2, 1, 2)).Status == 0,
            "Durable mall purchase failed");
        var durableOrder = mall.Pending(durableAccount).Single();
        Require(mall.Claim(durableAccount, durableCharacter.Id, durableOrder.Id).Status == 0 &&
            inventory.Get(durableAccount, durableCharacter.Id).Items.Single() is { Durability: 100, Field58: 100 },
            "Mall delivery did not persist both current and maximum durability");
        // A schema-2 deployment upgrades in place and preserves characters/inventory, without seeding wallets yet.
        var legacyPath = Path.Combine(directory, "mall-schema2.db");
        using (var source = new SqliteConnection($"Data Source={path}"))
        using (var destination = new SqliteConnection($"Data Source={legacyPath}"))
        {
            source.Open(); destination.Open(); source.BackupDatabase(destination);
            MigrationTestSupport.RemoveModulesAfterVersion6(destination);
            using var downgrade = destination.CreateCommand();
            downgrade.CommandText = "DROP TABLE local_account_credentials; DROP TABLE character_item_recoveries; DROP TABLE character_item_cooldowns; DROP TABLE character_quests; DROP TABLE item_mall_orders; DROP TABLE item_mall_wallets; PRAGMA user_version=2;";
            downgrade.ExecuteNonQuery();
        }
        var legacy = new CharacterStore(legacyPath);
        legacy.Initialize(); legacy.Initialize();
        Require(legacy.List(account).Select(c => c.Id).SequenceEqual(characters.List(account).Select(c => c.Id)) &&
            new InventoryStore(legacyPath, Define).Get(account, character.Id).Items.SequenceEqual(after.Items),
            "Mall migration changed existing characters or inventory");
        Require(new ItemMallStore(legacyPath, new InventoryStore(legacyPath, Define), catalog, 100)
            .GetBalance(account).Primary == 100, "Schema-2 wallet migration did not seed once on first use");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }
}
