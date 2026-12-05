using System.Text.Json;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

// Shared staging primitive. Producers qualify eligibility; the caller owns the
// receipt and transaction. Ordinary overflow and quest drops use one pickup path.
public static class GroundTreasureTransaction
{
    public static GroundTreasure Stage(BusinessConnection db, BusinessTransaction tx, long character,
        SceneInstanceKey scene, ScenePoint position, InventoryItem item, long nowUtcMs,
        ServerRuntimePolicy? policy = null)
    {
        var treasure = Prepare(character, scene, position, item, nowUtcMs, policy);
        var id = Insert(db, tx, treasure, explicitId: false);
        treasure = treasure with { ActorId = checked(MonsterRewardStore.FirstTreasureId + (uint)id) };
        tx.RecordGroundAdded(treasure);
        return treasure;
    }

    internal static GroundTreasure Prepare(long character, SceneInstanceKey scene, ScenePoint position,
        InventoryItem item, long nowUtcMs, ServerRuntimePolicy? policy = null, long id = 0)
    {
        if (item.TemplateId == 0 || item.TemplateId > ushort.MaxValue || item.Quantity is < 1 or > ushort.MaxValue
            || character <= 0 || string.IsNullOrWhiteSpace(scene.MapId) || nowUtcMs < 0
            || item.CharacterId != 0 && item.CharacterId != character
            || !float.IsFinite(position.X) || !float.IsFinite(position.Y))
            throw new InvalidDataException("Current ground treasure requires a qualified owner, positive uint16 item and quantity.");
        policy ??= new ServerRuntimePolicy();
        policy.Validate();
        var expiry = checked(nowUtcMs + policy.DropLifetimeMilliseconds);
        // Resource prototypes are unowned until delivery. Bind that same fixed
        // result at the common delivery boundary, just as inventory delivery
        // does, without rerolling it or accepting another character's item.
        return new(checked(MonsterRewardStore.FirstTreasureId + (uint)id), character, scene, position,
            item with { CharacterId = character }, expiry);
    }

    internal static void InsertPrepared(BusinessConnection db, BusinessTransaction tx, GroundTreasure treasure)
        => Insert(db, tx, treasure, explicitId: true);

    private static long Insert(BusinessConnection db, BusinessTransaction tx, GroundTreasure treasure, bool explicitId)
    {
        using var add = db.CreateCommand(); add.Transaction = tx;
        add.CommandText = "INSERT INTO ground_treasures(" + (explicitId ? "id," : "") +
            "owner_character_id,map_key,instance_id,x,y,item_json,expires_utc_ms) VALUES(" + (explicitId ? "@id," : "") +
            "@owner,@map,@instance,@x,@y,@item,@expiry) RETURNING id;";
        if (explicitId) add.Parameters.AddWithValue("@id", (long)(treasure.ActorId - MonsterRewardStore.FirstTreasureId));
        add.Parameters.AddWithValue("@owner", treasure.OwnerCharacterId);
        add.Parameters.AddWithValue("@map", treasure.Scene.MapId); add.Parameters.AddWithValue("@instance", treasure.Scene.InstanceId);
        add.Parameters.AddWithValue("@x", treasure.Position.X); add.Parameters.AddWithValue("@y", treasure.Position.Y);
        add.Parameters.AddJson("@item", JsonSerializer.Serialize(treasure.Item)); add.Parameters.AddWithValue("@expiry", treasure.ExpiresUtcMs);
        return (long)add.ExecuteScalar()!;
    }
}
