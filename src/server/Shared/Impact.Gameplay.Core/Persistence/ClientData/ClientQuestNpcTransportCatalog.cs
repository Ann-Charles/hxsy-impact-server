using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence.ClientData;

// Local server policy: free below the current Parameter/1201 threshold, only
// to an active task's canonical NPC in the current map. No invented cost item.
public sealed class ClientQuestNpcTransportCatalog(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientDefinitionCache<(ushort Map, ushort Npc), IReadOnlyList<ScenePoint>> positions = new();

    public ScenePoint Qualify(QuestDefinition definition, QuestProgress? progress,
        QuestTransportRequest request, ushort level, ushort map, ScenePoint origin)
    {
        if (request.MissionId != definition.Id || progress?.MissionId != definition.Id
            || progress.Status is not (QuestStatus.Active or QuestStatus.Ready)
            || request.TargetKind != 0 || request.Context1 != 0 || request.Context2 != 0
            || request.Option1 != 0 || request.Option2 != 0 || request.TargetId == 0)
            throw new InvalidDataException("Task NPC transport requires the original active or ready mission and mapped request mode.");
        var related = definition.FinishNpcId == request.TargetId
            || progress.Status == QuestStatus.Active && definition.Scripts[QuestPhase.Objective].Instructions.Any(i =>
                QuestItemTransfers.IsTransfer(i) && i.Arguments.Count > 0
                    && uint.TryParse(i.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var npc) && npc == request.TargetId);
        if (!related) throw new InvalidDataException("The requested NPC is not a destination of this task's current phase.");
        var threshold = parameters.GetNumericValue(1201);
        if (threshold is <= 0 or > ushort.MaxValue || threshold != Math.Truncate(threshold))
            throw new InvalidDataException("Current free quest transport threshold is unavailable.");
        if (level == 0 || level >= threshold)
            throw new InvalidDataException("This character is outside free quest transport; a paid transport policy is not installed.");
        var candidates = positions.Get((map, request.TargetId), ReadPositions);
        if (candidates.Count == 0)
            throw new InvalidDataException($"map={map},npc={request.TargetId}: no canonical same-map NPC landing; cross-map quest transport is unavailable.");
        // A static placement may appear more than once. Select the closest
        // original point, with stable coordinate ties; never trust client XY.
        return candidates.OrderBy(p => (double)(p.X - origin.X) * (p.X - origin.X)
            + (double)(p.Y - origin.Y) * (p.Y - origin.Y)).ThenBy(p => p.X).ThenBy(p => p.Y).First();
    }

    private IReadOnlyList<ScenePoint> ReadPositions((ushort Map, ushort Npc) key)
    {
        if (resources.GetByClientId("C_Biology.ini", key.Npc) is not { Count: 1 } biology
            || biology[0].Fields.Length != 71 || biology[0].Fields[10] != "3")
            throw new InvalidDataException($"npc={key.Npc}: current friendly NPC definition is unavailable.");
        var scene = resources.GetSceneForMap(key.Map)
            ?? throw new InvalidDataException($"map={key.Map}: current scene identity is unavailable.");
        var points = new List<ScenePoint>();
        foreach (var row in resources.GetSceneSection(scene, "biology"))
        {
            var fields = row.Fields;
            if (fields.Length < 7 || !ushort.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var npc) || npc != key.Npc)
                continue;
            if (!float.TryParse(fields[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !float.TryParse(fields[6], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                || !float.IsFinite(x) || !float.IsFinite(y) || x < 0 || y < 0
                || x > ushort.MaxValue / 16f || y > ushort.MaxValue / 16f)
                throw new InvalidDataException($"scene={scene},npc={key.Npc},row={row.SourceRow}: invalid original landing.");
            points.Add(new(x, y));
        }
        return Array.AsReadOnly(points.Distinct().ToArray());
    }
}
