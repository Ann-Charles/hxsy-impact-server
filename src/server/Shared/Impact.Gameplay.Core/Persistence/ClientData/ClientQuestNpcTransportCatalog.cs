using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;
using Impact.Server.Hosting;

namespace Impact.Server.Persistence.ClientData;

public sealed record QuestTransportPoint(ushort Map, ScenePoint Position);

// Canonical task destinations. Admission and costs are separate role/Map facts.
public sealed class ClientQuestNpcTransportCatalog(ClientResourceCatalog resources)
{
    private readonly ClientParameterCatalog parameters = new(resources);
    private readonly ClientDefinitionCache<(ushort Map, ushort Npc), IReadOnlyList<ScenePoint>> positions = new();

    public QuestTransportPoint ResolveMapTarget(QuestTransportRequest request)
    {
        if (request.MissionId != 0 || request.Context1 != 2 || request.Context2 == 0
            || request.TargetId == 0 || request.TargetKind > 1)
            throw new InvalidDataException("Map path transport requires its canonical biology/node source.");
        var biology = resources.GetByClientId("C_Biology.ini", request.TargetId);
        if (biology.Count != 1 || biology[0].Fields.Length != 71
            || biology[0].Fields[10] != (request.TargetKind == 0 ? "3" : "5"))
            throw new InvalidDataException("地图传送目标不是对应类型的NPC或怪物。");
        var candidates = positions.Get((request.Context2, request.TargetId), ReadPositions);
        if (candidates.Count == 0) throw new InvalidDataException("地图传送目标没有服务端配置的出生点。");
        var hint = new ScenePoint(BitConverter.UInt32BitsToSingle(request.Option1), BitConverter.UInt32BitsToSingle(request.Option2));
        if (!LocalSceneRegistry.ValidPosition(hint)) throw new InvalidDataException("地图寻路目标坐标无效。");
        // Hints only select among original placements. Never authorize an
        // arbitrary client XY as the actual landing destination.
        return new(request.Context2, candidates.OrderBy(p => Distance(p, hint)).ThenBy(p => p.X).ThenBy(p => p.Y).First());
    }

    public QuestTransportPoint QualifyTarget(QuestDefinition definition, QuestProgress? progress,
        QuestTransportRequest request, ushort map, ScenePoint origin)
    {
        if(progress is null || progress.MissionId!=definition.Id)
            throw new InvalidDataException("请先接取该任务，再选择任务目标传送。");
        if(progress.Status==QuestStatus.Completed)
            throw new InvalidDataException("该任务已经完成，请选择当前进行中的任务目标。");
        if(progress.Status is not (QuestStatus.Active or QuestStatus.Ready))
            throw new InvalidDataException("当前任务尚未开放目标传送。");
        if(progress.Status==QuestStatus.Ready && (request.TargetKind!=0 || request.TargetId!=definition.FinishNpcId))
            throw new InvalidDataException("该任务目标已经达成，请选择交付任务的NPC进行传送。");
        return ResolveTarget(definition, request, map, origin);
    }

    // Map preloads only the canonical landing. Game separately qualifies the
    // original role's task phase, Buff/cost and inventory in its asset turn.
    public QuestTransportPoint ResolveTarget(QuestDefinition definition, QuestTransportRequest request, ushort map, ScenePoint origin)
    {
        if (request.MissionId != definition.Id || request.TargetId == 0 || request.TargetKind > 2
            || request.Context1 != 0 || request.Context2 != 0 || request.Option1 != 0 || request.Option2 != 0)
            throw new InvalidDataException("Task transport mode is unavailable.");
        var goals = definition.Scripts[QuestPhase.Objective].Instructions;
        static bool IsId(string value, uint id) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var actual) && actual == id;
        if (request.TargetKind == 2)
        {
            var matches = goals.Where(i => i.Name == "ItemCollect" && i.Arguments.Count == 5 && IsId(i.Arguments[0], request.TargetId))
                .Select(i => new QuestTransportPoint(ushort.Parse(i.Arguments[2], CultureInfo.InvariantCulture),
                    new(float.Parse(i.Arguments[3], CultureInfo.InvariantCulture), float.Parse(i.Arguments[4], CultureInfo.InvariantCulture)))).Distinct().ToArray();
            if (matches.Length != 1 || resources.GetSceneForMap(matches[0].Map) is null || !LocalSceneRegistry.ValidPosition(matches[0].Position))
                throw new InvalidDataException("Task collection target has no unambiguous canonical landing.");
            return matches[0];
        }
        var related = request.TargetKind == 0
            ? definition.FinishNpcId == request.TargetId || goals.Any(i => QuestItemTransfers.IsTransfer(i) && i.Arguments.Count > 0 && IsId(i.Arguments[0], request.TargetId))
            : goals.Any(i => i.Name is "MonsterKilled" or "MonsterTreasureGot" && i.Arguments.Count > 0 && IsId(i.Arguments[0], request.TargetId));
        var biology = resources.GetByClientId("C_Biology.ini", request.TargetId);
        if (!related || biology.Count != 1 || biology[0].Fields.Length != 71 || biology[0].Fields[10] != (request.TargetKind == 0 ? "3" : "5"))
            throw new InvalidDataException("The destination biology is not related to this task target kind.");
        var local = positions.Get((map, request.TargetId), ReadPositions);
        if (local.Count != 0) return new(map, local.OrderBy(p => Distance(p, origin)).ThenBy(p => p.X).ThenBy(p => p.Y).First());
        // Stable server policy for a template placed in several maps: current
        // map first, then canonical node ID and original XY. No client XY.
        foreach (var node in resources.GetAll("C_Node.ini").Where(n => n.ClientId is > 0 and <= ushort.MaxValue).OrderBy(n => n.ClientId))
        {
            var targetMap = checked((ushort)node.ClientId!.Value);
            if (targetMap == map || resources.GetSceneForMap(targetMap) is null) continue;
            var points = positions.Get((targetMap, request.TargetId), ReadPositions);
            if (points.Count > 0) return new(targetMap, points.OrderBy(p => p.X).ThenBy(p => p.Y).First());
        }
        throw new InvalidDataException("Task target has no canonical scene placement.");
    }

    private static double Distance(ScenePoint point, ScenePoint origin) => Math.Pow(point.X-origin.X, 2) + Math.Pow(point.Y-origin.Y, 2);

    public ScenePoint Qualify(QuestDefinition definition, QuestProgress? progress,
        QuestTransportRequest request, ushort level, ushort map, ScenePoint origin)
    {
        // Historical same-map free-NPC proposal API retained for old offline checks.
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
            || biology[0].Fields.Length != 71 || biology[0].Fields[10] is not ("3" or "5"))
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
