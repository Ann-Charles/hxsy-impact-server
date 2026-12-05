using System.Collections.Concurrent;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

// Create captures the actual immutable activity source supplied under the scene gate.
public sealed class QuestSessionServices(ClientQuestCatalog catalog, NativeQuestStore readStore,
    Func<WeaponAttributePercentages, NativeQuestStore> create,
    ClientQuestSceneEventCatalog? sceneEvents = null, QuestSceneEventStore? sceneEventStore = null)
{
    public ClientQuestCatalog Catalog { get; } = catalog;
    public NativeQuestStore ReadStore { get; } = readStore;
    public Func<WeaponAttributePercentages, NativeQuestStore> Create { get; } = create;
    public ClientQuestSceneEventCatalog? SceneEvents { get; } = sceneEvents;
    public QuestSceneEventStore? SceneEventStore { get; } = sceneEventStore;
    private readonly IReadOnlyDictionary<uint, Domain.Quests.QuestDefinition[]> npcMissions = catalog.GetAll()
        .SelectMany(d => new[] { d.StartNpcId, d.FinishNpcId }.Where(id => id != 0).Distinct()
            .Select(id => (NpcId: id, Definition: d)))
        .GroupBy(e => e.NpcId).ToDictionary(g => g.Key, g => g.Select(e => e.Definition).ToArray());
    public IReadOnlyList<Domain.Quests.QuestDefinition> AtNpc(uint biologyId) => npcMissions.GetValueOrDefault(biologyId) ?? [];
    private readonly ConcurrentDictionary<uint, Domain.Quests.QuestDefinition[]> supportedNpcMissions = new();
    // Backend composition is fixed for this service lifetime. Character eligibility is
    // always re-read; only static definition/backend preflight is cached here.
    public IReadOnlyList<Domain.Quests.QuestDefinition> SupportedAtNpc(uint biologyId) => supportedNpcMissions.GetOrAdd(biologyId,
        id => AtNpc(id).Where(d => d.Id < ushort.MaxValue && ReadStore.Check(d.Id).Count == 0).ToArray());
}
