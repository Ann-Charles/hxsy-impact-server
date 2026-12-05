using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore
{
    // Same character batch, connection, transaction and owner/version fence as
    // item relocations. Grow before writing new addresses; shrink/delete only
    // after all captured old addresses have been vacated.
    private static void ApplyContainerGrowth(BusinessConnection db, BusinessTransaction tx, long character,
        InventorySnapshot before, InventorySnapshot after)
    {
        if (before.Containers.SequenceEqual(after.Containers)) return;
        var original = before.Containers.ToDictionary(c => c.Id);
        var staged = ContainerStagingGroups(before, after);
        // Runtime PG also has UNIQUE(character,kind,group). Vacate every
        // renamed/retired wire group before a cycle swap or a new child insert.
        foreach (var old in before.Containers.Where(c => staged.ContainsKey(c.Id)))
        {
            using var stage = Command(db, tx, """
                UPDATE inventory_containers SET group_id=@temporary
                WHERE character_id=@character AND container_id=@container AND kind=@kind
                    AND group_id=@group AND capacity=@capacity;
                """, character);
            stage.Parameters.AddWithValue("@temporary", staged[old.Id]);
            stage.Parameters.AddWithValue("@container", old.Id);
            stage.Parameters.AddWithValue("@kind", (int)old.Kind);
            stage.Parameters.AddWithValue("@group", old.GroupId);
            stage.Parameters.AddWithValue("@capacity", old.Capacity);
            if (stage.ExecuteNonQuery() != 1) throw new InvalidDataException("Child bag group baseline changed.");
        }
        foreach (var container in after.Containers)
        {
            if (!original.TryGetValue(container.Id, out var old))
            {
                using var insert = Command(db, tx, """
                    INSERT INTO inventory_containers(character_id,container_id,capacity,kind,group_id)
                    VALUES(@character,@container,@capacity,@kind,@group);
                    """, character);
                insert.Parameters.AddWithValue("@container", container.Id);
                insert.Parameters.AddWithValue("@capacity", container.Capacity);
                insert.Parameters.AddWithValue("@kind", (int)container.Kind);
                insert.Parameters.AddWithValue("@group", container.GroupId);
                if (insert.ExecuteNonQuery() != 1) throw new InvalidDataException("Child bag insertion failed.");
            }
            else if (old != container)
            {
                using var update = Command(db, tx, """
                    UPDATE inventory_containers SET capacity=@capacity,group_id=@group
                    WHERE character_id=@character AND container_id=@container AND kind=@kind
                        AND capacity=@before_capacity AND group_id=@before_group;
                    """, character);
                update.Parameters.AddWithValue("@container", container.Id);
                update.Parameters.AddWithValue("@capacity", Math.Max(old.Capacity, container.Capacity));
                update.Parameters.AddWithValue("@group", container.GroupId);
                update.Parameters.AddWithValue("@kind", (int)old.Kind);
                update.Parameters.AddWithValue("@before_capacity", old.Capacity);
                update.Parameters.AddWithValue("@before_group", staged.GetValueOrDefault(old.Id, old.GroupId));
                if (update.ExecuteNonQuery() != 1) throw new InvalidDataException("Child bag baseline changed.");
            }
        }
    }

    private static void ApplyContainerRetirement(BusinessConnection db, BusinessTransaction tx, long character,
        InventorySnapshot before, InventorySnapshot after)
    {
        if (before.Containers.SequenceEqual(after.Containers)) return;
        var final = after.Containers.ToDictionary(c => c.Id);
        var staged = ContainerStagingGroups(before, after);
        foreach (var old in before.Containers)
        {
            if (!final.TryGetValue(old.Id, out var container))
            {
                using var delete = Command(db, tx, """
                    DELETE FROM inventory_containers WHERE character_id=@character AND container_id=@container
                        AND kind=@kind AND capacity=@capacity AND group_id=@group
                        AND NOT EXISTS(SELECT 1 FROM inventory_items WHERE character_id=@character AND container_id=@container);
                    """, character);
                delete.Parameters.AddWithValue("@container", old.Id);
                delete.Parameters.AddWithValue("@kind", (int)old.Kind);
                delete.Parameters.AddWithValue("@capacity", old.Capacity);
                delete.Parameters.AddWithValue("@group", staged.GetValueOrDefault(old.Id, old.GroupId));
                if (delete.ExecuteNonQuery() != 1) throw new InvalidDataException("Removed child bag is not empty or changed.");
            }
            else if (container.Capacity < old.Capacity)
            {
                using var shrink = Command(db, tx, """
                    UPDATE inventory_containers SET capacity=@capacity
                    WHERE character_id=@character AND container_id=@container AND kind=@kind AND group_id=@group
                        AND capacity=@before_capacity
                        AND NOT EXISTS(SELECT 1 FROM inventory_items WHERE character_id=@character
                            AND container_id=@container AND slot>=@capacity);
                    """, character);
                shrink.Parameters.AddWithValue("@container", container.Id);
                shrink.Parameters.AddWithValue("@capacity", container.Capacity);
                shrink.Parameters.AddWithValue("@before_capacity", old.Capacity);
                shrink.Parameters.AddWithValue("@kind", (int)container.Kind);
                shrink.Parameters.AddWithValue("@group", container.GroupId);
                if (shrink.ExecuteNonQuery() != 1) throw new InvalidDataException("Child bag shrink would truncate owned items.");
            }
        }
    }

    private static IReadOnlyDictionary<ushort, ushort> ContainerStagingGroups(InventorySnapshot before, InventorySnapshot after)
    {
        var final = after.Containers.ToDictionary(c => c.Id);
        // Actual ordinary child groups are below32767 (the native signed slot
        // domain). High u16 groups exist only inside this fixed transaction.
        return before.Containers.Where(c => !final.TryGetValue(c.Id, out var next) || next.GroupId != c.GroupId)
            .OrderBy(c => c.Id).Select((c, index) => (c.Id, Group: checked((ushort)(ushort.MaxValue - index))))
            .ToDictionary(p => p.Id, p => p.Group);
    }
}
