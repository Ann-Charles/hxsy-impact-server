namespace Impact.Server.Domain.Quests;

public static class QuestSnapshotMerge
{
    // Every objective credit advances its mission revision. A late background
    // receipt may acknowledge work, but cannot reopen a completed/newer mission.
    public static QuestClientSnapshot Durable(QuestClientSnapshot? previous, QuestClientSnapshot incoming)
    {
        if (previous is null) return incoming;
        var tasks = previous.Progress.ToDictionary(p => p.MissionId);
        var replaced = new HashSet<uint>();
        foreach (var task in incoming.Progress)
            if (!tasks.TryGetValue(task.MissionId, out var old) || task.Revision > old.Revision)
            { tasks[task.MissionId] = task; replaced.Add(task.MissionId); }
        var counts = previous.ObjectiveCounts.ToDictionary();
        foreach (var mission in replaced)
        {
            counts.Remove(mission);
            if (incoming.ObjectiveCounts.TryGetValue(mission, out var values)) counts.Add(mission, values);
        }
        return new(tasks.Values.OrderBy(p => p.MissionId).ToArray(),
            previous.DisabledMissions.Concat(incoming.DisabledMissions).Distinct().ToArray(),
            previous.MonsterGoals.Where(g => !replaced.Contains(g.MissionId))
                .Concat(incoming.MonsterGoals.Where(g => replaced.Contains(g.MissionId))).ToArray())
        {
            ObjectiveCounts = counts,
            InventoryGoals = previous.InventoryGoals.Where(g => !replaced.Contains(g.MissionId))
                .Concat(incoming.InventoryGoals.Where(g => replaced.Contains(g.MissionId))).ToArray()
        };
    }
}
