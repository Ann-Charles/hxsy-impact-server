using Impact.Game;
using Impact.Server.Hosting;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SceneEventCycleQualificationTests
{
    internal static object VerifyCanonical(ClientResourceCatalog resources)
    {
        var catalog = new ClientQuestSceneEventCatalog(resources);
        var lookup = catalog.GetForMap(2, 32);
        var graph = lookup.Graph ?? throw new InvalidDataException("Current farewell guide is blocked: " + lookup.Diagnostic);
        var program = graph.Events[32];
        Require(graph.Events.Count == 1 && program.Branches.Count == 1
            && program.Branches[0].Conditions.Single() is ScenePlayerEventCondition
                { Macro: "Event_If_MissionCheck", First: 26, Second: 3277, Third: 13 }
            && program.Branches[0].Actions.OfType<ScenePlayCutScene>().Single() is
                { FileName: "NewcutsceneEV_002_09", Type: 4 }
            && program.Branches[0].Actions.OfType<SceneTriggerEvent>().Single() is { EventId: 32, DelaySeconds: 9 },
            "Current guide's original condition, cinematic or callback changed.");

        var origin = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Runtime, 2, 32, 0, 0)
            { OriginIdentity = Guid.NewGuid() };
        long now = 1000; var progress = MapSceneEventProgression.Start(origin, now); var cinematicTurns = 0;
        for (var lap = 0; lap < 3; lap++)
        {
            // Simulate a late dispatch once: child deadlines must use the real
            // current turn, with no recursive catch-up against an old ancestor.
            if (lap == 1) now += 3000;
            for (var turn = 0; ; turn++)
            {
                Require(turn < 8, "A delayed guide lap failed to yield to its deadline.");
                var cursor = MapSceneEventProgression.Dispatch(progress, now)
                    ?? throw new InvalidDataException("Guide lost its due canonical callback.");
                if (cursor.BranchAccepted == true && program.Branches[cursor.BranchIndex].Actions[cursor.ActionIndex] is ScenePlayCutScene)
                    cinematicTurns++;
                progress = MapSceneEventProgression.Advance(new(origin, progress, cursor, true, []), program, now, true);
                if (progress.Cursor is null) break;
            }
            Require(progress.Pending.Count == 1 && !progress.Completed
                && progress.Pending[0].DueUtcMs == now + 9000
                && MapSceneEventProgression.Dispatch(progress, now + 8999) is null,
                "Guide multiplied its pending callbacks or ran before its actual deadline.");
            now += 9000;
        }
        Require(cinematicTurns == 3, "Guide's native cinematic was not dispatched once per lap.");

        var retained = progress;
        var stopped = MapSceneEventProgression.Advance(new(origin, progress,
            MapSceneEventProgression.Dispatch(progress, now)!, true, []), program, now, false);
        Require(stopped.Completed && stopped.Pending.Count == 0 && stopped.Cursor is null,
            "A failed current mission condition scheduled another guide lap.");
        var retired = GameSceneEventBusiness.RetireSceneGraphs(CharacterQuestAssetState.Empty with
            { SceneEventProgress = [new(origin, retained)] }, 2).SceneEventProgress.Single().Progress;
        Require(retired.Completed && retired.Pending.Count == 0 && retired.Cursor is null
            && retired.Termination == MapSceneEventTermination.SceneRetired,
            "Normal scene retirement retained the delayed guide callback.");

        Require(SceneEventGraphQualification.Validate(new Dictionary<uint, SceneEventProgram>
            { [1] = Program(1, new SceneTriggerEvent(2, 0)), [2] = Program(2, new SceneTriggerEvent(1, 1)) }, 1) is null,
            "A closed multi-event cycle with a positive lap delay was rejected.");
        Reject(new Dictionary<uint, SceneEventProgram> { [1] = Program(1, new SceneTriggerEvent(1, 0)) }, "zero-delay");
        Reject(new Dictionary<uint, SceneEventProgram> { [1] = Program(1, new SceneTriggerEvent(1, 9), new SceneTriggerEvent(1, 9)) }, "expanding");
        Reject(new Dictionary<uint, SceneEventProgram>
            { [1] = Program(1, new SceneTriggerEvent(1, 9), new SceneTriggerEvent(2, 1)), [2] = Program(2) }, "external");
        Require(SceneEventGraphQualification.Validate(BinaryClosure(10), 1) is null,
            "An acyclic closure within the existing callback budget was rejected.");
        Reject(BinaryClosure(11), "fan-out");
        var destination = catalog.Transports.Get(2, 32).Destination
            ?? throw new InvalidDataException("Current farewell transport lacks its canonical normal-area landing.");
        var gateway = catalog.Gateways.Get(2).Gateways.Single(value => value.Id == 87);
        Require(gateway.EventId == 47 && gateway.Contains(gateway.Center), "Current farewell endpoint lost its original gateway.");
        var finishLookup = catalog.GetForMap(2, gateway.EventId);
        var finish = finishLookup.Graph ?? throw new InvalidDataException("Current farewell endpoint graph is blocked: " + finishLookup.Diagnostic);
        Require(finish.Events.Keys.Order().SequenceEqual(new uint[] { 13, 24, 47 })
            && finish.Events[47].Branches.SelectMany(branch => branch.Actions).OfType<ScenePlayerBuff>()
                .Any(buff => buff.EffectId == 10977)
            && finish.Events[24].Branches.SelectMany(branch => branch.Actions).OfType<ScenePlayerTransport>().Single() is
                { MapId: 2, AreaId: 32, SourceMode: 54 } relocation && relocation.Position == destination.Position,
            "Farewell endpoint lost its real Buff producer, full cinematic closure or original SourceMode54 landing.");
        var mode54 = ScanMode54(resources, catalog);
        var talkTransport = VerifyTalkTransport(resources);
        return new { Map = graph.MapId, Root = graph.RootEventId, NativeCinematicTurns = cinematicTurns,
            SinglePendingContinuation = true, RealDispatchDeadline = true, FailedConditionStops = true,
            NormalRetirementClears = true, ZeroDelayRejected = true, ExpandingCycleRejected = true,
            ExternalCycleFanoutRejected = true, CallbackBudget = 1024,
            FinishGateway = gateway.Id, FinishEvents = finish.Events.Keys.Order().ToArray(), Mode54 = mode54,
            TalkTransport = talkTransport,
            Boundary = "Canonical graph + shared ordered progression; current role condition decision and native GUI are separate observations." };
    }

    private static object VerifyTalkTransport(ClientResourceCatalog resources)
    {
        var catalog = new ClientQuestCatalog(resources); var cases = 0;
        var threshold = checked((ushort)new ClientParameterCatalog(resources).GetNumericValue(1201));
        foreach (var mission in new uint[] { 3256, 3257 })
        {
            var definition = catalog.Get(mission)!; var progress = new QuestProgress(mission, QuestStatus.Active, 1);
            foreach (var objective in definition.Scripts[QuestPhase.Objective].Instructions)
            {
                var source = QuestItemTransfers.From(definition, objective, progress.Revision);
                Require(source.Kind == QuestItemTransferKind.Talk && source.NpcId != definition.FinishNpcId,
                    "Explicit current talk lost its native family5 objective identity.");
                var request = new QuestTransportRequest(checked((ushort)mission), 0, checked((ushort)source.NpcId), 0, 0, 0, 0);
                var maps = resources.GetMapsContainingBiology(source.NpcId);
                if (maps.Count != 1)
                {
                    // A dynamic/ambiguous NPC does not gain a made-up landing.
                    Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request, 1, 2, new(0, 0)));
                    continue;
                }
                var map = checked((ushort)maps[0]);
                var point = catalog.NpcTransport.Qualify(definition, progress, request, 1, map, new(0, 0));
                Require(float.IsFinite(point.X) && float.IsFinite(point.Y), "Talk NPC transport lost its canonical same-map position.");
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress with { Status = QuestStatus.Ready }, request, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress with { Status = QuestStatus.Completed }, request, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, null, request, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request, threshold, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request with { TargetId = 10219 }, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request with { MissionId = 3227 }, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request with { Context1 = 1 }, 1, map, point));
                Refuse(() => catalog.NpcTransport.Qualify(definition, progress, request, 1, ushort.MaxValue, point));
                var scripts = definition.Scripts.ToDictionary();
                scripts[QuestPhase.Objective] = new("", [objective with { Arguments = [source.NpcId.ToString()] }], null);
                Refuse(() => catalog.NpcTransport.Qualify(definition with { Scripts = scripts }, progress, request, 1, map, point));
                cases++;
            }
        }
        Require(cases == 6, "The two current directed talk families were not fully exercised.");
        return new { Missions = 2, ExplicitTalkTargets = cases, GuardsRetained = true,
            Boundary = "Existing native quick-transport admission only; no tracker movement, unlock progression, live relocation or GUI claim." };
    }

    private static object ScanMode54(ClientResourceCatalog resources, ClientQuestSceneEventCatalog catalog)
    {
        var rows = 0; var commands = 0; var explicitDestinations = 0; var canonicalDestinations = 0;
        var unresolved = new Dictionary<string, int>(); var examples = new List<object>();
        foreach (var source in resources.GetSourcesForSection("event"))
        foreach (var row in resources.GetSection(source, "event"))
        {
            if (row.Fields.Length < 4) continue;
            var matches = row.Fields[3].Split([':', '#'], StringSplitOptions.RemoveEmptyEntries)
                .Select(command => command.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length != 0 && parts[0] == "Event_Transport" && parts[^1] == "54").ToArray();
            if (matches.Length == 0) continue;
            rows++;
            foreach (var parts in matches)
            {
                commands++;
                var valid = parts.Length == 5 && uint.TryParse(parts[1], out var map) && map > 0
                    && uint.TryParse(parts[2], out var area) && area > 0 && parts[3] == "0";
                string? diagnostic = null;
                if (!valid) diagnostic = "non-explicit-or-unmapped-destination-operands";
                else
                {
                    explicitDestinations++;
                    var destination = catalog.Transports.Get(uint.Parse(parts[1]), uint.Parse(parts[2]));
                    diagnostic = destination.Diagnostic;
                    if (destination.Destination is not null) canonicalDestinations++;
                }
                if (diagnostic is null) continue;
                var category = valid ? "canonical-destination-unavailable" : diagnostic;
                unresolved[category] = unresolved.GetValueOrDefault(category) + 1;
                if (examples.Count < 8) examples.Add(new { Source = source, Row = row.SourceRow, Event = row.ClientKey,
                    Command = string.Join(' ', parts), Diagnostic = diagnostic });
            }
        }
        Require(commands != 0 && canonicalDestinations != 0, "Current SourceMode54 family was not scanned.");
        return new { SourceRows = rows, Commands = commands, ExplicitDestinations = explicitDestinations,
            CanonicalDestinations = canonicalDestinations, Unresolved = unresolved, Examples = examples,
            Boundary = "Raw SourceMode54 and canonical destination qualification only; other event macros, complete graphs, runtime transfers and GUI are not implied." };
    }

    private static Dictionary<uint, SceneEventProgram> BinaryClosure(uint count)
        => Enumerable.Range(1, checked((int)count)).ToDictionary(value => (uint)value, value => value == count
            ? Program((uint)value) : Program((uint)value, new SceneTriggerEvent((uint)value + 1, 0), new SceneTriggerEvent((uint)value + 1, 0)));
    private static SceneEventProgram Program(uint id, params SceneEventAction[] actions) => new("audit", id, [new([], actions)]);
    private static void Reject(Dictionary<uint, SceneEventProgram> programs, string diagnostic)
        => Require(SceneEventGraphQualification.Validate(programs, 1)?.Contains(diagnostic, StringComparison.Ordinal) == true,
            "Unsafe callback graph was accepted or lost its diagnostic: " + diagnostic);
    private static void Refuse(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidDataException("Unrelated or stale task transport was admitted."); }
    private static void Require(bool value, string reason) { if (!value) throw new InvalidDataException(reason); }
}
