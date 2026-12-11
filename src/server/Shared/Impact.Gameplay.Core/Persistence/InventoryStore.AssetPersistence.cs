using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore
{
    // The caller owns the frozen batch receipt, character lock and owner/version
    // fence. Persist accepted results; never rerun equipment or strengthening.
    internal static void ApplyAssetSnapshot(BusinessConnection db, BusinessTransaction tx,
        long character, InventorySnapshot before, InventorySnapshot after)
    {
        if (tx.Connection != db) throw new ArgumentException("Inventory transaction connection differs.");
        var moves = PlanAssetRelocations(character, before, after);
        ApplyContainerGrowth(db, tx, character, before, after);
        var original = before.Items.ToDictionary(i => i.InstanceId);
        var finalIds = after.Items.Select(i => i.InstanceId).ToHashSet();
        foreach (var removed in before.Items.Where(i => !finalIds.Contains(i.InstanceId)))
            InventoryConsumptionStore.ConsumeInstance(db, tx, character, removed, removed.Quantity);
        // Consumption checks the captured old address before any relocation.
        foreach (var item in after.Items)
            if (original.TryGetValue(item.InstanceId, out var prior))
            {
                if (item.Quantity < prior.Quantity)
                    InventoryConsumptionStore.ConsumeInstance(db, tx, character, prior, prior.Quantity - item.Quantity);
                else if (item.Quantity > prior.Quantity) SetQuantity(db, tx, prior, item.Quantity);
            }
        foreach (var (item, destination) in moves) Relocate(db, tx, item, destination);
        foreach (var item in after.Items)
        {
            if (!original.TryGetValue(item.InstanceId, out var prior))
            { Insert(db, tx, item, explicitId: true); continue; }
            if (prior == item) continue;
            using var update = Command(db, tx, """
                UPDATE inventory_items SET durability=@durability,bind_flags=@flags,field58=@field58,
                    strength_level=@level,strength_potential=@potential,strength_multiplier=@multiplier,
                    quality_code=@quality,attribute_quality=@attributes,quality_combo0=@combo0,
                    quality_combo1=@combo1,quality_combo2=@combo2,quality_combo3=@combo3
                WHERE character_id=@character AND instance_id=@instance AND template_id=@template;
                """, character);
            update.Parameters.AddWithValue("@instance", item.InstanceId);
            AddItemValues(update, item);
            if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Asset inventory instance disappeared or changed template.");
            if (prior.Enchantments != item.Enchantments) ItemEnchantmentPersistence.Write(db, tx, item);
            if (prior.ExpiresUtcSeconds != item.ExpiresUtcSeconds)
            {
                if (prior.ExpiresUtcSeconds != 0) throw new InvalidDataException("Asset inventory cannot reset an acquired deadline.");
                ItemLifetimePersistence.Write(db, tx, item);
            }
        }
        ApplyContainerRetirement(db, tx, character, before, after);
    }

    // Vacate chains first and break cycles with the existing transaction-only
    // slot65535 convention. IDs and dependent enchantment rows stay intact.
    internal static IReadOnlyList<(InventoryItem Item, InventorySlot Destination)> PlanAssetRelocations(
        long character, InventorySnapshot before, InventorySnapshot after)
    {
        if (!before.Containers.SequenceEqual(after.Containers))
        {
            CharacterBankInventory.ValidateTransition(before, after);
            BagExpansionInventory.ValidateTransition(CharacterBankInventory.WithoutBank(before), CharacterBankInventory.WithoutBank(after));
        }
        foreach (var snapshot in new[] { before, after })
        {
            var containers = snapshot.Containers.ToDictionary(c => c.Id);
            var ids = new HashSet<long>(); var addresses = new HashSet<InventorySlot>();
            foreach (var item in snapshot.Items)
                if (item.CharacterId != character || item.InstanceId <= 0 || item.TemplateId == 0
                    || item.Quantity is <= 0 or > ushort.MaxValue || !float.IsFinite(item.StrengthMultiplier)
                    || item.StrengthMultiplier <= 0 || !ids.Add(item.InstanceId)
                    || !containers.TryGetValue(item.ContainerId, out var container) || item.Slot >= container.Capacity
                    || !addresses.Add(new(item.ContainerId, item.Slot)))
                    throw new InvalidDataException("Asset inventory ownership, identity, address or values differ.");
        }
        var original = before.Items.ToDictionary(i => i.InstanceId);
        foreach (var item in after.Items)
            if (original.TryGetValue(item.InstanceId, out var prior) && prior.TemplateId != item.TemplateId)
                throw new InvalidDataException("Asset inventory cannot replace an existing instance template.");
        var survivors = after.Items.Where(i => original.ContainsKey(i.InstanceId)).ToDictionary(i => i.InstanceId);
        var current = survivors.Keys.ToDictionary(id => id, id => original[id]);
        var occupied = current.Values.ToDictionary(i => new InventorySlot(i.ContainerId, i.Slot), i => i.InstanceId);
        var pending = survivors.Values.Where(i => original[i.InstanceId].ContainerId != i.ContainerId
            || original[i.InstanceId].Slot != i.Slot).ToDictionary(i => i.InstanceId);
        var result = new List<(InventoryItem, InventorySlot)>();
        void Move(long id, InventorySlot destination)
        {
            var item = current[id];
            result.Add((item, destination)); occupied.Remove(new(item.ContainerId, item.Slot));
            occupied.Add(destination, id); current[id] = item with { ContainerId = destination.ContainerId, Slot = destination.Slot };
        }
        while (pending.Count != 0)
        {
            var ready = pending.Values.FirstOrDefault(i => !occupied.ContainsKey(new(i.ContainerId, i.Slot)));
            if (ready is not null)
            { Move(ready.InstanceId, new(ready.ContainerId, ready.Slot)); pending.Remove(ready.InstanceId); continue; }
            var cycle = current[pending.Keys.First()];
            Move(cycle.InstanceId, new(cycle.ContainerId, ushort.MaxValue));
        }
        return result.AsReadOnly();
    }

    private static void AddItemValues(BusinessCommand command, InventoryItem item)
    {
        command.Parameters.AddWithValue("@container", item.ContainerId);
        command.Parameters.AddWithValue("@slot", item.Slot);
        command.Parameters.AddWithValue("@template", (long)item.TemplateId);
        command.Parameters.AddWithValue("@quantity", item.Quantity);
        command.Parameters.AddWithValue("@durability", item.Durability);
        command.Parameters.AddWithValue("@flags", item.BindFlags);
        command.Parameters.AddWithValue("@field58", item.Field58);
        command.Parameters.AddWithValue("@level", item.StrengthLevel);
        command.Parameters.AddWithValue("@potential", item.StrengthPotential);
        command.Parameters.AddWithValue("@multiplier", item.StrengthMultiplier);
        command.Parameters.AddWithValue("@quality", (object?)item.QualityCode ?? DBNull.Value);
        command.Parameters.AddWithValue("@attributes", item.AttributeQuality is { } attributes ? (long)attributes.Packed : DBNull.Value);
        command.Parameters.AddWithValue("@combo0", (object?)item.QualityCombos?.Slot0.Packed ?? DBNull.Value);
        command.Parameters.AddWithValue("@combo1", (object?)item.QualityCombos?.Slot1.Packed ?? DBNull.Value);
        command.Parameters.AddWithValue("@combo2", (object?)item.QualityCombos?.Slot2.Packed ?? DBNull.Value);
        command.Parameters.AddWithValue("@combo3", (object?)item.QualityCombos?.Slot3.Packed ?? DBNull.Value);
    }
}
