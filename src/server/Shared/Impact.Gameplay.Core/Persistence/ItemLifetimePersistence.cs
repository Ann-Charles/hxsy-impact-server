using Impact.Server.Domain;

namespace Impact.Server.Persistence;

internal static class ItemLifetimePersistence
{
    internal const string Schema = """
        CREATE UNIQUE INDEX IF NOT EXISTS inventory_items_instance_owner ON inventory_items(instance_id,character_id);
        CREATE TABLE IF NOT EXISTS inventory_item_lifetimes(
            instance_id BIGINT PRIMARY KEY,
            character_id BIGINT NOT NULL REFERENCES characters(id),
            expires_utc_seconds BIGINT NOT NULL CHECK(expires_utc_seconds BETWEEN 10001 AND 4294967295),
            FOREIGN KEY(instance_id,character_id) REFERENCES inventory_items(instance_id,character_id) ON DELETE CASCADE);
        CREATE INDEX IF NOT EXISTS inventory_item_lifetimes_owner ON inventory_item_lifetimes(character_id);
        """;

    internal static InventorySnapshot Hydrate(BusinessConnection db, BusinessTransaction tx, long character, InventorySnapshot snapshot)
    {
        using var command = db.CreateCommand(); command.Transaction = tx;
        command.CommandText = "SELECT instance_id,expires_utc_seconds FROM inventory_item_lifetimes WHERE character_id=@character;";
        command.Parameters.AddWithValue("@character", character);
        var deadlines = new Dictionary<long, uint>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) deadlines.Add(reader.GetInt64(0), checked((uint)reader.GetInt64(1)));
        return snapshot with { Items = snapshot.Items.Select(item => deadlines.TryGetValue(item.InstanceId, out var expiry)
            ? item with { ExpiresUtcSeconds = expiry } : item).ToArray() };
    }

    internal static void Write(BusinessConnection db, BusinessTransaction tx, InventoryItem item)
    {
        tx.LockCharacter(item.CharacterId);
        if (item.ExpiresUtcSeconds <= 10000) throw new InvalidDataException("item-lifetime-absolute-deadline-invalid");
        using var command = db.CreateCommand(); command.Transaction = tx;
        // Expiry is immutable once acquired. Replays may repeat the same deadline,
        // but neither moving nor an old batch can reset an existing instance.
        command.CommandText = """
            INSERT INTO inventory_item_lifetimes(instance_id,character_id,expires_utc_seconds)
            SELECT instance_id,character_id,@expiry FROM inventory_items WHERE instance_id=@instance AND character_id=@character
            ON CONFLICT(instance_id) DO UPDATE SET expires_utc_seconds=excluded.expires_utc_seconds
            WHERE inventory_item_lifetimes.character_id=excluded.character_id
                AND inventory_item_lifetimes.expires_utc_seconds=excluded.expires_utc_seconds;
            """;
        command.Parameters.AddWithValue("@instance", item.InstanceId); command.Parameters.AddWithValue("@character", item.CharacterId);
        command.Parameters.AddWithValue("@expiry", (long)item.ExpiresUtcSeconds);
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("item-lifetime-owner-or-deadline-changed");
    }
}
