using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record InventoryConsumption(InventoryItem Before, int Consumed, int Remaining);

// Caller owns authorization, container eligibility and transaction commit/rollback. Never opens
// another connection or emits packets. All selectors use one quantity mutation implementation.
public static partial class InventoryConsumptionStore
{
    public static InventoryConsumption ConsumeInstance(BusinessConnection db, BusinessTransaction tx,
        long characterId, InventoryItem expected, int quantity)
    {
        if (tx.Connection != db) throw new ArgumentException("Inventory transaction connection differs.");
        var plan = PlanInstance(characterId, expected, quantity);
        tx.LockCharacter(characterId);
        using var command = db.CreateCommand();
        command.Transaction = tx;
        var remaining = plan.Remaining;
        command.CommandText = (remaining == 0 ? "DELETE FROM inventory_items" : "UPDATE inventory_items SET quantity=@remaining") +
            " WHERE character_id=@character AND instance_id=@instance AND template_id=@template AND quantity=@previous AND container_id=@container AND slot=@slot;";
        command.Parameters.AddWithValue("@remaining", remaining);
        command.Parameters.AddWithValue("@character", characterId);
        command.Parameters.AddWithValue("@instance", expected.InstanceId);
        command.Parameters.AddWithValue("@template", (long)expected.TemplateId);
        command.Parameters.AddWithValue("@previous", expected.Quantity);
        command.Parameters.AddWithValue("@container", expected.ContainerId);
        command.Parameters.AddWithValue("@slot", expected.Slot);
        if (command.ExecuteNonQuery() != 1) throw new InvalidDataException("Inventory consumption snapshot is stale.");
        return plan;
    }

    public static IReadOnlyList<InventoryConsumption> ConsumeByTemplate(BusinessConnection db, BusinessTransaction tx,
        long characterId, uint templateId, int quantity, IReadOnlySet<ushort> eligibleContainers)
    {
        if (tx.Connection != db) throw new ArgumentException("Inventory transaction connection differs.");
        var snapshot = InventoryStore.ReadSnapshot(db, tx, characterId);
        var plans = PlanByTemplate(snapshot.Items, characterId, templateId, quantity, eligibleContainers);
        return plans.Select(plan => ConsumeInstance(db, tx, characterId, plan.Before, plan.Consumed)).ToArray();
    }

    internal static InventoryConsumption PlanInstance(long characterId, InventoryItem expected, int quantity)
    {
        if (expected.CharacterId != characterId || expected.InstanceId <= 0 || quantity <= 0 || quantity > expected.Quantity)
            throw new InvalidDataException("Invalid inventory consumption.");
        return new(expected, quantity, expected.Quantity - quantity);
    }

    internal static IReadOnlyList<InventoryConsumption> PlanByTemplate(IReadOnlyList<InventoryItem> snapshot,
        long characterId, uint templateId, int quantity, IReadOnlySet<ushort> eligibleContainers)
    {
        if (templateId == 0 || quantity <= 0) throw new InvalidDataException("Invalid template consumption.");
        var items = snapshot.Where(i => i.CharacterId == characterId && i.TemplateId == templateId && eligibleContainers.Contains(i.ContainerId))
            .OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray();
        if (items.Any(i => i.Quantity <= 0) || items.Sum(i => (long)i.Quantity) < quantity)
            throw new InvalidDataException("Not enough eligible inventory items.");
        var result = new List<InventoryConsumption>();
        foreach (var item in items)
        {
            var taken = Math.Min(quantity, item.Quantity);
            result.Add(PlanInstance(characterId, item, taken));
            quantity -= taken;
            if (quantity == 0) break;
        }
        return result;
    }
}
