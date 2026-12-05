using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class QuestDungeonNaturalChainTests
{
    // Component driver of the production cursor and actual Map reservations.
    // It substitutes transport/RPC delivery, not graph actions or effect producers.
    private static ScenePlayerTransport RunDeathStory(SharedSceneInstance world, ScenePlayerLease player,
        Clock clock, ClientQuestSceneEventCatalog catalog)
    {
        var runs = new List<(QuestSceneEventGraph Graph, MapSceneEventOrigin Origin, MapSceneEventProgress Progress)>();
        var roots = new HashSet<uint>();
        var actions = 0;
        var transported = false;
        Capture();
        for (var tick = 0; tick < 60; tick++)
        {
            var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
            for (var turn = 0; turn < 1000; turn++)
            {
                Capture();
                var index = runs.FindIndex(run => MapSceneEventProgression.Dispatch(run.Progress, now) is not null);
                if (index < 0) break;
                var run = runs[index];
                var cursor = MapSceneEventProgression.Dispatch(run.Progress, now)!;
                var program = run.Graph.Events[cursor.EventId];
                var evaluate = cursor.BranchAccepted is null;
                var held = world.TryReserveMapAction(Guid.NewGuid(), player,
                    world.MapSceneEventParticipants(program, cursor.BranchIndex, cursor.ActionIndex, evaluate, run.Progress.Cursor is null))
                    ?? throw new InvalidOperationException("Actual post-death event participants are busy.");
                bool enabled = false, accepted = false;
                SceneEventAction? action = null;
                held.Inspect(() =>
                {
                    Require(world.PrepareScopedMapPlayerSceneEvents(held, run.Graph.InitialEventStates,
                        run.Graph.Events.Values, run.Graph.MapId, publishOnCompletion: true), "Post-death graph registration failed.");
                    Require(world.TryRetainMapSceneEventStep(held, program, cursor.BranchIndex, cursor.ActionIndex,
                        evaluate, run.Progress.Cursor is null), "Post-death ordered step was not retained.");
                    enabled = run.Progress.Cursor is not null || world.EvaluatePlayerSceneCondition(player, new SceneEventStateCondition(cursor.EventId, true));
                    var branch = program.Branches[cursor.BranchIndex];
                    accepted = !evaluate || enabled && branch.Conditions.All(condition =>
                    {
                        Require(condition is not ScenePlayerEventCondition, "Component driver must not invent Game role predicates.");
                        return world.EvaluatePlayerSceneCondition(player, condition);
                    });
                    if (enabled && cursor.BranchAccepted == true) action = branch.Actions[cursor.ActionIndex];
                    return true;
                });
                SceneMapPreparedEffects? buff = action is SceneAudienceAction { Action: ScenePlayerBuff or ScenePlayerBuffRemoval } audience
                    ? world.PrepareMapScriptBuff(held, audience) : null;
                var kill = action is SceneScriptKill scripted ? world.PrepareMapScriptKill(held, scripted) : null;
                Require(action is not SceneScriptKill { BiologyId: 55712 }, "Normal boss death was replaced by scripted kill.");
                world.RetainMapSceneEventAction(held, action);
                var position = action is ScenePlayerTransport sameMap
                    ? new MapGameSceneChange { Position = sameMap.Position,
                        PositionEpoch = MovementPackets.NextPositionEpoch(world.Snapshot().Actors.Single(a => a.ActorId == player.ActorId).MovementEpoch) } : null;
                held.Inspect(() => { world.ValidateMapBusinessChange(player, position); return true; });
                held.Install(() =>
                {
                    if (buff is not null) world.InstallMapEffectBatch(buff);
                    if (kill is not null) world.InstallMapGmDamage(kill);
                    world.InstallMapBusinessChange(player, position);
                    return true;
                });
                held.ConfirmCompletion(); held.ConfirmCompletion();
                if (action is ScenePlayerTransport transport)
                {
                    Require(transport.MapId == run.Origin.MapId, "Unexpected cross-map transfer before actual exit.");
                    Require(world.Snapshot().Actors.Single(a => a.ActorId == player.ActorId).Position == transport.Position,
                        "Actual authored same-map landing failed.");
                    transported = true;
                }
                if (action is SceneScreenMessage or SceneBlackOut or ScenePlayCutScene or SceneShowMessage or ScenePlaySound or SceneScreenEffect)
                    Require(SceneScriptPackets.Presentation(action).Length > 2, "Canonical story presentation has no native frame.");
                var step = new MapSceneEventStep(run.Origin, run.Progress, cursor, enabled, []);
                runs[index] = (run.Graph, run.Origin, MapSceneEventProgression.Advance(step, program, now, accepted));
                actions++;
            }
            if (runs.All(run => run.Progress.Completed) && world.PeekMapProducedSceneEvents(player).Count == 0) break;
            clock.Advance(TimeSpan.FromSeconds(1)); world.Snapshot();
        }
        Require(runs.All(run => run.Progress.Completed) && roots.SetEquals([201u, 256u]) && transported,
            "Natural death did not finish its canonical descendants and effect-produced same-map transport.");
        var snapshot = world.Snapshot();
        Require(!snapshot.Actors.Any(actor => actor.IsAlive && actor.PlacementId is 6 or 7 or 8 or 10 or 11 or 12)
            && snapshot.Actors.Any(actor => actor.IsAlive && actor.BiologyId == 62004),
            "Authored cleanup or common follower birth was lost after normal combat.");
        var gateway = catalog.Gateways.Get(622).Gateways.Single(value => value.EventId == 101);
        // Arrange physical gateway entry; pathfinding is outside this component test.
        var entry = world.TryReserveMapAction(Guid.NewGuid(), player, [])!;
        entry.Install(() => { world.InstallMapBusinessChange(player, new() { Position = gateway.Center,
            PositionEpoch = MovementPackets.NextPositionEpoch(world.Snapshot().Actors.Single(a => a.ActorId == player.ActorId).MovementEpoch) }); return true; });
        entry.ConfirmCompletion();
        Require(gateway.Contains(world.Snapshot().Actors.Single(a => a.ActorId == player.ActorId).Position), "Canonical gateway entry failed.");
        var exitGraph = catalog.GetForMap(622, gateway.EventId).Graph!;
        Require(exitGraph.Events[gateway.EventId].Branches[0].Conditions.All(c => world.EvaluatePlayerSceneCondition(player, c)),
            "Actual exit gateway predicates are not satisfied.");
        Console.WriteLine($"STORY PASS: original roots {string.Join(',', roots)}; {actions} ordered Map turns; common group Buff/callback, NPC cleanup, follower birth, authored landing and gateway{gateway.Id} entry predicates (pathfinding not exercised).");
        return exitGraph.Events[gateway.EventId].Branches[0].Actions.OfType<ScenePlayerTransport>().Single();

        void Capture()
        {
            var sources = world.PeekMapProducedSceneEvents(player).ToArray();
            if (sources.Length == 0) return;
            var capture = world.TryReserveMapAction(Guid.NewGuid(), player, [])!;
            capture.Inspect(() => { world.RetainMapProducedSceneEvents(capture, sources); return true; });
            capture.Install(() => true); capture.ConfirmCompletion();
            foreach (var source in sources)
            {
                Require(roots.Add(source.EventId), "Canonical story root was duplicated.");
                var graph = catalog.GetForMap(source.MapId, source.EventId).Graph!;
                var origin = new MapSceneEventOrigin(source.SourceId, MapSceneEventOriginKind.Runtime, source.MapId, source.EventId, 0, 0)
                    { OriginIdentity = source.SourceId };
                runs.Add((graph, origin, MapSceneEventProgression.Start(origin, Math.Max(clock.GetUtcNow().ToUnixTimeMilliseconds(), source.NotBeforeUtcMs))));
            }
        }
    }
}
