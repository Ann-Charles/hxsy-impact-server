using System.Collections.ObjectModel;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;

namespace Impact.Server.Persistence.ClientData;

public sealed record QuestSceneEventGraph(uint MapId, string SceneKey, uint RootEventId,
    IReadOnlyDictionary<uint, SceneEventProgram> Events)
{
    public IReadOnlyDictionary<uint, bool> InitialEventStates { get; init; } = new Dictionary<uint, bool>();
}
public sealed record QuestSceneEventLookup(QuestSceneEventGraph? Graph, string? Diagnostic);

// Immutable whole-closure qualification. IDs and coordinates are current resources;
// V15 supplies candidate routing, self selector, delays and normal-area association.
public sealed partial class ClientQuestSceneEventCatalog(ClientResourceCatalog resources)
{
    public const SceneEventCapabilities Capabilities = SceneEventCapabilities.PlayerCondition
        | SceneEventCapabilities.MonsterAction | SceneEventCapabilities.ScreenMessage
        | SceneEventCapabilities.PlayerBuff | SceneEventCapabilities.Cinematic
        | SceneEventCapabilities.TriggerEvent | SceneEventCapabilities.Transport | SceneEventCapabilities.EventState
        | SceneEventCapabilities.GeneratorCount | SceneEventCapabilities.GeneratorControl | SceneEventCapabilities.Equipment
        | SceneEventCapabilities.WorldAction | SceneEventCapabilities.Achievement;
    private readonly ClientDefinitionCache<(uint Npc, uint Event), QuestSceneEventLookup> cache = new();
    private readonly ClientDefinitionCache<(uint Map, uint Event), QuestSceneEventLookup> mapCache = new();
    private readonly CurrentSkillEffectCatalog effects = new(resources);
    private readonly ClientPresentationBrowseCatalog presentationResources = new(resources);
    public ClientSceneTransportCatalog Transports { get; } = new(resources);
    public ClientSceneGatewayCatalog Gateways { get; } = new(resources);
    public ClientQuestTravelCatalog Travel { get; } = new(resources);

    public QuestSceneEventLookup Get(uint startNpc, uint rootEvent) => cache.Get((startNpc, rootEvent), Compile);

    // ItemTriggerEvent already supplies the current map/event identity. Reuse
    // complete graph qualification without inventing an NPC or mission origin.
    public QuestSceneEventLookup GetForMap(uint mapId, uint rootEvent) =>
        mapCache.Get((mapId, rootEvent), CompileMap);

    public static uint OriginNpc(QuestDefinition mission, QuestPhase phase)
        => phase == QuestPhase.RewardAction && mission.FinishNpcId != 0 ? mission.FinishNpcId : mission.StartNpcId;

    public string? Validate(QuestDefinition mission, QuestInstruction instruction)
    {
        if (instruction.Name is "AcceptTime" or "RewardBuff")
            return GetMissionAction(mission, instruction).Diagnostic;
        var phase = mission.Scripts[QuestPhase.RewardAction].Instructions.Contains(instruction)
            ? QuestPhase.RewardAction : QuestPhase.AcceptAction;
        return Get(OriginNpc(mission, phase), uint.Parse(instruction.Arguments[1], CultureInfo.InvariantCulture)).Diagnostic;
    }

    public QuestSceneEventLookup GetQuestRoot(uint missionId, QuestPhase phase, int slot, uint npc, uint root)
    {
        if (root != uint.MaxValue) return Get(npc, root);
        var mission = new ClientQuestCatalog(resources).Get(missionId);
        var instruction = mission?.Scripts[phase].Instructions.SingleOrDefault(i => i.Slot == slot);
        return mission is not null && OriginNpc(mission, phase) == npc && instruction is not null
            ? GetMissionAction(mission, instruction) : new(null, "Quest effect root lost its original mission action.");
    }

    private readonly ClientDefinitionCache<(uint Mission, string Macro, int Slot), QuestSceneEventLookup> missionActions = new();
    private QuestSceneEventLookup GetMissionAction(QuestDefinition mission, QuestInstruction instruction)
        => missionActions.Get((mission.Id, instruction.Name, instruction.Slot), _ =>
        {
            QuestSceneEventLookup Reject(string reason) => new(null, $"mission={mission.Id},macro={instruction.Name},slot={instruction.Slot}: {reason}");
            var args = instruction.Arguments;
            if (instruction.Name is not ("AcceptTime" or "RewardBuff") || args.Count != (instruction.Name == "AcceptTime" ? 4 : 2)
                || !uint.TryParse(args[0], out var effectId)) return Reject("Invalid effect source.");
            var program = effects.Programs.Get(effectId).Program;
            if (program is null || program.Gaps.Count != 0) return Reject("Effect producer unavailable: " + string.Join(';', program?.Gaps ?? []));
            var phase = instruction.Name == "RewardBuff" ? QuestPhase.RewardAction : QuestPhase.AcceptAction;
            var maps = resources.GetMapsContainingBiology(OriginNpc(mission, phase));
            if (maps.Count != 1 || resources.GetSceneForMap(maps[0]) is not { } scene) return Reject("Ambiguous source map.");
            var duration = instruction.Name == "AcceptTime" ? checked(int.Parse(args[2], CultureInfo.InvariantCulture) * 10) : -2;
            // Local mapping: zero AcceptTime level selects the basic effect tier;
            // RewardBuff's second operand is its explicit current effect level.
            var level = instruction.Name == "AcceptTime" ? (ushort)1 : ushort.Parse(args[1], CultureInfo.InvariantCulture);
            var action = new ScenePlayerBuff(effectId, level, duration);
            return new(new(maps[0], scene, uint.MaxValue, new Dictionary<uint, SceneEventProgram>
                { [uint.MaxValue] = new(scene, uint.MaxValue, [new([], [action])]) }), null);
        });

    private QuestSceneEventLookup Compile((uint Npc, uint Event) key)
    {
        QuestSceneEventLookup Reject(string reason) => new(null, $"npc={key.Npc},root={key.Event}:{reason}");
        var maps = resources.GetMapsContainingBiology(key.Npc);
        if (maps.Count != 1)
            return Reject("task event origin is missing or ambiguous");
        var result = GetForMap(maps[0], key.Event);
        return result.Diagnostic is { } diagnostic ? Reject(diagnostic) : result;
    }

    private QuestSceneEventLookup CompileMap((uint Map, uint Event) key)
    {
        QuestSceneEventLookup Reject(string reason) => new(null, $"map={key.Map},root={key.Event}:{reason}");
        if (key.Map == 0 || resources.GetSceneForMap(key.Map) is not { } scene)
            return Reject("event map is missing or ambiguous");
        var rows = resources.GetSceneSection(scene, "event").GroupBy(r => r.ClientKey).ToDictionary(g => g.Key, g => g.ToArray());
        var placements = resources.GetSceneSection(scene, "biology").Select(r => r.ClientKey).ToHashSet();
        var programs = new Dictionary<uint, SceneEventProgram>();
        string? error = null; string? referenceError = null;
        bool Visit(uint id)
        {
            if (programs.ContainsKey(id)) return true;
            if (programs.Count >= 64) { error = "event graph exceeds bounded dispatch policy"; return false; }
            if (!rows.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out var found) || found.Length != 1)
            { error = $"event={id}:missing or ambiguous source"; return false; }
            var parsed = SceneEventCompiler.Compile(scene, new(found[0].ClientKey, Array.AsReadOnly(found[0].Fields)),
                Capabilities, p => placements.Contains(p.ToString(CultureInfo.InvariantCulture)),
                p => Text("T_Dialogue_cn.ini", "C_Dialogue.ini", p),
                p => Text("T_TextIndex_cn.ini", "C_TextIndex.ini", p), Resolve);
            if (parsed.Program is not { } program) { error = parsed.Diagnostic + (referenceError is null ? "" : "; " + referenceError); return false; }
            if (program.Branches.Any(b => b.Actions.Take(Math.Max(0, b.Actions.Count - 1))
                .OfType<ScenePlayerTransport>().Any(t => t.MapId != key.Map)))
            { error = $"event={id}:cross-map transport must be the terminal branch action"; return false; }
            foreach (var buff in program.Branches.SelectMany(b => b.Conditions).OfType<ScenePlayerBuffCondition>())
                if (resources.GetByClientId("C_Enchant.ini", buff.EffectId).Count != 1)
                { error = $"event={id}:missing or ambiguous BuffCheck effect={buff.EffectId}"; return false; }
            // Bound fan-out as well as unique definitions, before any durable task change.
            if (program.Branches.SelectMany(b => b.Actions).Count() > 64)
            { error = $"event={id}:too many actions"; return false; }
            foreach (var condition in program.Branches.SelectMany(b => b.Conditions).OfType<ScenePlayerEventCondition>())
                if (condition.Macro == "Event_If_MissionCheck" && resources.GetByClientId("C_Mission.ini", condition.Second).Count != 1)
                { error = $"event={id}:missing mission={condition.Second}"; return false; }
            // Collect the complete immutable closure before qualifying cycles.
            // A positive delayed continuation is not recursive execution; the
            // ordinary ordered progression owns its next deadline and retirement.
            programs.Add(id, program);
            foreach (var child in program.Branches.SelectMany(b => b.Actions).OfType<SceneTriggerEvent>())
                if (!Visit(child.EventId)) return false;
            foreach (var child in program.Branches.SelectMany(b => b.Actions).OfType<SceneClientTriggerRegistration>())
                if (!Visit(child.EventId)) return false;
            foreach (var child in program.Branches.SelectMany(b => b.Actions).OfType<SceneGeneratorPatrol>().SelectMany(value => value.ArrivalEvents))
                if (!Visit(child)) return false;
            return true;
        }
        SceneEventAction? Resolve(string macro, IReadOnlyList<string> args)
        {
            if (ResolveWorldAction(scene, macro, args, placements, reason => referenceError = reason) is { } world) return world;
            if (macro == "Event_PlayCutScene")
                return args.Count == 3 && args[1] == "13" && args[2] == "0"
                    && args[0].Length is > 0 and <= 128 && args[0].All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
                    ? new ScenePlayCutScene(args[0]) : null;
            var n = new uint[args.Count];
            for (var i = 0; i < n.Length; i++) if (!uint.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return null;
            if (macro == "Event_SetAchievement" && n.Length == 3 && n[0] > 0 && n[1] == 0 && n[2] == 0)
            {
                _ = new ClientAchievementCatalog(resources).Get(n[0]);
                return new ScenePlayerAchievement(n[0]);
            }
            if (macro == "Event_TriggerEvent" && n.Length == 3 && n[0] > 0 && n[1] <= 3600 && n[2] == 0)
                return new SceneTriggerEvent(n[0], n[1]);
            // Positive finite milliseconds must fit the current signed DWORD.
            if (macro == "Event_GiveBuff" && n.Length == 4 && n[0] == 13 && n[1] == 0 && n[2] > 0 && n[3] is > 0 and <= int.MaxValue / 1000)
            {
                var p = effects.Programs.Get(n[2]).Program;
                if (p is null || p.Gaps.Count != 0)
                    referenceError = $"effect={n[2]}:" + (p is null ? "missing current effect program" : string.Join(';', p.Gaps));
                // Self-control and its typed hidden system Start use the common
                // owner. Other children, periodic callbacks and formulas remain unavailable.
                // It joins the common scene effect owner; it never creates an icon-only buff.
                if (p is null || p.Gaps.Count != 0 || p.Definition.Kind is not (1 or 2)
                    || p.Start.Count != 0 || p.Once.Count != 0 || p.Conditions.Count != 0
                    || p.AttributeOverrides.Count != 0
                    || p.Definition.EventMacroSlots.Count != 0
                    || p.Definition.CandidatePeriodTenths != -1) return null;
                return new ScenePlayerBuff(n[2], 0, checked((int)n[3] * 10));
            }
            // V15 Mission TC_Event_DeleteBuff 55FFE0: self13 emits
            // remove_enchant(effect,0). Other selectors need separate owners.
            if (macro == "Event_DeleteBuff" && n.Length == 3 && n[0] == 13 && n[1] > 0 && n[2] == 0
                && resources.GetByClientId("C_Enchant.ini", n[1]).Count == 1)
                return new ScenePlayerBuffRemoval(n[1]);
            if (macro == "Event_BlackOut" && n.Length == 7 && n[3] == 13)
            {
                var texts = new List<(uint, uint)>();
                for (var i = 0; i < 3; i++)
                {
                    if (n[i] == 0 && n[i + 4] == 0) continue;
                    if (n[i] == 0 || n[i + 4] is 0 or > 3600 || Text("T_TextIndex_cn.ini", "C_TextIndex.ini", n[i]) is null) return null;
                    texts.Add((n[i], n[i + 4]));
                }
                return texts.Count == 0 ? null : new SceneBlackOut(texts.AsReadOnly());
            }
            if (macro == "Event_EquipOn" && n.Length == 7 && n[0] == 13 && n[4] == 80 && n[5] == 0 && n[6] == 0)
            {
                var ids = n.Skip(1).Take(3).Where(v => v != 0).ToArray();
                if (ids.Length != 0 && ids.All(id => resources.GetByClientId("C_Item.ini", id).Count == 1))
                    return new ScenePlayerEquipOwned(Array.AsReadOnly(ids));
            }
            // SourceMode54 uses the same canonical server transport admission as
            // an explicit local routing candidate. Preserve its original value;
            // its native presentation semantics are not equated with modes0/53.
            if (macro == "Event_Transport" && n.Length == 4 && n[1] > 0 && n[2] == 0 && n[3] is 0 or 53 or 54
                && Transports.Get(n[0], n[1]).Destination is { } destination)
                return new ScenePlayerTransport(n[0], n[1], destination.Position) { SourceMode = n[3] };
            return null;
        }
        if (!Visit(key.Event)) return Reject(error ?? "unqualified event");
        return SceneEventGraphQualification.Validate(programs, key.Event) is { } qualification ? Reject(qualification)
            : new(new(key.Map, scene, key.Event, new ReadOnlyDictionary<uint, SceneEventProgram>(programs))
            {
                InitialEventStates = new ReadOnlyDictionary<uint, bool>(rows.Where(r => r.Value.Length == 1
                    && uint.TryParse(r.Key, out _) && r.Value[0].Fields.Length > 1)
                    .ToDictionary(r => uint.Parse(r.Key, CultureInfo.InvariantCulture), r => r.Value[0].Fields[1] == "5"))
            }, null);
    }

    private string? Text(string translated, string original, uint id)
    {
        var rows = resources.GetByClientId(translated, id);
        var column = 1;
        if (rows.Count != 1)
        {
            rows = resources.GetByClientId(original, id);
            column = original == "C_TextIndex.ini" ? 2 : 1;
        }
        return rows.Count == 1 && rows[0].Fields.Length == column + 1 && rows[0].Fields[column] is { Length: > 0 and <= 1024 } text
            && !text.Contains('\0') && !text.Contains('%') ? text : null;
    }
}
