using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class InventoryConsumptionTests
{
    internal static Task Run()
    {
        using var temporary = new SqliteTestDirectory("inventory-consumption-tests");
        var path = Path.Combine(temporary.Path, "inventory.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("consume");
        var character = characters.Create(account, 0, "扣物一", 4, new byte[32]);
        var other = characters.Create(account, 1, "扣物二", 4, new byte[32]);
        ItemDefinition? Definition(uint id) => id is 101 or 102 ? new(id, 10, 0, null, null, "synthetic family") : null;
        var inventory = new InventoryStore(path, Definition);
        InventoryContainer[] containers = [new(0, 8), new(2, 8, GroupId: 1)];
        var initial = inventory.EnsureInitial(account, character.Id, "test", containers,
            [new(0, 0, 101, 3), new(0, 1, 101, 4), new(2, 0, 101, 8), new(0, 2, 102, 5)]);
        inventory.EnsureInitial(account, other.Id, "test", containers, [new(0, 0, 101, 9)]);
        using var db = new SqliteConnection($"Data Source={path}");
        db.Open();
        using (var tx = db.BeginTransaction(deferred: false))
        {
            var receipt = InventoryConsumptionStore.ConsumeByTemplate(db, tx, character.Id, 101, 5, new HashSet<ushort> { 0 });
            Require(receipt.Count == 2 && receipt[0].Remaining == 0 && receipt[1].Remaining == 2, "Cross-stack receipt/order differs.");
            tx.Commit();
        }
        var current = inventory.Get(account, character.Id);
        Require(current.Items.Single(i => i.ContainerId == 2).Quantity == 8 && inventory.Get(account, other.Id).Items.Single().Quantity == 9,
            "Consumption crossed container or character boundaries.");
        using (var tx = db.BeginTransaction(deferred: false))
        {
            Expect(() => InventoryConsumptionStore.ConsumeByTemplate(db, tx, character.Id, 101, 3, new HashSet<ushort> { 0 }));
            Expect(() => InventoryConsumptionStore.ConsumeInstance(db, tx, character.Id, initial.Items.Single(i => i.Slot == 1), 1));
            Expect(() => InventoryConsumptionStore.ConsumeInstance(db, tx, other.Id, current.Items.Single(i => i.TemplateId == 102), 1));
            tx.Commit(); // All preflight/stale failures above must leave inventory untouched.
        }
        Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 101 && i.ContainerId == 0).Quantity == 2,
            "Failed consumption mutated inventory.");
        using (var tx = db.BeginTransaction(deferred: false))
        {
            InventoryConsumptionStore.ConsumeInstance(db, tx, character.Id, current.Items.Single(i => i.TemplateId == 102), 2);
            CharacterCurrencyStore.Credit(db, tx, character.Id, 1, 7, 100);
            tx.Rollback();
        }
        Require(inventory.Get(account, character.Id).Items.Single(i => i.TemplateId == 102).Quantity == 5 &&
            new CharacterCurrencyStore(path).GetBalance(account, character.Id, 1) == 0, "Caller rollback did not include inventory and currency.");
        var durable = InventoryItemFactory.CreateBase(new(103, 1, 50, null, null, "durable") { WireUsesDurability = true });
        Require(durable.Quantity == 1 && durable.Durability == 50 && durable.Field58 == 50 &&
            InventoryItemFactory.CreateBase(Definition(101)!).Field58 == 1, "Definition family base initialization differs.");
        temporary.Complete();
        return Task.CompletedTask;
    }

    private static void Expect(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid consumption was accepted.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
