using Impact.Server.Domain.Quests;

namespace Impact.Server.Protocol;

public sealed record QuestWindowRequest(ushort WindowState, uint MissionId, uint Argument);

// Impact .58: writers/readers and official packets are recorded in quest-system-clues-20261008.
// The incoming remote task-card open uses state9; window states and persisted states are distinct.
public static class QuestPackets
{
    public const ushort OperationMessage = 59378;
    public const ushort WindowMessage = 14457;
    public const ushort ProgressMessage = 13039;
    public const ushort SnapshotMessage = 18443;

    // .58 reader1411369D0 and consumer14040FD00/1404D1A40. The explicit A map
    // admits Completed as well as Active/Ready. It feeds the same history map as
    // the compressed D bitmap; use A so bitmap order is never guessed from ID.
    // E overlays disabled=5. F contains native tracking slots (u32 identity/u8
    // type), not account task history. Entry restores the Game-owned preference.
    // Never use this packet for live refresh:
    // consumer140413980 replaces all ten client tracking slots, including on empty F.
    // B has no producer in this subset. Native collection counts are signed.
    public static byte[] Snapshot(QuestClientSnapshot snapshot)
    {
        var tracking = QuestTracking.Freeze(snapshot.TrackingSlots);
        if (snapshot.Progress.Count > short.MaxValue || snapshot.DisabledMissions.Count > short.MaxValue
            || snapshot.MonsterGoals.Count + snapshot.InventoryGoals.Count > short.MaxValue
            || snapshot.Progress.Select(p => p.MissionId).Distinct().Count() != snapshot.Progress.Count
            || snapshot.DisabledMissions.Distinct().Count() != snapshot.DisabledMissions.Count
            || snapshot.Progress.Any(p => p.MissionId is 0 or >= ushort.MaxValue || !Enum.IsDefined(p.Status))
            || snapshot.DisabledMissions.Any(id => id is 0 or >= ushort.MaxValue
                || snapshot.Progress.Any(p => p.MissionId == id)))
            throw new InvalidDataException("Invalid current ordinary task snapshot.");
        var writer = new PacketWriter(SnapshotMessage).U16(checked((ushort)snapshot.Progress.Count));
        foreach (var task in snapshot.Progress.OrderBy(p => p.MissionId)) writer.U16((ushort)task.MissionId).U16((ushort)task.Status);
        writer.U16(0).U16(checked((ushort)(snapshot.MonsterGoals.Count + snapshot.InventoryGoals.Count))); // B, C
        foreach (var goal in snapshot.MonsterGoals.OrderBy(g => g.MissionId).ThenBy(g => g.MonsterId))
        {
            var key = MonsterKey(goal.MissionId, goal.MonsterId, goal.Count);
            writer.U32((uint)key).U32((uint)(key >> 32)).U16((ushort)goal.Count);
        }
        foreach (var goal in snapshot.InventoryGoals.OrderBy(g => g.MissionId).ThenBy(g => g.Kind).ThenBy(g => g.TargetId))
        {
            var key = InventoryKey(goal);
            writer.U32((uint)key).U32((uint)(key >> 32)).U16(goal.Count);
        }
        writer.U16(0).U16(checked((ushort)snapshot.DisabledMissions.Count)); // D, E
        foreach (var id in snapshot.DisabledMissions.Order()) writer.U16((ushort)id);
        writer.U16(checked((ushort)tracking.Count));
        foreach (var slot in tracking) writer.U32(slot.Id).Byte(slot.Kind);
        return writer.U16(checked((ushort)snapshot.Progress.Count(p => p.Status == QuestStatus.Completed)))
            .U16(0).U16(0).Build(); // three counters
    }

    public static QuestWindowRequest ReadOperation(PacketReader reader)
    {
        var request = new QuestWindowRequest(reader.U16(), reader.U32(), reader.U32());
        reader.End();
        if (request.MissionId is 0 or > ushort.MaxValue) throw new InvalidDataException("Task-window mission identity is outside the mapped current range.");
        return request;
    }

    public static byte[] Window(ushort state, uint missionId, uint context) =>
        new PacketWriter(WindowMessage).U16(state).U32(missionId).U32(context).U16(0).Build();

    public static byte[] Progress(QuestProgress progress, ushort completedCount)
    {
        if (!Enum.IsDefined(progress.Status)) throw new InvalidDataException("Task delta status is outside the mapped current range.");
        return Status(progress.MissionId, (ushort)progress.Status, completedCount);
    }

    public static byte[] Disabled(uint missionId, ushort completedCount) => Status(missionId, 5, completedCount);

    // Current S13039 consumer 140417390 removes non-3/4 states from its active
    // map. Zero resets the mission without fabricating a completed history row.
    public static byte[] Unaccepted(uint missionId, ushort completedCount) => Status(missionId, 0, completedCount);

    private static byte[] Status(uint missionId, ushort status, ushort completedCount)
    {
        if (missionId is 0 or >= ushort.MaxValue) throw new InvalidDataException("Task delta identity is outside the mapped current range.");
        // kind0 exact mission key, no V15 packed target key. Last three words are local
        // counters: ordinary completed count and zero for the unimplemented counter families.
        return new PacketWriter(ProgressMessage).Byte(0).U32(missionId).U32(0)
            .U16(status).U16(0).U16(completedCount).U16(0).U16(0).Build();
    }

    // Current .58 GetMonsterKilledPMS 0x14120BAA0, count query0x1406B1340
    // and kind1 consumer0x1404174A2. The key carries mission/type/template,
    // not the native script slot or a network actor ID.
    public static byte[] MonsterGoal(uint mission, uint monster, long count, ushort completedCount)
    {
        var key = MonsterKey(mission, monster, count);
        return new PacketWriter(ProgressMessage).Byte(1).U32((uint)key).U32((uint)(key >> 32)).U16((ushort)count)
            .U16(0).U16(completedCount).U16(0).U16(0).Build();
    }

    private static ulong MonsterKey(uint mission, uint monster, long count)
    {
        if (mission is 0 or >= ushort.MaxValue || monster is 0 or >= ushort.MaxValue || count is < 0 or > ushort.MaxValue)
            throw new InvalidDataException("Monster goal exceeds the current mapped PMS range.");
        return ((ulong)mission << 48) | (1UL << 32) | monster;
    }

    // Current .58 MonsterTreasureGot1412061E0 uses type2/monster; ItemCollect1412068F0 uses type10/item.
    public static byte[] InventoryGoal(QuestClientInventoryGoal goal, ushort completedCount)
    {
        var key = InventoryKey(goal);
        return new PacketWriter(ProgressMessage).Byte(1).U32((uint)key).U32((uint)(key >> 32)).U16(goal.Count)
            .U16(0).U16(completedCount).U16(0).U16(0).Build();
    }

    private static ulong InventoryKey(QuestClientInventoryGoal goal)
    {
        if (goal.MissionId is 0 or >= ushort.MaxValue || goal.Kind is not (2 or 3 or 4 or 5 or 7 or 9 or 10 or 29) || goal.TargetId == 0 || goal.ItemId == 0
            || goal.Kind is 3 or 4 or 9 && (goal.TargetId >= ushort.MaxValue || goal.Count > 1))
            throw new InvalidDataException("Inventory goal exceeds the current mapped PMS range.");
        return ((ulong)goal.MissionId << 48) | ((ulong)goal.Kind << 32) | goal.TargetId;
    }
}
