using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// The producer owns qualification, receipt and transaction. Roll back even a
// partial stack merge before staging the complete reward on the floor.
public static class InventoryRewardDelivery
{
    public static GroundTreasure? DeliverOrDrop(BusinessConnection db, BusinessTransaction tx,
        long character, InventoryItem item, Action add, SceneInstanceKey scene,
        ScenePoint position, long now, ServerRuntimePolicy? policy = null)
    {
        Execute("SAVEPOINT inventory_reward;");
        try { add(); Execute("RELEASE inventory_reward;"); return null; }
        catch (InventoryOperationException error) when (error.Error is InventoryError.StackFull or InventoryError.UnknownContainer)
        {
            Execute("ROLLBACK TO inventory_reward; RELEASE inventory_reward;");
            return GroundTreasureTransaction.Stage(db, tx, character, scene, position, item, now, policy);
        }
        void Execute(string sql)
        { using var cmd = db.CreateCommand(); cmd.Transaction = tx; cmd.CommandText = sql; cmd.ExecuteNonQuery(); }
    }
}
