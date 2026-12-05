using Impact.Server.Domain;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore
{
    public static async Task<InventorySnapshot> ReadSnapshotAsync(PostgresTransaction context, long characterId)
    {
        context.RequireCharacter(characterId);
        var containers = new List<InventoryContainer>();
        using (var command = context.Command("SELECT container_id,capacity,kind,group_id FROM inventory_containers WHERE character_id=$1 ORDER BY container_id;"))
        {
            command.Parameters.AddWithValue(characterId);
            await using var reader = await command.ExecuteReaderAsync(context.CancellationToken);
            while (await reader.ReadAsync(context.CancellationToken))
                containers.Add(new(checked((ushort)reader.GetInt32(0)), checked((ushort)reader.GetInt32(1)),
                    (InventoryContainerKind)reader.GetInt32(2), checked((ushort)reader.GetInt32(3))));
        }
        var items = new List<InventoryItem>();
        using (var command = context.Command("""
            SELECT instance_id,container_id,slot,template_id,quantity,durability,bind_flags,field58,
                strength_level,strength_potential,strength_multiplier,quality_code,attribute_quality,
                quality_combo0,quality_combo1,quality_combo2,quality_combo3
            FROM inventory_items WHERE character_id=$1 ORDER BY container_id,slot;
            """))
        {
            command.Parameters.AddWithValue(characterId);
            await using var reader = await command.ExecuteReaderAsync(context.CancellationToken);
            while (await reader.ReadAsync(context.CancellationToken))
                items.Add(new(reader.GetInt64(0), characterId, checked((ushort)reader.GetInt32(1)), checked((ushort)reader.GetInt32(2)),
                    checked((uint)reader.GetInt64(3)), reader.GetInt32(4), checked((ushort)reader.GetInt32(5)),
                    checked((byte)reader.GetInt32(6)), checked((ushort)reader.GetInt32(7)))
                {
                    StrengthLevel = checked((byte)reader.GetInt32(8)), StrengthPotential = checked((ushort)reader.GetInt32(9)),
                    StrengthMultiplier = reader.GetFloat(10), QualityCode = reader.IsDBNull(11) ? null : checked((ushort)reader.GetInt32(11)),
                    AttributeQuality = reader.IsDBNull(12) ? null : ItemAttributeQuality.FromPacked(checked((ulong)reader.GetInt64(12))),
                    QualityCombos = reader.IsDBNull(13) ? null : new(ItemQualityCombo.FromPacked(reader.GetInt64(13)),
                        ItemQualityCombo.FromPacked(reader.GetInt64(14)), ItemQualityCombo.FromPacked(reader.GetInt64(15)),
                        ItemQualityCombo.FromPacked(reader.GetInt64(16)))
                });
        }
        if (items.Any(item => !containers.Any(c => c.Id == item.ContainerId && item.Slot < c.Capacity)))
            throw new InvalidDataException("PG inventory contains an invalid container slot.");
        var enchantments = new Dictionary<long, ItemEnchantments>();
        using (var command = context.Command("""
            SELECT e.instance_id,e.slot,e.template_id,e.combo0,e.combo1 FROM inventory_enchantments e
            JOIN inventory_items i ON i.instance_id=e.instance_id WHERE i.character_id=$1 ORDER BY e.instance_id,e.slot;
            """))
        {
            command.Parameters.AddWithValue(characterId);
            await using var reader = await command.ExecuteReaderAsync(context.CancellationToken);
            while (await reader.ReadAsync(context.CancellationToken))
            {
                long id = reader.GetInt64(0), slot = reader.GetInt64(1);
                var entry = new ItemEnchantment(checked((uint)reader.GetInt64(2)), ItemQualityCombo.FromPacked(reader.GetInt64(3)),
                    ItemQualityCombo.FromPacked(reader.GetInt64(4)));
                enchantments.TryGetValue(id, out var prior);
                enchantments[id] = slot == 0 ? prior with { Slot0 = entry } : prior with { Slot1 = entry };
            }
        }
        items = items.Select(item => enchantments.TryGetValue(item.InstanceId, out var state) ? item with { Enchantments = state } : item).ToList();
        using (var command = context.Command("SELECT instance_id,expires_utc_seconds FROM inventory_item_lifetimes WHERE character_id=$1;"))
        {
            command.Parameters.AddWithValue(characterId);
            var deadlines = new Dictionary<long, uint>();
            await using (var reader = await command.ExecuteReaderAsync(context.CancellationToken))
                while (await reader.ReadAsync(context.CancellationToken))
                    deadlines.Add(reader.GetInt64(0), checked((uint)reader.GetInt64(1)));
            items = items.Select(item => deadlines.TryGetValue(item.InstanceId, out var expiry)
                ? item with { ExpiresUtcSeconds = expiry } : item).ToList();
        }
        return new(containers, items);
    }
}
