using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ItemIconQualityTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index);
        var items = new ClientItemCatalog(new(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index), resources);
        var costume = items.GetItem(43332)!;
        Require(costume is { ItemType: 35, QualityCode: 3 }, "Current compass costume quality changed.");
        var created = InventoryItemFactory.CreateBase(costume, 23);
        Require(created.QualityCode == 3 && created.AttributeQuality is null && created.QualityCombos is null,
            "Static orange costume lost its quality or acquired ordinary equipment affixes.");
        foreach (var quality in new ushort[] { 2, 3, 4, 5, 6 })
        {
            var definition = costume with { QualityCode = quality };
            Require(InventoryItemFactory.CreateBase(definition).QualityCode == quality,
                "Base creation omitted a nonwhite template quality.");
            var legacy = created with { QualityCode = null };
            var record = Record(legacy, definition, quality);
            // All three native inventory exits must send the same corrected
            // record for existing NULL rows, without mutating the old instance.
            var bag = new InventorySnapshot([new(0, 1)], [legacy]);
            Require(InventoryPackets.FinalState(bag, _ => definition).AsSpan(10, record.Length).SequenceEqual(record),
                "Reconnect bag state omitted the canonical legacy quality.");
            var worn = legacy with { ContainerId = 2 };
            var equipment = new InventorySnapshot([new(2, 32, InventoryContainerKind.Equipment, 1)], [worn]);
            Require(InventoryPackets.EquipmentState(equipment, _ => definition).AsSpan(8, record.Length).SequenceEqual(record),
                "Reconnect equipment state omitted the canonical legacy quality.");
            Require(legacy.QualityCode is null, "Serialization mutated an existing instance.");
            Record(legacy with { QualityCode = 0 }, definition, 0);
            Record(legacy with { QualityCode = 4 }, definition, 4);
        }
        var white = costume with { QualityCode = 0 };
        Require(InventoryItemFactory.CreateBase(white).QualityCode is null,
            "White base defaults no longer preserve the compact constructor representation.");
        Record(created with { QualityCode = null }, white, null);
        CheckLegacyStackMerge();
        return Task.CompletedTask;
    }

    private static void CheckLegacyStackMerge()
    {
        using var directory = new SqliteTestDirectory("item-icon-quality-tests");
        var store = new CharacterStore(System.IO.Path.Combine(directory.Path, "business.db")); store.Initialize();
        var account = store.GetOrCreateLocalAccount("icon-quality-test");
        var character = store.Create(account, 0, "品质叠堆", 4, []);
        var definition = new ItemDefinition(9001, 5, 0, null, null, "synthetic colored stack") { QualityCode = 3 };
        var inventory = new InventoryStore(store.DatabasePath, id => id == definition.Id ? definition : null);
        inventory.EnsureInitial(account, character.Id, "legacy", [new(0, 1)], [new(0, 0, definition.Id, 1, Field58: 1)]);
        using (var db = new SqliteConnection($"Data Source={store.DatabasePath};Pooling=False"))
        {
            db.Open(); using var sql = db.CreateCommand();
            sql.CommandText = "UPDATE inventory_items SET quality_code=NULL WHERE character_id=$character;";
            sql.Parameters.AddWithValue("$character", character.Id); sql.ExecuteNonQuery();
            using var tx = db.BeginTransaction();
            var merged = inventory.AddItems(db, tx, character.Id, 2, InventoryItemFactory.CreateBase(definition));
            Require(merged.Items is [ { Quantity: 3, QualityCode: null } ],
                "A legacy missing-quality stack could not merge with its canonical base quality.");
            tx.Commit();
        }
        var legacy = inventory.Get(account, character.Id).Items.Single();
        Record(legacy, definition, 3);
        Require(InventoryItemFactory.CreateBase(definition).EffectiveQualityCode(definition) !=
            (legacy with { QualityCode = 0 }).EffectiveQualityCode(definition),
            "Explicit white instance became the template's orange quality.");
        directory.Complete();
    }

    private static byte[] Record(InventoryItem item, ItemDefinition definition, ushort? expected)
    {
        var wire = InventoryPackets.SlotUpdate(new(0, 0, 0), item, _ => definition);
        var r = new PacketReader(wire);
        Require(r.U16() == 17962 && r.U16() == 0 && r.U16() == 0 && r.U16() == 0,
            "Quality correction changed the slot address.");
        Require(r.U32() == item.TemplateId, "Quality correction replaced the template.");
        r.U16(); r.U16(); Require(r.String() == "", "Item string changed."); r.Byte();
        Require(r.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, expected.HasValue ? (byte)0x44 : (byte)0x40, 0, 0, 0 }),
            "Quality correction changed unrelated optional fields.");
        Require(r.U32() == uint.MaxValue, "Constructor sentinel changed.");
        if (expected.HasValue) Require(r.U16() == expected, "Bit26 quality differs from instance/template precedence.");
        Require(r.U16() == 1, "Constructor tail changed."); r.End();
        return wire[8..];
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
