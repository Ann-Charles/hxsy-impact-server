using Impact.Server.Domain;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence;

public static partial class InventoryConsumptionStore
{
    public static async Task<InventoryConsumption> ConsumeInstanceAsync(PostgresTransaction context,
        long characterId, InventoryItem expected, int quantity)
    {
        context.RequireCharacter(characterId, true);
        var plan = PlanInstance(characterId, expected, quantity);
        using var command = context.Command((plan.Remaining == 0 ? "DELETE FROM inventory_items" : "UPDATE inventory_items SET quantity=$7") +
            " WHERE character_id=$1 AND instance_id=$2 AND template_id=$3 AND quantity=$4 AND container_id=$5 AND slot=$6;", true);
        command.Parameters.AddWithValue(characterId);
        command.Parameters.AddWithValue(expected.InstanceId);
        command.Parameters.AddWithValue((long)expected.TemplateId);
        command.Parameters.AddWithValue(expected.Quantity);
        command.Parameters.AddWithValue((int)expected.ContainerId);
        command.Parameters.AddWithValue((int)expected.Slot);
        if (plan.Remaining != 0) command.Parameters.AddWithValue(plan.Remaining);
        if (await command.ExecuteNonQueryAsync(context.CancellationToken) != 1)
            throw new InvalidDataException("Inventory consumption snapshot is stale.");
        return plan;
    }

    public static async Task<IReadOnlyList<InventoryConsumption>> ConsumeByTemplateAsync(PostgresTransaction context,
        long characterId, uint templateId, int quantity, IReadOnlySet<ushort> eligibleContainers)
    {
        context.RequireCharacter(characterId, true);
        var snapshot = await InventoryStore.ReadSnapshotAsync(context, characterId);
        var plans = PlanByTemplate(snapshot.Items, characterId, templateId, quantity, eligibleContainers);
        var result = new List<InventoryConsumption>(plans.Count);
        foreach (var plan in plans)
            result.Add(await ConsumeInstanceAsync(context, characterId, plan.Before, plan.Consumed));
        return result;
    }
}
