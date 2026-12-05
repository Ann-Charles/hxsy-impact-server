using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Domain.Quests;
using Impact.Server.Domain;

namespace Impact.Map.Runtime;

// Fixed semantic requests only. The real compiled graph, reward capacity,
// actor reservations and local install closure remain owned by Map.
public sealed record MapGameSceneCapabilities
{
    public LocalGmCommand? Gm { get; init; }
    public uint GmTargetActorId { get; init; }
    public Guid GmTargetIncarnation { get; init; }
    public IReadOnlyList<QuestSceneAssetEvent> QuestEvents { get; init; } = [];
    public IReadOnlyDictionary<uint, QuestStatus> QuestStatuses { get; init; } = new Dictionary<uint, QuestStatus>();
    public uint? BodyType { get; init; }
    public MapGameReviveCapability? GmRevive { get; init; }
    public IReadOnlyList<MapSceneEventRegistration> SceneEvents { get; init; } = [];
}

public sealed record MapGameReviveCapability(PlayerRevivePoint Point, SceneDeathEvent Death, uint Hp);
