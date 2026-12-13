using System.Runtime.CompilerServices;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private ClientQuestSceneEventCatalog MissionScripts => gameplay?.MissionScripts
        ?? throw new InvalidDataException("Map canonical event catalog is unavailable.");

    private sealed class SceneEventRuns
    {
        internal readonly object Gate = new();
        internal readonly Dictionary<Guid, MapSceneEventRegistration> Runs = new();
        internal Task? Work;
        internal bool Faulted;
        internal bool Closing;
        internal readonly Dictionary<Guid, long> DeferredRevisions = new();
        internal readonly Dictionary<Guid, long> DeferredUntilUtcMs = new();
        internal readonly HashSet<uint> OccupiedGateways = [];
        internal readonly Dictionary<uint, MapSceneEventProducedSource> CommittedGatewaySources = new();
        internal readonly HashSet<uint> AreaTravelGraphDiagnostics = [];
        internal readonly HashSet<uint> UnresolvedGatewayDiagnostics = [];
        internal long GatewaySequence;
        internal long? ProductionDeferredRevision;
        internal long ProductionDeferredUntilUtcMs;
        internal bool LastTurnWasProduction;
    }
    private sealed class PreparedEventStep(MapSceneEventStep step, QuestSceneEventGraph graph,
        SceneMapPreparedEffects? cut)
    {
        internal MapSceneEventStep Step { get; } = step;
        internal QuestSceneEventGraph Graph { get; } = graph;
        internal SceneMapPreparedEffects? Cut { get; } = cut;
        internal SceneMapPreparedEffects? WorldBuff;
        internal SceneMapGmDamage? ScriptKill;
        internal string? ResultHash;
        internal byte[][] Frames = [];
        internal byte[][] ClientTriggerFrames = [];
        internal bool Installed;
    }
    private readonly ConditionalWeakTable<ActorEntry, SceneEventRuns> sceneEventRuns = new();
    private readonly ConditionalWeakTable<SceneMapActionReservation, PreparedEventStep> sceneEventSteps = new();
    private readonly ConditionalWeakTable<SceneMapActionReservation, MapSceneEventProduction> sceneEventProductions = new();

    private QuestSceneEventGraph SceneEventGraph(MapSceneEventOrigin origin)
    {
        var lookup = origin.Kind == MapSceneEventOriginKind.Quest && origin.QuestKey is { } key
            ? MissionScripts.GetQuestRoot(key.MissionId, key.Phase, key.SourceSlot, origin.StartNpc, origin.RootEventId)
            : MissionScripts.GetForMap(origin.MapId, origin.RootEventId);
        return lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic);
    }

    private void QualifySceneEventRegistration(ActorEntry actor, SceneMapActionReservation reservation,
        MapSceneEventRegistration registration, bool publishOnCompletion)
    {
        var origin = registration.Origin;
        MapSceneEventProgression.Validate(registration.Progress);
        var graph = SceneEventGraph(origin);
        if (origin.RunId == Guid.Empty || origin.MapId != actor.Seed.MapClientId || graph.MapId != origin.MapId
            || graph.SceneKey != actor.Scene.Definition.World.Key.MapId || graph.RootEventId != origin.RootEventId
            || origin.DelaySeconds > 3600
            || registration.Progress.Pending.Any(item => !graph.Events.ContainsKey(item.EventId))
            || registration.Progress.Cursor is { } cursor && !graph.Events.ContainsKey(cursor.EventId)
            || !actor.Scene.Definition.World.PrepareScopedMapPlayerSceneEvents(reservation,
                graph.InitialEventStates, graph.Events.Values, graph.MapId, publishOnCompletion, requireAlive: false))
            throw new InvalidDataException("Scene event source changed its qualified original map, graph or progress.");
    }

    private void PrepareSceneEventRegistrations(ActorEntry actor, MapGameSceneCapabilities capabilities)
    {
        var action = RequireBusinessCapabilityAction(actor);
        var state = sceneEventRuns.GetValue(actor, _ => new());
        if (capabilities.SceneEvents.Count(value => !value.Progress.Completed) > 128
            || capabilities.SceneEvents.Select(value => value.Origin.RunId).Distinct().Count() != capabilities.SceneEvents.Count)
            throw new InvalidDataException("Actor scene event source budget exhausted or repeated before common preparation.");
        foreach (var registration in capabilities.SceneEvents)
            QualifySceneEventRegistration(actor, action.Reservation, registration, publishOnCompletion: true);
        var authorityRoots = capabilities.SceneEvents.Where(value => !value.Progress.Completed)
            .Select(value => value.Origin.RunId).ToHashSet();
        action.Reservation.RetainUntilSettlement(completed =>
        {
            if (!completed) return;
            lock (state.Gate)
            {
                foreach (var removed in state.Runs.Keys.Where(root => !authorityRoots.Contains(root)).ToArray())
                {
                    state.Runs.Remove(removed); state.DeferredRevisions.Remove(removed); state.DeferredUntilUtcMs.Remove(removed);
                }
                foreach (var registration in capabilities.SceneEvents) RegisterSceneEvent(actor, registration);
            }
        });
    }

    private void RegisterSceneEvent(ActorEntry actor, MapSceneEventRegistration registration)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            if (registration.Progress.Completed)
            {
                state.Runs.Remove(registration.Origin.RunId); state.DeferredRevisions.Remove(registration.Origin.RunId);
                state.DeferredUntilUtcMs.Remove(registration.Origin.RunId); return;
            }
            if (state.Runs.TryGetValue(registration.Origin.RunId, out var before))
            {
                if (before.Origin != registration.Origin)
                    throw new InvalidDataException("Scene graph registration changed its original outbox.");
                if (before.Progress.StepSequence > registration.Progress.StepSequence) return;
                if (before.Progress.StepSequence == registration.Progress.StepSequence
                    && ValueHash(before.Progress) != ValueHash(registration.Progress))
                    throw new InvalidDataException("Scene graph registration changed an accepted ordered prefix.");
            }
            if (!state.Runs.ContainsKey(registration.Origin.RunId) && state.Runs.Count >= 128)
                throw new InvalidDataException("Actor scene event source budget exhausted.");
            state.Runs[registration.Origin.RunId] = registration;
        }
    }

    private IReadOnlyList<CombatEffectEntity> GetSceneEventReservationTargets(ActorEntry actor,
        MapSceneEventRegistration? registration)
    {
        if (registration is null) return [];
        var dispatch = MapSceneEventProgression.Dispatch(registration.Progress, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            ?? throw new InvalidDataException("Scene graph source is not due.");
        var graph = SceneEventGraph(registration.Origin);
        WarmSceneEventTransports(graph);
        if (!graph.Events.TryGetValue(dispatch.EventId, out var program))
            throw new InvalidDataException("Scene graph source lost its canonical program.");
        return actor.Scene.Definition.World.MapSceneEventParticipants(program, dispatch.BranchIndex,
            dispatch.ActionIndex, dispatch.BranchAccepted is null, registration.Progress.Cursor is null);
    }

    private MapSceneEventStep CaptureSceneEventStep(ActorEntry actor, SceneMapActionReservation reservation,
        MapSceneEventRegistration registration, long capturedUtcMs)
    {
        if (!reservation.BeforeSource.IsAlive)
            throw new MapSceneEventSourceUnavailableException("Scene event source awaits a live incarnation before common admission.");
        QualifySceneEventRegistration(actor, reservation, registration, publishOnCompletion: true);
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
            if (!state.Runs.TryGetValue(registration.Origin.RunId, out var live) || ValueHash(live) != ValueHash(registration))
                throw new MapSceneEventSourceUnavailableException("Scene graph source was replaced or retired before common admission.");
        var graph = SceneEventGraph(registration.Origin);
        var cursor = MapSceneEventProgression.Dispatch(registration.Progress, capturedUtcMs)
            ?? throw new InvalidDataException("Scene graph turn is not due at its original capture.");
        var program = graph.Events[cursor.EventId];
        var world = actor.Scene.Definition.World;
        if (!world.TryRetainMapSceneEventStep(reservation, program, cursor.BranchIndex, cursor.ActionIndex,
            cursor.BranchAccepted is null, registration.Progress.Cursor is null))
            throw new IOException("A related scene event or generator owns this turn; retry its original source.");
        var branch = program.Branches[cursor.BranchIndex];
        var enabled = registration.Progress.Cursor is not null
            || world.EvaluatePlayerSceneCondition(actor.Lease, new SceneEventStateCondition(cursor.EventId, true));
        var conditions = cursor.BranchAccepted is null ? branch.Conditions.Select((condition, index) => (condition, index))
            .Where(pair => pair.condition is not (ScenePlayerEventCondition or ScenePlayerBuffCondition))
            .Select(pair => new MapSceneEventConditionFact(pair.index, world.EvaluatePlayerSceneCondition(actor.Lease, pair.condition))).ToArray() : [];
        SceneMapPreparedEffects? cut = null;
        SceneMapPreparedEffects? worldBuff = null;
        SceneMapGmDamage? scriptKill = null;
        MapGameSelfItemFact? facts = null;
        if (enabled && cursor.BranchAccepted == true && branch.Actions[cursor.ActionIndex] is ScenePlayerBuff buff)
        {
            world.PrepareMapScriptEffectEvents(reservation, buff.EffectId);
            if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(world, actor.Lease, gameplay!.TargetSkills,
                out var runtime, out var sourceKeys)) throw new InvalidDataException("Scene event shared effect owner is unavailable.");
            var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
            cut = world.PrepareMapSelfItemEffectBatch(reservation, runtime!,
                [new(buff.EffectId, self, self, buff.Level, buff.Stack, buff.DurationTenths)
                    { RestoreWithoutOnce = buff.RestoreWithoutOnce, PersistSelfEffect = true }],
                result => CurrentOrdinaryEffectBuffBindings.Resolve(result, transition => sourceKeys!.GetValueOrDefault(
                    (transition.Change.After ?? transition.Change.Before).Caster), "Current scene event; original common Map effect lifecycle"),
                requireItemControls: false, sceneEventsPersisted: false);
            var player = reservation.BeforeSource with { Attributes = null, CombatCache = null, OffensiveCache = null,
                CombatCacheRevision = 0, OffensiveCacheRevision = 0, PatrolMotion = null, AiState = null };
            facts = new(reservation.OperationId, 0, 0, player, cut.CapturedElapsed.Ticks, false,
                cut.Result.Outcomes.Select(value => new MapSelfItemApplication(value.Application.EffectId,
                    value.Application.Caster, value.Application.Target, value.Application.Level, value.Application.StackDelta,
                    value.Application.DurationTenths, value.Application.PersistSelfEffect, value.Accepted, value.Suppressed, value.Reason)).ToArray(),
                cut.Result.Transitions.Select(value => new MapSelfItemTransition(value.Owner, value.Change.Kind,
                    Instance(value.Change.Before), value.Change.After is { } after ? Instance(after) : null)).ToArray(), [],
                cut.ProposedKnownStates.GetValueOrDefault(self) ?? throw new InvalidDataException("Scene event accepted effect state is unavailable."), []);
        }
        else if (enabled && cursor.BranchAccepted == true)
            switch (branch.Actions[cursor.ActionIndex])
            {
                case SceneAudienceAction { Action: ScenePlayerBuff or ScenePlayerBuffRemoval } audience:
                    worldBuff = world.PrepareMapScriptBuff(reservation, audience);
                    if (worldBuff is not null && audience is { Selector: 31, Action: ScenePlayerBuff })
                    {
                        var self = new CombatEffectEntity(actor.Lease.ActorId, actor.Lease.Token);
                        var selfOutcomes = worldBuff.Result.Outcomes
                            .Where(value => value.Application.Target == self && value.Application.PersistSelfEffect
                                && value.Accepted && !value.Suppressed)
                            .Select(value => new MapSelfItemApplication(value.Application.EffectId,
                                value.Application.Caster, value.Application.Target, value.Application.Level, value.Application.StackDelta,
                                value.Application.DurationTenths, value.Application.PersistSelfEffect, value.Accepted, value.Suppressed, value.Reason))
                            .ToArray();
                        if (selfOutcomes.Length == 1 && worldBuff.ProposedKnownStates.TryGetValue(self, out var selfKnownState))
                        {
                            var player = reservation.BeforeSource with { Attributes = null, CombatCache = null, OffensiveCache = null,
                                CombatCacheRevision = 0, OffensiveCacheRevision = 0, PatrolMotion = null, AiState = null };
                            var selfTransitions = worldBuff.Result.Transitions
                                .Where(value => value.Owner == self)
                                .Select(value => new MapSelfItemTransition(value.Owner, value.Change.Kind,
                                    Instance(value.Change.Before), value.Change.After is { } after ? Instance(after) : null))
                                .ToArray();
                            facts = new(reservation.OperationId, 0, 0, player, worldBuff.CapturedElapsed.Ticks, false,
                                selfOutcomes, selfTransitions, [], selfKnownState, []);
                        }
                    }
                    break;
                case SceneScriptKill kill:
                    scriptKill = world.PrepareMapScriptKill(reservation, kill); break;
            }
        var step = new MapSceneEventStep(registration.Origin, registration.Progress, cursor, enabled, conditions) { SelfBuff = facts };
        var trigger = enabled && cursor.BranchAccepted == true
            ? PrepareClientTriggerAction(actor, reservation, step, branch.Actions[cursor.ActionIndex]) : (Frames: Array.Empty<byte[]>(), Source: (MapSceneClientTriggerSource?)null);
        step = step with { ClientTrigger = trigger.Source };
        var prepared = new PreparedEventStep(step, graph, cut)
        {
            ClientTriggerFrames = trigger.Frames,
            WorldBuff = worldBuff,
            ScriptKill = scriptKill
        };
        sceneEventSteps.Add(reservation, prepared);
        return step;
    }

    private void ValidateSceneEventStep(ActorEntry actor, MapAssetView view)
    {
        var action = RequireBusinessCapabilityAction(actor);
        if (action.Business!.Production is { } production)
        {
            if (!sceneEventProductions.TryGetValue(action.Reservation, out var fixedProduction)
                || ValueHash(fixedProduction) != ValueHash(production) || view.SceneChange?.Production is not { } productionResult
                || ValueHash(productionResult) != ValueHash(production))
                throw new InvalidDataException("Scene event production changed its actual retained source prefix.");
            // Game accepts the whole durable pending queue in this common
            // proposal. Its bounded execution window need not dispatch every
            // accepted root immediately; the producer cut remains exact.
            return;
        }
        if (view.SceneChange?.Production is not null) throw new InvalidDataException("Unsolicited scene event production result.");
        if (action.Business!.EventStep is not { } source)
        {
            if (view.SceneChange?.EventStep is not null) throw new InvalidDataException("Unsolicited scene event result.");
            return;
        }
        var result = view.SceneChange?.EventStep ?? throw new InvalidDataException("Scene event role result is missing.");
        if (!sceneEventSteps.TryGetValue(action.Reservation, out var prepared) || ValueHash(source) != ValueHash(prepared.Step)
            || result.Origin != source.Origin || result.SourceHash != ValueHash(source))
            throw new InvalidDataException("Scene event result changed its original reserved Map source.");
        var hash = ValueHash(result);
        if (prepared.ResultHash is not null)
        {
            if (prepared.ResultHash != hash) throw new InvalidDataException("Scene event result changed on replay.");
            return;
        }
        var program = prepared.Graph.Events[source.Dispatch.EventId];
        var branch = program.Branches[source.Dispatch.BranchIndex];
        var sceneConditions = source.SceneConditions.ToDictionary(value => value.ConditionIndex, value => value.Satisfied);
        if (source.Dispatch.BranchAccepted is null && result.BranchAccepted && sceneConditions.Values.Any(value => !value))
            throw new InvalidDataException("Scene event branch bypassed an actual frozen Map predicate.");
        var graphAction = source.EventEnabled && source.Dispatch.BranchAccepted == true
            ? branch.Actions[source.Dispatch.ActionIndex] : null;
        var transfer = graphAction is ScenePlayerTransport transport && transport.MapId != source.Origin.MapId;
        var expected = MapSceneEventProgression.Advance(source, program, action.Business.Facts.CapturedUtcMs,
            result.BranchAccepted, transfer);
        if (ValueHash(expected) != ValueHash(result.After))
            throw new InvalidDataException("Scene event result changed its canonical child ordering or accepted cursor.");
        if (prepared.Cut is { } cut) actor.Scene.Definition.World.ValidateMapSelfItemEffects(cut);
        if (prepared.WorldBuff is { } worldBuff) actor.Scene.Definition.World.ValidateMapEffectBatch(worldBuff);
        actor.Scene.Definition.World.RetainMapSceneEventAction(action.Reservation, graphAction);
        prepared.Frames = graphAction switch
        {
            SceneScreenMessage message => [SceneScriptPackets.ScreenMessage(message.Text)],
            SceneBlackOut blackOut => [SceneScriptPackets.BlackOut(blackOut.Texts)],
            ScenePlayCutScene cutScene => [SceneScriptPackets.CutScene(cutScene.FileName, cutScene.Type)],
            SceneShowMessage or ScenePlaySound or SceneScreenEffect => [SceneScriptPackets.Presentation(graphAction)],
            _ => []
        };
        if (prepared.ClientTriggerFrames.Length != 0) prepared.Frames = [.. prepared.Frames, .. prepared.ClientTriggerFrames];
        action.Reservation.RetainUntilSettlement(completed =>
        {
            if (completed) RegisterSceneEvent(actor, new(result.Origin, result.After));
        });
        prepared.ResultHash = hash;
    }

    private void InstallSceneEventStep(ActorEntry actor, MapAssetView view)
    {
        if (view.SceneChange?.EventStep is null) return;
        var action = RequireBusinessCapabilityAction(actor);
        if (!sceneEventSteps.TryGetValue(action.Reservation, out var prepared) || prepared.ResultHash is null || prepared.Installed)
            throw new InvalidDataException("Scene event installation has no original compiled ordered step.");
        if (prepared.Cut is { } cut) actor.Scene.Definition.World.InstallMapSelfItemEffects(cut);
        if (prepared.WorldBuff is { } worldBuff) actor.Scene.Definition.World.InstallMapEffectBatch(worldBuff);
        if (prepared.ScriptKill is { } kill) actor.Scene.Definition.World.InstallMapGmDamage(kill);
        prepared.Installed = true;
    }

    private byte[][] SceneEventBusinessFrames(ActionEntry action)
        => sceneEventSteps.TryGetValue(action.Reservation, out var prepared) && prepared.Installed ? prepared.Frames : [];

    private void StartBusinessSceneEvents(ActorEntry actor)
    {
        if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null || actor.SubmitBusiness is null) return;
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            if (state.Closing || state.Faulted || state.Work is { IsCompleted: false }) return;
            state.Work = RunSceneEventTurnAsync(actor, state);
        }
    }

    private async Task RunSceneEventTurnAsync(ActorEntry actor, SceneEventRuns state)
    {
        await Task.Yield();
        lock (state.Gate) if (state.Closing) return;
        // World snapshots and cold catalog reads happen with no scheduling or
        // scene gate held; release callbacks never invert those gate orders.
        try
        {
            for (var turn = 0; turn < 32; turn++)
            {
                if (!actor.Active || !actor.Ready || actor.Retiring || actor.Transfer is not null) return;
                lock (state.Gate) if (state.Closing || state.Faulted) return;
                MapSceneEventRegistration? due;
                var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                lock (state.Gate)
                    due = state.Runs.Values.Where(run => MapSceneEventProgression.Dispatch(run.Progress, now) is not null)
                        .Where(run => !state.DeferredRevisions.TryGetValue(run.Origin.RunId, out var revision)
                            || revision != actor.AssetView.AssetRevision || state.DeferredUntilUtcMs.GetValueOrDefault(run.Origin.RunId) <= now)
                        .OrderBy(run => run.Progress.Pending.Count == 0 ? 0 : run.Progress.Pending.Min(value => value.DueUtcMs))
                        .ThenBy(run => run.Origin.RunId).FirstOrDefault();
                if (!actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _) || !player.IsAlive) due = null;
                if (HasSceneEventProduction(actor) && (due is null || !state.LastTurnWasProduction))
                {
                    state.LastTurnWasProduction = true;
                    await ProduceBusinessSceneEventsAsync(actor, state).ConfigureAwait(false);
                    continue;
                }
                state.LastTurnWasProduction = false;
                if (due is null) break;
                await AdvanceBusinessSceneEventAsync(actor, state, due).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            lock (state.Gate) state.Faulted = true;
            log($"Map scene event producer qualification retained: actor={actor.Admission.Actor}: {error.Message}");
        }
    }

    private void RegisterAdmissionSceneEvents(ActorEntry actor)
    {
        actor.Scene.Definition.World.EnableMapSceneEventProduction();
        if (actor.Seed.SceneEvents.Count > 128)
            throw new InvalidDataException("Admission scene event roots exceed the actor budget.");
        foreach (var registration in actor.Seed.SceneEvents)
        {
            MapSceneEventProgression.Validate(registration.Progress);
            if (registration.Origin.MapId != actor.Seed.MapClientId)
                throw new InvalidDataException("Admission scene event belongs to another map.");
            RegisterSceneEvent(actor, registration);
        }
    }

    private async Task WaitForSceneEventWorkAsync(ActorEntry actor, CancellationToken cancellationToken)
    {
        if (!sceneEventRuns.TryGetValue(actor, out var state)) return;
        Task? work;
        lock (state.Gate) { state.Closing = true; work = state.Work; }
        if (work is not null) await work.WaitAsync(cancellationToken).ConfigureAwait(false);
        RetireClientTriggerSlot(actor);
    }

    private void DeferSceneEventStep(ActorEntry actor, MapSceneEventRegistration registration)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            state.DeferredRevisions[registration.Origin.RunId] = actor.AssetView.AssetRevision;
            state.DeferredUntilUtcMs[registration.Origin.RunId] = checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1000);
        }
    }

    private async Task AdvanceBusinessSceneEventAsync(ActorEntry actor, SceneEventRuns state, MapSceneEventRegistration registration)
    {
        await Task.Yield();
        try
        {
            await ExecuteGameBusinessAsync(actor, 0, [], MapGameBusinessSourceKind.SceneEventStep, registration).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // An unknown decision retains the exact operation and its queue
            // prefix. A new random root must never re-run this action.
            lock (state.Gate) state.Faulted = true;
            log($"Map scene event original turn retained: actor={actor.Admission.Actor},run={registration.Origin.RunId},step={registration.Progress.StepSequence}: {error.Message}");
        }
    }

    private SceneTransportDestination QualifySceneTransport(uint mapId, uint areaId, long instanceId, bool missionAdmission)
    {
        var lookup = MissionScripts.Transports.Get(mapId, areaId);
        var destination = lookup.Destination ?? throw new InvalidDataException(lookup.Diagnostic);
        var scene = worlds.Get(destination.MapId, instanceId);
        if (scene.Definition.World.Key.MapId != destination.SceneKey
            || scene.Definition.World.Key.InstanceId != instanceId || !LocalSceneRegistry.ValidPosition(destination.Position))
            throw new InvalidDataException("Map transfer destination differs from its canonical map, instance or landing.");
        if (missionAdmission)
            MissionScripts.QualifyMissionEntry(mapId, destination.Position, scene.Definition.World.ReadGeneratorStates());
        return destination;
    }

    private void WarmSceneEventTransports(QuestSceneEventGraph graph)
    {
        foreach (var buff in graph.Events.Values.SelectMany(program => program.Branches)
            .SelectMany(branch => branch.Actions).OfType<ScenePlayerBuff>())
            if (gameplay!.TargetSkills.Effects.Programs.Get(buff.EffectId).Program is not { Gaps.Count: 0 })
                throw new InvalidDataException($"Scene event effect has no qualified current program: {buff.EffectId}.");
        foreach (var transport in graph.Events.Values.SelectMany(program => program.Branches)
            .SelectMany(branch => branch.Actions).OfType<ScenePlayerTransport>())
            QualifySceneTransport(transport.MapId, transport.AreaId, 0, false);
    }

    private void PrepareBusinessSceneEventResources(ActorEntry actor, MapAssetView view)
    {
        _ = actor;
        if (view.SceneChange?.Capabilities is not { } capabilities) return;
        foreach (var registration in capabilities.SceneEvents) WarmSceneEventTransports(SceneEventGraph(registration.Origin));
        foreach (var source in capabilities.QuestEvents)
        {
            var lookup = MissionScripts.GetQuestRoot(source.Key.MissionId, source.Key.Phase, source.Key.SourceSlot,
                source.StartNpc, source.EventId);
            WarmSceneEventTransports(lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic));
        }
    }

    public SceneTransportDestination PrepareTransferDestination(MapGameTransferIntent intent)
    {
        if (intent.Identity == Guid.Empty || intent.MapClientId == 0 || intent.InstanceId < 0)
            throw new InvalidDataException("Map transfer source has no fixed root or destination.");
        SceneTransportDestination destination;
        if (intent.AreaId != 0)
            destination = QualifySceneTransport(intent.MapClientId, intent.AreaId, intent.InstanceId, intent.InstanceId != 0);
        else
        {
            if (intent.EntryEventId != 0) throw new InvalidDataException("A map-only transfer cannot invent an arrival area event.");
            var scene = worlds.Get(intent.MapClientId, intent.InstanceId);
            var landing = scene.LandingPoint ?? throw new InvalidDataException("Map transfer destination has no canonical landing.");
            if (!LocalSceneRegistry.ValidPosition(landing)) throw new InvalidDataException("Map transfer landing is unavailable.");
            destination = new(intent.MapClientId, scene.Definition.World.Key.MapId, 0, landing, 0);
        }
        if (intent.EntryEventId != 0)
        {
            var lookup = MissionScripts.GetForMap(intent.MapClientId, intent.EntryEventId);
            WarmSceneEventTransports(lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic));
            destination = destination with { EntryEventId = intent.EntryEventId };
        }
        return destination;
    }

    private void PrepareBusinessTransferDestination(ActorEntry actor, MapAssetView view, MapGameBusinessRequest originalSource)
    {
        PrepareBusinessSceneEventResources(actor, view);
        if (view.SceneChange?.Transfer is { } transfer)
        {
            if (ClientQuestSceneEventCatalog.IsQuestRunInstance(transfer.InstanceId)
                && (transfer.Identity != originalSource.OperationId || originalSource.Binding.Actor != actor.Admission.Actor))
                throw new InvalidDataException("Transfer lost its original retained actor/source before destination qualification.");
            worlds.BindQuestRunSource(transfer.MapClientId, transfer.InstanceId,
                actor.Seed.Owner.Key.CharacterId, transfer.Identity);
            var destination = originalSource.Plaintext.Length >= 2
                && new Impact.Server.Protocol.PacketReader(originalSource.Plaintext).U16() == Impact.Server.Protocol.QuestTransportPackets.RequestMessage
                && gmMapTransfers.TryGetValue(actor, out var taskTransfer) && taskTransfer.Root == originalSource.OperationId
                    ? taskTransfer.Destination : PrepareTransferDestination(transfer);
            var location = transfer.Destination ?? throw new InvalidDataException("Transfer lacks its proposed original destination checkpoint.");
            if (location.MapClientId != destination.MapId || location.SceneKey != destination.SceneKey
                || location.InstanceId != transfer.InstanceId || location.Position != destination.Position
                || originalSource.Binding.Actor != actor.Admission.Actor
                || location.UpdatedUtcMs != originalSource.Facts.CapturedUtcMs)
                throw new InvalidDataException("Transfer changed the canonical destination, instance, landing or original capture time.");
        }
    }

    private bool HasSceneEventProduction(ActorEntry actor)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
            if (state.ProductionDeferredRevision == actor.AssetView.AssetRevision
                && state.ProductionDeferredUntilUtcMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return false;
        if (actor.Scene.Definition.World.PeekMapProducedSceneEvents(actor.Lease).Count != 0) return true;
        if (!actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _) || !player.IsAlive) return false;
        var gateways = MissionScripts.Gateways.Get(actor.Seed.MapClientId).Gateways;
        lock (state.Gate)
        foreach (var gateway in gateways.Where(value => !value.RequiresNativeActivation))
        {
            if (!ObserveGatewayBoundary(state, gateway, player.Position)) continue;
            var lookup = MissionScripts.GetForMap(actor.Seed.MapClientId, gateway.EventId);
            if (lookup.Graph is null && !MissionScripts.Travel.References(actor.Seed.MapClientId, gateway.EventId))
            {
                ReportUnresolvedGatewayGraphDiagnostic(actor, gateway.EventId, lookup.Diagnostic);
                if (SceneGatewayBoundaryPolicy.CommittedOccupancy(gateway.FiresOnLeave)) state.OccupiedGateways.Add(gateway.Id);
                else state.OccupiedGateways.Remove(gateway.Id);
                continue;
            }
            return true;
        }
        return false;
    }

    private void WarmSceneEventProduction(ActorEntry actor)
    {
        foreach (var source in actor.Scene.Definition.World.PeekMapProducedSceneEvents(actor.Lease))
        {
            var lookup = MissionScripts.GetForMap(source.MapId, source.EventId);
            WarmSceneEventTransports(lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic));
        }
        if (!actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _)) return;
        var state = sceneEventRuns.GetValue(actor, _ => new());
        SceneGateway[] pending;
        lock (state.Gate) pending = MissionScripts.Gateways.Get(actor.Seed.MapClientId).Gateways
            .Where(value => !value.RequiresNativeActivation && ObserveGatewayBoundary(state, value, player.Position)).ToArray();
        foreach (var gateway in pending)
        {
            var lookup = MissionScripts.GetForMap(actor.Seed.MapClientId, gateway.EventId);
            if (lookup.Graph is { } graph) WarmSceneEventTransports(graph);
            else if (MissionScripts.Travel.References(actor.Seed.MapClientId, gateway.EventId))
                ReportAreaTravelGraphDiagnostic(actor, gateway.EventId, lookup.Diagnostic);
            else
                ReportUnresolvedGatewayGraphDiagnostic(actor, gateway.EventId, lookup.Diagnostic);
        }
    }

    private void ReportAreaTravelGraphDiagnostic(ActorEntry actor, uint eventId, string? diagnostic)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
            if (!state.AreaTravelGraphDiagnostics.Add(eventId)) return;
        log($"Map AreaTravel geometry source admitted with unresolved presentation graph: actor={actor.Admission.Actor},"
            + $"map={actor.Seed.MapClientId},event={eventId}: {diagnostic}");
    }

    private void ReportUnresolvedGatewayGraphDiagnostic(ActorEntry actor, uint eventId, string? diagnostic)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
            if (!state.UnresolvedGatewayDiagnostics.Add(eventId)) return;
        log($"Map automatic gateway skipped with unresolved presentation graph: actor={actor.Admission.Actor},"
            + $"map={actor.Seed.MapClientId},event={eventId}: {diagnostic}");
    }

    private MapSceneEventProduction CaptureSceneEventProduction(ActorEntry actor, SceneMapActionReservation reservation)
    {
        var world = actor.Scene.Definition.World;
        var sources = world.PeekMapProducedSceneEvents(actor.Lease).ToList();
        world.RetainMapProducedSceneEvents(reservation, sources.ToArray());
        var state = sceneEventRuns.GetValue(actor, _ => new());
        var crossed = new List<SceneGateway>();
        lock (state.Gate)
        {
            foreach (var gateway in MissionScripts.Gateways.Get(actor.Seed.MapClientId).Gateways.Where(value => !value.RequiresNativeActivation))
            {
                if (!reservation.BeforeSource.IsAlive) break;
                if (sources.Count >= 32) break;
                if (!ObserveGatewayBoundary(state, gateway, reservation.BeforeSource.Position)) continue;
                var lookup = MissionScripts.GetForMap(actor.Seed.MapClientId, gateway.EventId);
                if (lookup.Graph is null)
                {
                    if (!MissionScripts.Travel.References(actor.Seed.MapClientId, gateway.EventId))
                    {
                        ReportUnresolvedGatewayGraphDiagnostic(actor, gateway.EventId, lookup.Diagnostic);
                        if (SceneGatewayBoundaryPolicy.CommittedOccupancy(gateway.FiresOnLeave)) state.OccupiedGateways.Add(gateway.Id);
                        else state.OccupiedGateways.Remove(gateway.Id);
                        continue;
                    }
                    ReportAreaTravelGraphDiagnostic(actor, gateway.EventId, lookup.Diagnostic);
                }
                sources.Add(new(Guid.NewGuid(), checked(++state.GatewaySequence), actor.Seed.MapClientId,
                    gateway.EventId, actor.Lease, actor.Lease.Token, gateway.Id));
                crossed.Add(gateway);
            }
        }
        if (sources.Count == 0)
            throw new MapSceneEventSourceUnavailableException("Scene event source lost its canonical gateway boundary before common admission.");
        var production = new MapSceneEventProduction(reservation.OperationId, sources.ToArray());
        sceneEventProductions.Add(reservation, production);
        reservation.RetainUntilSettlement(completed =>
        {
            if (!completed) return;
            lock (state.Gate)
                foreach (var gateway in crossed)
                {
                    if (SceneGatewayBoundaryPolicy.CommittedOccupancy(gateway.FiresOnLeave)) state.OccupiedGateways.Add(gateway.Id);
                    else state.OccupiedGateways.Remove(gateway.Id);
                    state.CommittedGatewaySources[gateway.Id] = sources.Last(value => value.GatewayId == gateway.Id);
                }
        });
        return production;
    }

    private static bool ObserveGatewayBoundary(SceneEventRuns state, SceneGateway gateway, ScenePoint position)
    {
        var observed = SceneGatewayBoundaryPolicy.Observe(gateway.FiresOnLeave,
            state.OccupiedGateways.Contains(gateway.Id), gateway.Contains(position));
        if (observed.Occupied) state.OccupiedGateways.Add(gateway.Id);
        else state.OccupiedGateways.Remove(gateway.Id);
        return observed.Fires;
    }

    private bool WarmNativeGatewayActivation(ActorEntry actor, byte[] plaintext, long inputPrefix)
    {
        var input = SceneGatewayActivationPackets.ReadFrame(plaintext);
        if (!actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out var player, out _))
            throw new InvalidDataException("A native gateway interaction lost its original Map owner.");
        if (!player.IsAlive)
            throw new NativeGatewayActivationRefused(input, player.Position, "warm", "Native gateway interaction requires a living source.");
        try
        {
            if (input.SelectedNode == 0)
            {
                var hasInteractive = MissionScripts.Gateways.Get(actor.Seed.MapClientId).Gateways.Any(gateway =>
                    gateway.RequiresNativeActivation && gateway.MatchesNativeReport(input.RootEvent) && gateway.Contains(player.Position));
                if (!hasInteractive)
                {
                    ObserveAutomaticGatewayActivation(actor, player.Position, input, inputPrefix);
                    return true;
                }
            }
            var selected = MissionScripts.Gateways.QualifyNative(actor.Seed.MapClientId, player.Position, input, MissionScripts);
            WarmSceneEventTransports(MissionScripts.GetForMap(actor.Seed.MapClientId, selected.EventId).Graph!);
            return false;
        }
        catch (InvalidDataException error)
        { throw new NativeGatewayActivationRefused(input, player.Position, "warm", error.Message); }
    }

    private void ObserveAutomaticGatewayActivation(ActorEntry actor, ScenePoint position,
        SceneGatewayActivation input, long inputPrefix)
    {
        if (input.RootEvent == 0 || input.SelectedNode != 0 || input.ActivationKind is not (0 or 1))
            throw new InvalidDataException("Automatic gateway report has an unsupported original root/node/kind.");
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            var matches = MissionScripts.Gateways.Get(actor.Seed.MapClientId).Gateways.Where(gateway =>
                !gateway.RequiresNativeActivation && gateway.MatchesNativeReport(input.RootEvent)
                && gateway.SourceKindRaw == input.ActivationKind
                && ((gateway.FiresOnLeave ? !gateway.Contains(position) && state.OccupiedGateways.Contains(gateway.Id)
                    : gateway.Contains(position)) || state.CommittedGatewaySources.ContainsKey(gateway.Id)))
                .ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException("Automatic gateway report lacks one current boundary or exact already committed source.");
            var gateway = matches[0];
            state.CommittedGatewaySources.TryGetValue(gateway.Id, out var committed);
            if (committed is not null && (committed.Owner != actor.Lease || committed.ProducerIncarnation != actor.Lease.Token
                || committed.GatewayId != gateway.Id || committed.MapId != actor.Seed.MapClientId || committed.EventId != input.RootEvent))
                throw new InvalidDataException("Automatic gateway report changed the original boundary producer identity.");
            // Current1404FA390 copies the slot's lowDWORD kind to object+16;
            //14053F650 reports that original kind with selectedNode0. This is
            // observation only: the actual Map boundary producer retains its
            // pending edge and alone creates/commits the original source.
            // Do not call ObserveGatewayBoundary here, mutate occupancy, create
            // a new source/root, or supply a manual native node selection.
            log($"[{DateTimeOffset.UtcNow:O}] Map automatic gateway observed: character={actor.Seed.Owner.Key.CharacterId}; "
                + $"map={actor.Seed.MapClientId}; inputPrefix={inputPrefix}; gateway={gateway.Id}; rootEvent={input.RootEvent}; "
                + $"selectedNode=0; activationKind={input.ActivationKind}; sourcePosition="
                + $"{position.X.ToString(System.Globalization.CultureInfo.InvariantCulture)},{position.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}; "
                + $"sourceState={(committed is null ? "pending-original-boundary" : "already-committed")}; "
                + $"sourceId={committed?.SourceId}; sourceSequence={committed?.SourceSequence}");
        }
    }

    private MapSceneEventProduction CaptureNativeGatewayActivation(ActorEntry actor, SceneMapActionReservation reservation,
        byte[] plaintext)
    {
        var input = SceneGatewayActivationPackets.ReadFrame(plaintext);
        if (!reservation.BeforeSource.IsAlive)
            throw new NativeGatewayActivationRefused(input, reservation.BeforeSource.Position, "capture", "Native gateway interaction requires its living original source.");
        SceneGateway gateway;
        try
        {
            gateway = MissionScripts.Gateways.QualifyNative(actor.Seed.MapClientId,
                reservation.BeforeSource.Position, input, MissionScripts);
        }
        catch (InvalidDataException error)
        { throw new NativeGatewayActivationRefused(input, reservation.BeforeSource.Position, "capture", error.Message); }
        var state = sceneEventRuns.GetValue(actor, _ => new());
        MapSceneEventProduction production;
        lock (state.Gate)
            production = new(reservation.OperationId, [new(Guid.NewGuid(), checked(++state.GatewaySequence),
                actor.Seed.MapClientId, gateway.EventId, actor.Lease, actor.Lease.Token, gateway.Id)]);
        // The source is retained by the same common root as automatic geometry
        // production. A resend cannot substitute its node or create a new cut.
        sceneEventProductions.Add(reservation, production);
        return production;
    }

    // Only these two qualifiers can emit this expected pre-admission result.
    // Frame decoding, owner identities, later common roots and installations
    // deliberately keep their original fatal/uncertain failure semantics.
    private sealed class NativeGatewayActivationRefused(SceneGatewayActivation input, ScenePoint position,
        string stage, string message) : InvalidOperationException(message)
    {
        internal SceneGatewayActivation Input { get; } = input;
        internal ScenePoint Position { get; } = position;
        internal string Stage { get; } = stage;
    }

    private void DeferSceneEventProduction(ActorEntry actor)
    {
        var state = sceneEventRuns.GetValue(actor, _ => new());
        lock (state.Gate)
        {
            state.ProductionDeferredRevision = actor.AssetView.AssetRevision;
            state.ProductionDeferredUntilUtcMs = checked(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1000);
        }
    }

    private async Task ProduceBusinessSceneEventsAsync(ActorEntry actor, SceneEventRuns state)
    {
        await Task.Yield();
        try
        {
            await ExecuteGameBusinessAsync(actor, 0, [], MapGameBusinessSourceKind.SceneEventProduction).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            lock (state.Gate) state.Faulted = true;
            log($"Map produced scene event source retained: actor={actor.Admission.Actor}: {error.Message}");
        }
    }
}

public sealed class MapSceneEventSourceUnavailableException(string message) : InvalidOperationException(message);
