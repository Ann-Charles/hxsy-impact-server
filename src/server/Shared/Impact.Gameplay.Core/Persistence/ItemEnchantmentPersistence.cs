using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class ItemEnchantmentPersistence
{
    internal const string Schema = """
        CREATE UNIQUE INDEX IF NOT EXISTS inventory_items_instance_owner ON inventory_items(instance_id,character_id);
        CREATE TABLE IF NOT EXISTS inventory_enchantments(
            instance_id BIGINT NOT NULL,
            character_id BIGINT NOT NULL REFERENCES characters(id),
            slot BIGINT NOT NULL CHECK(slot BETWEEN 0 AND 1),
            template_id BIGINT NOT NULL CHECK(template_id BETWEEN 1 AND 4294967295),
            combo0 BIGINT NOT NULL DEFAULT 0 CHECK(combo0 BETWEEN 0 AND 1099511627775),
            combo1 BIGINT NOT NULL DEFAULT 0 CHECK(combo1 BETWEEN 0 AND 1099511627775),
            PRIMARY KEY(instance_id,slot),
            FOREIGN KEY(instance_id,character_id) REFERENCES inventory_items(instance_id,character_id) ON DELETE CASCADE);
        """;
    internal static InventorySnapshot Hydrate(BusinessConnection db, BusinessTransaction tx, long character, InventorySnapshot snapshot)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT e.instance_id,e.slot,e.template_id,e.combo0,e.combo1 FROM inventory_enchantments e
            JOIN inventory_items i ON i.instance_id=e.instance_id WHERE i.character_id=@character ORDER BY e.instance_id,e.slot;
            """;
        cmd.Parameters.AddWithValue("@character", character);
        var entries = new Dictionary<long, ItemEnchantments>();
        using (var reader = cmd.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0); var slot = reader.GetInt64(1);
                var entry = new ItemEnchantment(checked((uint)reader.GetInt64(2)), ItemQualityCombo.FromPacked(reader.GetInt64(3)),
                    ItemQualityCombo.FromPacked(reader.GetInt64(4)));
                entries.TryGetValue(id, out var prior);
                entries[id] = slot == 0 ? prior with { Slot0 = entry } : prior with { Slot1 = entry };
            }
        return snapshot with { Items = snapshot.Items.Select(i => entries.TryGetValue(i.InstanceId, out var value)
            ? i with { Enchantments = value } : i).ToArray() };
    }
    internal static void Write(BusinessConnection db, BusinessTransaction tx, InventoryItem item)
    {
        tx.LockCharacter(item.CharacterId);
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM inventory_enchantments WHERE instance_id=@id AND EXISTS(SELECT 1 FROM inventory_items WHERE instance_id=@id AND character_id=@character);";
        cmd.Parameters.AddWithValue("@id", item.InstanceId); cmd.Parameters.AddWithValue("@character", item.CharacterId);
        cmd.ExecuteNonQuery();
        if (item.Enchantments is not { } entries) return;
        var slots = new[] { entries.Slot0, entries.Slot1 };
        for (int slot = 0; slot < 2; slot++)
        {
            var entry = slots[slot];
            if (entry.TemplateId == 0)
            {
                if (entry.Combo0 != default || entry.Combo1 != default) throw new InvalidDataException("enchantment-empty-template-has-combos");
                continue;
            }
            using var insert = db.CreateCommand(); insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO inventory_enchantments(instance_id,character_id,slot,template_id,combo0,combo1)
                SELECT instance_id,character_id,@slot,@template,@combo0,@combo1 FROM inventory_items WHERE instance_id=@id AND character_id=@character;
                """;
            insert.Parameters.AddWithValue("@id", item.InstanceId); insert.Parameters.AddWithValue("@character", item.CharacterId);
            insert.Parameters.AddWithValue("@slot", (long)slot); insert.Parameters.AddWithValue("@template", (long)entry.TemplateId);
            insert.Parameters.AddWithValue("@combo0", entry.Combo0.Packed); insert.Parameters.AddWithValue("@combo1", entry.Combo1.Packed);
            if (insert.ExecuteNonQuery() != 1) throw new InvalidDataException("enchantment-owned-instance-missing");
        }
    }
}
