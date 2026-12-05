using System.Buffers.Binary;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientQuestSceneEventCatalog
{
    // Explicit local lifetime policy, not a recovered Node category/Once enum.
    // Only the accepted quest-gated transport branch can select this namespace.
    // A positive CheckBuff node alone, or a different branch in the same event,
    // cannot privatize a world or discard its independently shared progress.
    // Keep the complete namespace below 2^53 for existing JSON/JS tooling.
    public const long QuestRunInstanceMarker = 1L << 52;
    public static bool IsQuestRunInstance(long instance) => instance >= QuestRunInstanceMarker && instance < QuestRunInstanceMarker * 2;
    private readonly ClientDefinitionCache<uint, uint> runNodeCategories = new();
    private readonly ClientDefinitionCache<uint, bool> runEntries = new();
    private readonly ClientQuestCatalog runQuests = new(resources);

    public long ResolveQuestRunInstance(SceneEventBranch acceptedBranch, ScenePlayerTransport transport,
        IReadOnlyDictionary<uint, QuestProgress> progress, long characterId, Guid transportSource)
    {
        if (characterId <= 0 || transportSource == Guid.Empty)
            throw new InvalidDataException("Quest script run admission requires its original owner and transport source.");
        var missions = acceptedBranch.Conditions.OfType<ScenePlayerEventCondition>()
            .Where(value => value is { Macro: "Event_If_MissionCheck", First: 26, Third: 13 }
                && progress.GetValueOrDefault(value.Second)?.Status is QuestStatus.Active or QuestStatus.Ready)
            .Select(value => value.Second).Distinct().Where(mission =>
                runQuests.Get(mission)?.Scripts[QuestPhase.Objective].Instructions.Any(instruction =>
                    instruction.Name == "CheckBuff" && instruction.Arguments.Count == 8
                    && uint.TryParse(instruction.Arguments[4], out var node) && node == transport.MapId) == true).ToArray();
        if (missions.Length == 0) return 0;
        if (missions.Length != 1)
            throw new InvalidDataException($"Quest script run admission is ambiguous: map={transport.MapId},missions={string.Join(',', missions)}.");
        if (runNodeCategories.Get(transport.MapId, ReadRunNodeCategory) != 3
            || !runEntries.Get(transport.MapId, HasRunEntry)) return 0;
        _ = Transports.Get(transport.MapId, transport.AreaId).Destination
            ?? throw new InvalidDataException($"Quest script run admission lacks its canonical destination: map={transport.MapId},area={transport.AreaId}.");
        return QuestRunInstance(characterId, transportSource, transport.MapId, transport.AreaId, missions[0]);
    }

    public static long QuestRunInstance(long characterId, Guid transportSource, uint map, uint area, uint mission)
    {
        if (characterId <= 0 || transportSource == Guid.Empty || map == 0 || area == 0 || mission == 0)
            throw new InvalidDataException("Quest script run identity lost its actual transport/owner binding.");
        Span<byte> identity = stackalloc byte[36];
        transportSource.TryWriteBytes(identity);
        BinaryPrimitives.WriteInt64LittleEndian(identity[16..], characterId);
        BinaryPrimitives.WriteUInt32LittleEndian(identity[24..], map);
        BinaryPrimitives.WriteUInt32LittleEndian(identity[28..], area);
        BinaryPrimitives.WriteUInt32LittleEndian(identity[32..], mission);
        return QuestRunInstanceMarker | (BinaryPrimitives.ReadInt64LittleEndian(SHA256.HashData(identity)) & (QuestRunInstanceMarker - 1));
    }

    private uint ReadRunNodeCategory(uint map)
    {
        if (resources.GetSourceInfo("C_Node.ini") is not { ColumnCount: 89 } source
            || source.Sha256 != ClientNodeFieldEvidence.SourceSha256)
            throw new InvalidDataException("Quest script run Node identity/layout differs.");
        var rows = resources.GetByClientId("C_Node.ini", map);
        if (rows.Count != 1 || rows[0].Fields.Length != 89 || !uint.TryParse(rows[0].Fields[10], out var category))
            throw new InvalidDataException($"Quest script run Node category is unavailable: map={map}.");
        return category;
    }

    private bool HasRunEntry(uint map)
        => Gateways.Get(map).Gateways.Where(gateway => !gateway.RequiresNativeActivation)
            .Select(gateway => GetForMap(map, gateway.EventId).Graph).Where(graph => graph is not null)
            .Any(graph =>
            {
                var actions = graph!.Events.Values.SelectMany(program => program.Branches).SelectMany(branch => branch.Actions).ToArray();
                return actions.OfType<SceneEventStateChange>().Any() && actions.OfType<SceneGeneratorControl>().Any()
                    && actions.OfType<SceneGeneratorPatrol>().Any();
            });
}
