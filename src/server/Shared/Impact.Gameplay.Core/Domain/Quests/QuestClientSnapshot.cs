namespace Impact.Server.Domain.Quests;

public sealed record QuestClientMonsterGoal(uint MissionId, uint MonsterId, long Count);
public sealed record QuestClientInventoryGoal(uint MissionId, byte Kind, uint TargetId, uint ItemId, ushort Count);
public sealed record QuestClientSnapshot(IReadOnlyList<QuestProgress> Progress,
    IReadOnlyList<uint> DisabledMissions, IReadOnlyList<QuestClientMonsterGoal> MonsterGoals)
{
    public IReadOnlyList<QuestClientInventoryGoal> InventoryGoals { get; init; } = [];
    public IReadOnlyList<QuestTrackingSlot> TrackingSlots { get; init; } = [];
    // Internal source facts for pure live projection; never decoded from wire.
    public IReadOnlyDictionary<uint, IReadOnlyDictionary<int, long>> ObjectiveCounts { get; init; }
        = new Dictionary<uint, IReadOnlyDictionary<int, long>>();
}
