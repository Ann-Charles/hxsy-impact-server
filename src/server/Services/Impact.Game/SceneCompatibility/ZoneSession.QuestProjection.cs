using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private QuestClientSnapshot? questDurableSnapshot, questLiveSnapshot;
    private InventorySnapshot? questProjectionInventory;
    private CharacterInitialProfile? questProjectionProfile;
    private SceneKnownEnchantState? questProjectionEnchants;
    private ushort questProjectionLevel;
    private CharacterQuestAssetState? questProjectionTasks;
    private readonly Dictionary<uint, QuestProgress> questPublishedProgress = new();
    private long questLiveProjectionCount;
    internal long QuestLiveProjectionCount => Interlocked.Read(ref questLiveProjectionCount);

    private QuestClientSnapshot AdoptQuestSnapshot(QuestClientSnapshot incoming)
    {
        if (progress.DatabasePath.Assets is null) return incoming;
        questDurableSnapshot = QuestSnapshotMerge.Durable(questDurableSnapshot, incoming);
        questLiveSnapshot = null;
        return CurrentLiveQuestSnapshot()!;
    }

    // Owns operationGate. The coordinator only supplies immutable memory;
    // no load/flush, SQL or scene callback is made while its partition is held.
    private QuestClientSnapshot? CurrentLiveQuestSnapshot()
    {
        if (questServices is null) return null;
        var currentProfile = profile;
        var currentInventory = snapshot;
        if (progress.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out var memory) == true)
        {
            currentProfile = memory!.Profile; currentInventory = memory.Inventory;
            if (!ReferenceEquals(questProjectionTasks, memory.Quests))
            {
                questDurableSnapshot = questServices.ReadStore.ReadMemorySnapshot(currentProfile, currentInventory, memory.Quests);
                questProjectionTasks = memory.Quests; questLiveSnapshot = null;
            }
            // Read-only task projection must not advance the inventory baseline.
            // The reward/asset publisher still owes slot, channel and toast output.
        }
        if (questDurableSnapshot is null) return null;
        var level = sharedScene.TrySnapshot(sceneLease, out var sceneState) ? sceneState.Player.Level : profile.Level;
        var enchants = CaptureQuestEnchantFacts();
        if (questLiveSnapshot is not null && ReferenceEquals(questProjectionInventory, currentInventory)
            && ReferenceEquals(questProjectionProfile, currentProfile) && questProjectionLevel == level
            && questProjectionEnchants is not null && SameQuestEnchants(questProjectionEnchants, enchants)) return questLiveSnapshot;
        questLiveSnapshot = questServices.ReadStore.ProjectLive(character.AccountId, character.Id,
            questDurableSnapshot, currentProfile with { Level = level }, currentInventory, enchants);
        questProjectionInventory = currentInventory; questProjectionProfile = currentProfile;
        questProjectionLevel = level; questProjectionEnchants = enchants;
        Interlocked.Increment(ref questLiveProjectionCount);
        return questLiveSnapshot;
    }

    private async Task PublishLiveQuestProjectionAsync(IGameConnection connection, CancellationToken ct)
    {
        if (CurrentLiveQuestSnapshot() is not { } current) return;
        foreach (var task in current.Progress)
            if (!questPublishedProgress.TryGetValue(task.MissionId, out var previous) || task != previous)
                await SendQuestProgressSnapshotAsync(task, current, connection, ct);
        await PublishQuestInventoryGoalsAsync(current, connection, ct);
    }

    private async Task PublishQuestInventoryGoalsAsync(QuestClientSnapshot current, IGameConnection connection, CancellationToken ct)
    {
        var done = checked((ushort)current.Progress.Count(p => p.Status == QuestStatus.Completed));
        var keys = current.InventoryGoals.Select(g => (g.MissionId, g.Kind, g.TargetId)).ToHashSet();
        foreach (var key in questInventoryCounts.Keys.Where(k => !keys.Contains(k)).ToArray()) questInventoryCounts.Remove(key);
        foreach (var goal in current.InventoryGoals)
        {
            var key = (goal.MissionId, goal.Kind, goal.TargetId);
            if (questInventoryCounts.TryGetValue(key, out var previous) && previous == goal.Count) continue;
            await connection.SendAsync(QuestPackets.InventoryGoal(goal, done), ct);
            questInventoryCounts[key] = goal.Count;
        }
    }
}
