using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed record GameSceneEventRegistrationPlan(CharacterQuestAssetState Quests,
    IReadOnlyList<MapSceneEventRegistration> Registrations);

// One canonical event turn uses the same role proposal and common Map commit
// as ordinary equipment/items/tasks. Map owns generators, AI and effect cuts;
// Game owns predicates, durable outboxes, inventory and fixed graph progress.
internal sealed class GameSceneEventBusiness(LocalServer server)
{
    internal CharacterAssetMutation<MapAssetView> Produce(CharacterAssetMutationContext context,
        MapGameBusinessRequest request, Character character)
    {
        var production = request.Production ?? throw new InvalidDataException("The original Map event production is missing.");
        var nativeGateway = request.Kind == MapGameBusinessSourceKind.NativeInput
            && SceneGatewayActivationPackets.IsRequest(request.Plaintext);
        var nativeClientTrigger = request.Kind == MapGameBusinessSourceKind.NativeInput
            && SceneClientTriggerPackets.IsCompletion(request.Plaintext);
        if (!(request.Kind == MapGameBusinessSourceKind.SceneEventProduction || nativeGateway || nativeClientTrigger) || production.CutId != request.OperationId
            || production.Sources.Count is < 1 or > 128 || character.Id != request.Binding.Owner.Key.CharacterId
            || character.AccountId != request.Binding.Owner.Key.AccountId
            || production.Sources.Select(value => value.SourceId).Distinct().Count() != production.Sources.Count)
            throw new InvalidDataException("Map event production differs from its original role or fixed source cut.");
        var map = server.ResolveMapClientId(request.Binding.Actor.Scene.MapKey);
        var scenes = server.MapQuestServices?.SceneEvents ?? throw new InvalidDataException("Canonical produced scene graphs are unavailable.");
        if (nativeClientTrigger) ValidateClientTriggerProduction(context.State.Quests, request, map, scenes);
        else if (production.Sources.Any(value => value.ClientTrigger is not null))
            throw new InvalidDataException("A client-trigger source requires its original native completion input.");
        SceneGatewaySelection? nativeSelection = null;
        if (nativeGateway)
        {
            var input = SceneGatewayActivationPackets.ReadFrame(request.Plaintext);
            var gateway = scenes.Gateways.QualifyNative(map, request.Facts.Position, input, scenes);
            if (request.Facts.CurrentHp == 0 || production.Sources.Count != 1
                || production.Sources[0].GatewayId != gateway.Id || production.Sources[0].EventId != gateway.EventId)
                throw new InvalidDataException("Native gateway input differs from its retained Map geometry source.");
            var (branch, resolvedNode) = SceneGatewaySelectionPolicy.SelectWithResolvedNode(
                scenes.GetForMap(map, gateway.EventId).Graph!.Events[gateway.EventId],
                input.SelectedNode, condition => condition switch
                {
                    ScenePlayerEventCondition role => EvaluateRole(role, context.State, character),
                    ScenePlayerBuffCondition buff => buff.Evaluate(request.Facts.Enchants),
                    _ => throw new InvalidDataException("Native gateway branch requires unqualified scene-side condition facts.")
                });
            nativeSelection = new(gateway.Id, resolvedNode, input.ActivationKind, branch);
        }
        var tasks = context.State.Quests.NormalizeScenePendingSources();
        if (nativeClientTrigger) tasks = tasks with { PendingClientTrigger = null };
        var pending = tasks.PendingSceneEvents.ToDictionary(value => value.SourceId);
        var existing = tasks.SceneEventProgress.Where(value => value.Origin.Kind == MapSceneEventOriginKind.Runtime)
            .ToDictionary(value => value.Origin.OriginIdentity);
        var added = false;
        var travelFrames = new List<byte[]>();
        foreach (var source in production.Sources)
        {
            if (source.SourceId == Guid.Empty || source.SourceSequence <= 0 || source.ProducerIncarnation == Guid.Empty
                || source.MapId == 0 || source.EventId == 0
                || source.Owner.ActorId != request.Binding.Actor.ActorId || source.Owner.Token != request.Binding.Actor.LeaseToken)
                throw new InvalidDataException("Map scene event source changed its owner, scene or producer incarnation.");
            var lookup = scenes.GetForMap(source.MapId, source.EventId);
            if (source.GatewayId != 0 && (source.MapId != map || !scenes.Gateways.Get(map).Gateways.Any(gateway =>
                    gateway.Id == source.GatewayId && gateway.EventId == source.EventId)))
                throw new InvalidDataException("Map gateway event source differs from its canonical gateway definition.");
            var origin = RuntimeOrigin(source.SourceId, source.MapId, source.EventId) with { NativeGatewaySelection = nativeSelection };
            var prior = existing.GetValueOrDefault(source.SourceId);
            if (prior is not null)
            {
                if (prior.Origin != origin) throw new InvalidDataException("Original Map scene producer changed its fixed event root.");
                continue;
            }
            if (nativeGateway && (pending.Values.Any(value => value.MapId == source.MapId && value.EventId == source.EventId)
                || existing.Values.Any(value => value.Origin.MapId == source.MapId && value.Origin.RootEventId == source.EventId
                    && !value.Progress.Completed)))
                continue; // A second native click cannot duplicate this role's already admitted pending root.
            var areaTravel = source.GatewayId != 0 && server.MapQuestServices!.Catalog.Travel.References(source.MapId, source.EventId);
            if (lookup.Graph is null && !areaTravel) throw new InvalidDataException(lookup.Diagnostic);
            if (areaTravel)
            {
                var credit = server.MapQuestServices.ReadStore.WithEnchantFacts(request.Facts.Enchants).PlanTravelMemory(
                    context with { State = context.State with { Quests = tasks } }, character.AccountId, character.Id, source.MapId, source.EventId);
                tasks = credit.Quests!;
                travelFrames.AddRange(GameQuestBusiness.PrepareChanges(credit.Result));
            }
            if (lookup.Graph is null)
            {
                // The retained Map gateway source proves entry independently
                // of optional presentation execution. Never fabricate/queue a
                // successful empty graph for an unmapped canonical script.
                Console.WriteLine($"AreaTravel credit proposed independently of unresolved scene graph: "
                    + $"source={source.SourceId},sequence={source.SourceSequence},character={character.Id},"
                    + $"map={source.MapId},gateway={source.GatewayId},event={source.EventId}: {lookup.Diagnostic}");
                continue;
            }
            if (nativeSelection is not null)
            {
                if (tasks.SceneEventProgress.Count(value => !value.Progress.Completed) >= CharacterQuestAssetState.MaximumActiveSceneGraphs)
                    throw new InvalidDataException("Native gateway interaction exceeded the existing bounded active graph window.");
                tasks = tasks with { SceneEventProgress = tasks.SceneEventProgress.Append(new(origin,
                    MapSceneEventProgression.Start(origin, request.Facts.CapturedUtcMs))).ToArray() };
                added = true; continue;
            }
            if (pending.TryGetValue(source.SourceId, out var queued))
            {
                if (queued.MapId != source.MapId || queued.EventId != source.EventId
                    || queued.SourceSequence != 0 && queued.SourceSequence != source.SourceSequence)
                    throw new InvalidDataException("Original queued Map source changed its fixed event or producer sequence.");
                continue;
            }
            if (pending.Count >= CharacterQuestAssetState.MaximumQueuedSceneGraphs)
                throw new InvalidDataException("Ordinary scene source queue capacity reached before accepting its original producer prefix.");
            pending.Add(source.SourceId, new(source.SourceId, source.MapId, source.EventId, source.SourceSequence,
                Math.Max(request.Facts.CapturedUtcMs, source.NotBeforeUtcMs))); added = true;
        }
        var changed = added || !ReferenceEquals(tasks, context.State.Quests);
        tasks = added ? tasks with { PendingSceneEvents = Ordered(pending.Values) } : tasks;
        var mutation = new CharacterAssetMutation<bool>(context.State.Inventory, context.State.Profile, true) { Changed = changed, Quests = tasks };
        return GameEquipmentItemBusiness.MapMutation(context, mutation, travelFrames.ToArray(), new() { Production = production });
    }

    internal CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context,
        MapGameBusinessRequest request, Character character)
    {
        var step = request.EventStep ?? throw new InvalidDataException("The original scene graph turn is missing.");
        var facts = request.Facts; var origin = step.Origin;
        if (request.Kind != MapGameBusinessSourceKind.SceneEventStep || character.Id != request.Binding.Owner.Key.CharacterId
            || character.AccountId != request.Binding.Owner.Key.AccountId || facts.CurrentHp == 0
            || origin.MapId != server.ResolveMapClientId(request.Binding.Actor.Scene.MapKey))
            throw new InvalidDataException("Scene graph turn differs from its current live Map owner.");
        _ = new PlayerRuntimeHealth(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level).Project(context.State.Profile);
        var catalog = server.MapQuestServices?.SceneEvents ?? throw new InvalidDataException("Canonical scene graphs are unavailable.");
        var graph = RequireOrigin(context.State.Quests, origin, catalog);
        var prior = context.State.Quests.SceneEventProgress.SingleOrDefault(value =>
            CharacterSceneEventAssetProgress.SameOrigin(value.Origin, origin));
        if (prior is not null && (prior.Origin != origin || Hash(prior.Progress) != Hash(step.Before)))
            throw new InvalidDataException("Scene graph turn changed its original saved source or progress prefix.");
        if (prior is null && (step.Before.StepSequence != 0 || step.Before.Cursor is not null
            || step.Before.QueueSequence != 1 || step.Before.Pending.Count != 1
            || step.Before.Pending[0].EventId != origin.RootEventId || step.Before.Pending[0].Sequence != 1))
            throw new InvalidDataException("Scene graph turn has no admitted initial root schedule.");
        if (origin.Kind == MapSceneEventOriginKind.Runtime && prior is null)
        {
            var queued = context.State.Quests.PendingSceneEvents.Single(value => value.SourceId == origin.OriginIdentity);
            if (Hash(Initial(queued)) != Hash(step.Before))
                throw new InvalidDataException("Queued scene graph changed its original fixed first-dispatch deadline.");
        }
        if (step.Before.Pending.Any(value => !graph.Events.ContainsKey(value.EventId)))
            throw new InvalidDataException("Scene graph delayed callback is outside its qualified original closure.");
        var cursor = MapSceneEventProgression.Dispatch(step.Before, facts.CapturedUtcMs);
        if (cursor != step.Dispatch || cursor is null || !graph.Events.TryGetValue(cursor.EventId, out var program)
            || cursor.BranchIndex >= program.Branches.Count)
            throw new InvalidDataException("Scene graph turn differs from the qualified canonical closure.");
        var branch = program.Branches[cursor.BranchIndex];
        if (step.ClientTrigger is not null && (!step.EventEnabled || cursor.BranchAccepted != true
            || cursor.ActionIndex >= branch.Actions.Count || branch.Actions[cursor.ActionIndex] is not SceneClientTriggerRegistration))
            throw new InvalidDataException("Scene graph carried an unsolicited native client-trigger registration source.");
        if (cursor.BranchAccepted == true && cursor.ActionIndex >= branch.Actions.Count)
            throw new InvalidDataException("Scene graph action index is outside the accepted branch.");
        var accepted = cursor.BranchAccepted == true;
        if (cursor.BranchAccepted is null)
        {
            var expectedScene = branch.Conditions.Select((condition, index) => (condition, index))
                .Where(pair => pair.condition is not (ScenePlayerEventCondition or ScenePlayerBuffCondition)).Select(pair => pair.index).ToArray();
            if (step.SceneConditions.Select(value => value.ConditionIndex).Distinct().Count() != step.SceneConditions.Count
                || !expectedScene.Order().SequenceEqual(step.SceneConditions.Select(value => value.ConditionIndex).Order()))
                throw new InvalidDataException("Scene graph branch has incomplete original Map condition facts.");
            accepted = step.EventEnabled && branch.Conditions.Select((condition, index) => (condition, index)).All(pair =>
                pair.condition switch
                {
                    ScenePlayerEventCondition role => EvaluateRole(role, context.State, character),
                    ScenePlayerBuffCondition buff => buff.Evaluate(facts.Enchants),
                    _ => step.SceneConditions.Single(value => value.ConditionIndex == pair.index).Satisfied
                });
            if (origin.NativeGatewaySelection is { } selection && cursor.EventId == origin.RootEventId
                && cursor.BranchIndex != selection.RootBranch) accepted = false;
        }
        if (origin.NativeGatewaySelection is { } fixedSelection && cursor.BranchAccepted == true
            && branch.Actions[cursor.ActionIndex] is ScenePlayerTransport chosen && chosen.MapId != fixedSelection.SelectedNode)
            throw new InvalidDataException("Native gateway turn attempted to replace the original selected node.");
        var transfersOut = step.EventEnabled && cursor.BranchAccepted == true && branch.Actions[cursor.ActionIndex] is ScenePlayerTransport transfer
            && transfer.MapId != origin.MapId;
        var after = MapSceneEventProgression.Advance(step, program, facts.CapturedUtcMs, accepted, transfersOut);
        var tasks = context.State.Quests;
        var inventory = context.State.Inventory; var profile = context.State.Profile;
        CharacterLocation? location = null;
        var frames = new List<byte[]>();
        var change = new MapGameSceneChange { EventStep = new(origin, Hash(step), after) { BranchAccepted = accepted } };
        if (cursor.BranchAccepted == true && step.EventEnabled)
        {
            switch (branch.Actions[cursor.ActionIndex])
            {
                case ScenePlayerAchievement achievement:
                    var achievements = server.MapAchievements
                        .Award(profile.Achievements, achievement.Id, facts.CapturedUtcMs);
                    if (!ReferenceEquals(achievements, profile.Achievements))
                    {
                        profile = profile with { Achievements = achievements };
                        frames.Add(AchievementPackets.State(new([achievements.Completed.Single(a => a.Id == achievement.Id)], []),
                            server.MapAchievements.Points(achievements), acquired: true));
                        frames.Add(AchievementPackets.Titles(achievements));
                    }
                    break;
                case SceneClientTriggerRegistration registration:
                    var registered = step.ClientTrigger ?? throw new InvalidDataException("Native registration lost its retained Map slot source.");
                    if (registered.RegistrationId != request.OperationId || registered.Binding != request.Binding
                        || registered.Origin != origin || registered.Dispatch != cursor
                        || registered.BeforeStepSequence != step.Before.StepSequence || registered.CallbackEvent != registration.EventId)
                        throw new InvalidDataException("Native registration changed its original common event turn.");
                    var pendingClient = registered.ToPending(); ValidatePendingClientTrigger(pendingClient, catalog);
                    if (tasks.PendingClientTrigger is { } existingClient && existingClient != pendingClient)
                        throw new InvalidDataException("Another committed client-trigger outbox already owns the native slot.");
                    tasks = tasks with { PendingClientTrigger = pendingClient };
                    break;
                case ScenePlayerEquipOwned equip:
                    inventory = server.MapInventory.PlanEquipOwnedTemplates(context, character.Id, equip.ItemIds);
                    var rebuilt = GameEquipmentProjection.Recalculate(server.MapWeapons, profile, context.State.Inventory, inventory,
                        facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.FuryPercent);
                    profile = rebuilt.PersistentProfile;
                    frames.AddRange(InventoryStatePublisher.Prepare(context.State.Inventory, inventory, server.MapInventory.GetDefinition));
                    frames.AddRange(PlayerDerivedStatsPublisher.Prepare(request.Binding.Actor.ActorId, rebuilt.Receipt.Profile));
                    break;
                case ScenePlayerBuff buff:
                    var source = step.SelfBuff ?? throw new InvalidDataException("Scene graph self Buff has no retained Map effect cut.");
                    if (source.CutId != request.OperationId || source.Preview || source.Diagnostic is not null
                        || source.Applications.Count != 1 || source.Applications[0].EffectId != buff.EffectId
                        || source.Applications[0].Level != buff.Level || source.Applications[0].StackDelta != buff.Stack
                        || source.Applications[0].DurationTenths != buff.DurationTenths
                        || source.Applications[0].Caster.ActorId != request.Binding.Actor.ActorId
                        || source.Applications[0].Target.ActorId != request.Binding.Actor.ActorId
                        || !source.Applications[0].PersistSelfEffect || !source.Applications[0].Accepted || source.Applications[0].Suppressed)
                        throw new InvalidDataException("Scene graph Buff cut changed its canonical self application.");
                    tasks = ItemUseStore.PlanSceneEffectTransitions(tasks, request.Binding.Actor.ActorId,
                        new GameSelfItemBusiness(server).ReconstructEffects(source), TimeSpan.FromTicks(source.ElapsedTicks), facts.CapturedUtcMs);
                    break;
                case ScenePlayerBuffRemoval removal:
                    tasks = tasks with { SceneBuffs = tasks.SceneBuffs.Where(value => value.Key != removal.EffectId).ToDictionary() };
                    change = change with { RemoveEffects = [removal.EffectId] };
                    break;
                case ScenePlayerTransport transport when transport.MapId != origin.MapId:
                    // The accepted transport action retires its old-scene run;
                    // it does not claim that canceled callbacks were executed.
                    tasks = Complete(tasks, origin);
                    tasks = tasks with { PendingClientTrigger = null };
                    var effects = new QuestMemoryEffectsContext(character.Id, context) { Quests = tasks, Inventory = inventory, Profile = profile };
                    var runInstance = catalog.ResolveQuestRunInstance(branch, transport, tasks.Progress, character.Id, request.OperationId);
                    SceneTransferStore.PlanMemory(effects, catalog, transport.MapId, transport.AreaId,
                        instanceId: runInstance,
                        capturedUtcMs: facts.CapturedUtcMs, sourceIdentity: request.OperationId);
                    tasks = effects.Quests; location = effects.Location;
                    var pending = tasks.SceneTransfers.Single(value => value.Identity == request.OperationId);
                    change = change with { Transfer = new(pending.Identity, pending.MapId, pending.AreaId,
                        pending.EntryEventId, pending.InstanceId, true) { Destination = pending.Destination } };
                    break;
                case ScenePlayerTransport transport:
                    location = new(checked((ushort)origin.MapId), request.Binding.Actor.Scene.MapKey,
                        request.Binding.Actor.Scene.InstanceId, transport.Position, facts.CapturedUtcMs);
                    var epoch = MovementPackets.NextPositionEpoch(facts.MovementEpoch);
                    location.Validate(); change = change with { Position = transport.Position, PositionEpoch = epoch };
                    frames.Add(MovementPackets.PositionReset(transport.Position.X, transport.Position.Y, epoch));
                        frames.Add(SceneEntityPackets.GroundedRelocation(request.Binding.Actor.ActorId, transport.Position.X, transport.Position.Y, epoch));
                    break;
                case SceneScreenMessage or SceneBlackOut or ScenePlayCutScene or SceneShowMessage or ScenePlaySound or SceneScreenEffect:
                    break; // Map's common event result group publishes the fixed canonical presentation once.
                case SceneAudienceAction { Selector: 31, Action: ScenePlayerBuff audienceBuff } when step.SelfBuff is { } audienceSource:
                    if (audienceSource.CutId != request.OperationId || audienceSource.Preview || audienceSource.Diagnostic is not null
                        || audienceSource.Applications.Count != 1 || audienceSource.Applications[0].EffectId != audienceBuff.EffectId
                        || audienceSource.Applications[0].Level != audienceBuff.Level || audienceSource.Applications[0].StackDelta != audienceBuff.Stack
                        || audienceSource.Applications[0].DurationTenths != audienceBuff.DurationTenths
                        || audienceSource.Applications[0].Caster.ActorId != request.Binding.Actor.ActorId
                        || audienceSource.Applications[0].Target.ActorId != request.Binding.Actor.ActorId
                        || !audienceSource.Applications[0].PersistSelfEffect || !audienceSource.Applications[0].Accepted || audienceSource.Applications[0].Suppressed)
                        throw new InvalidDataException("Scene graph audience Buff cut changed its canonical self application.");
                    tasks = ItemUseStore.PlanSceneEffectTransitions(tasks, request.Binding.Actor.ActorId,
                        new GameSelfItemBusiness(server).ReconstructEffects(audienceSource), TimeSpan.FromTicks(audienceSource.ElapsedTicks), facts.CapturedUtcMs);
                    break;
                case SceneAudienceAction { Selector: 31, Action: ScenePlayerBuffRemoval audienceRemoval }:
                    if (tasks.SceneBuffs.ContainsKey(audienceRemoval.EffectId))
                        tasks = tasks with { SceneBuffs = tasks.SceneBuffs.Where(value => value.Key != audienceRemoval.EffectId).ToDictionary() };
                    break;
                case SceneWorldVisualAction or SceneVariableAction or SceneEventStateChange or SceneGeneratorControl or SceneGeneratorAction or SceneGeneratorWorldAction or SceneTriggerEvent
                    or SceneAudienceAction or SceneScriptKill or SceneScriptThreat:
                    break; // Actual compiled scene action and schedule remain Map-owned.
                default: throw new InvalidDataException("Unqualified canonical scene graph action capability.");
            }
        }
        var progress = tasks.SceneEventProgress.Where(value => !CharacterSceneEventAssetProgress.SameOrigin(value.Origin, origin)).ToList();
        progress.Add(new(origin, after)); tasks = tasks with { SceneEventProgress = progress,
            PendingSceneEvents = tasks.PendingSceneEvents.Where(value => value.SourceId != origin.OriginIdentity
                || origin.Kind != MapSceneEventOriginKind.Runtime).ToArray() };
        if (after.Completed) tasks = Complete(tasks, origin);
        var mutation = new CharacterAssetMutation<bool>(inventory, profile, true) { Quests = tasks, Location = location };
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray(), change);
    }

    internal CharacterAssetMutation<MapAssetView> RegisterPending(CharacterAssetMutationContext context,
        CharacterAssetMutation<MapAssetView> planned, MapGameBusinessRequest source)
    {
        var prepared = PrepareRegistrations(planned.Quests ?? context.State.Quests,
            server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey), source.Facts.CapturedUtcMs);
        var consumed = source.Kind == MapGameBusinessSourceKind.SceneEventProduction
            ? source.Production?.Sources.Count(value => value.GatewayId == 0) ?? 0 : 0;
        var outstanding = source.Facts.SceneEventProductionOutstanding;
        if (outstanding < consumed || SourceUse(prepared.Quests) + (long)outstanding - consumed > CharacterQuestAssetState.MaximumPendingSceneSources)
            throw new InvalidDataException("Scene event proposal exceeds the role's already reserved shared source capacity.");
        var changed = planned.Changed || !ReferenceEquals(prepared.Quests, planned.Quests ?? context.State.Quests);
        var change = planned.Result.SceneChange ?? new MapGameSceneChange();
        var capabilities = change.Capabilities ?? new MapGameSceneCapabilities();
        var beforeRegistrations = PrepareRegistrations(context.State.Quests,
            server.ResolveMapClientId(source.Binding.Actor.Scene.MapKey), source.Facts.CapturedUtcMs).Registrations;
        var registrationChanged = !SameRegistrations(beforeRegistrations, prepared.Registrations);
        var transportPolicy = new ClientQuestTransportPolicy(server.BenefitResources);
        var transportUnlockChanged = transportPolicy.Unlocked(context.State.Quests.Progress) != transportPolicy.Unlocked(prepared.Quests.Progress);
        if (transportUnlockChanged) capabilities = capabilities with
        { QuestStatuses = prepared.Quests.Progress.ToDictionary(pair => pair.Key, pair => pair.Value.Status) };
        var hasCapability = capabilities.Gm is not null || capabilities.GmRevive is not null
            || capabilities.QuestEvents.Count != 0 || capabilities.SceneEvents.Count != 0 || transportUnlockChanged;
        // A repeated empty or unchanged registration snapshot is not a scene
        // mutation. Preserve a real empty replacement when roots were removed.
        change = change with { Capabilities = registrationChanged || hasCapability
            ? capabilities with { SceneEvents = prepared.Registrations }
            : null };
        return planned with
        {
            Changed = changed, Quests = prepared.Quests,
            Result = planned.Result with
            {
                AssetRevision = checked(context.State.LocalSequence + (changed ? 1 : 0)),
                SceneEventProductionAllowance = ProductionAllowance(prepared.Quests),
                SceneChange = change
            }
        };
    }

    private static bool SameRegistrations(IReadOnlyList<MapSceneEventRegistration> left,
        IReadOnlyList<MapSceneEventRegistration> right)
    {
        if (left.Count != right.Count) return false;
        var byRoot = left.ToDictionary(value => value.Origin.RunId);
        return right.All(value => byRoot.TryGetValue(value.Origin.RunId, out var prior)
            && prior.Origin == value.Origin && prior.Progress.StepSequence == value.Progress.StepSequence
            && prior.Progress.QueueSequence == value.Progress.QueueSequence && prior.Progress.Cursor == value.Progress.Cursor
            && prior.Progress.Completed == value.Progress.Completed && prior.Progress.Termination == value.Progress.Termination
            && prior.Progress.Pending.SequenceEqual(value.Progress.Pending));
    }

    internal static int ProductionAllowance(CharacterQuestAssetState quests)
        => Math.Clamp(CharacterQuestAssetState.MaximumPendingSceneSources - SourceUse(quests.NormalizeScenePendingSources()), 0, 4096);

    private static int SourceUse(CharacterQuestAssetState quests) => checked(quests.PendingSceneEvents.Count
        + quests.SceneEventProgress.Count(value => value.Origin.Kind == MapSceneEventOriginKind.Runtime && !value.Progress.Completed));

    // Registration is a role mutation, not a Map clock inference. Reentry
    // restores absolute deadlines and the original cursor from the saved batch.
    internal GameSceneEventRegistrationPlan PrepareRegistrations(CharacterQuestAssetState quests, uint map, long capturedUtcMs)
    {
        quests = quests.NormalizeScenePendingSources();
        if (map == 0 || capturedUtcMs < 0) throw new InvalidDataException("Invalid scene graph registration source.");
        if (quests.PendingClientTrigger is { } pendingClient && pendingClient.Origin.MapId != map)
            quests = quests with { PendingClientTrigger = null }; // Actual destination admission retires the old-scene outbox.
        var scenes = server.MapQuestServices?.SceneEvents;
        if (scenes is null)
        {
            if (quests.SceneEvents.Count != 0 || quests.ItemSceneEvents.Count != 0 || quests.SceneTransfers.Any(value => value.EntryEventId != 0)
                || quests.PendingSceneEvents.Count != 0 || quests.SceneEventProgress.Any(value => !value.Progress.Completed)
                || quests.PendingClientTrigger is not null)
                throw new InvalidDataException("Canonical scene graph catalog is unavailable for pending role outboxes.");
            return new(quests, []);
        }
        if (quests.PendingClientTrigger is { } recovering) ValidatePendingClientTrigger(recovering, scenes);
        var origins = new List<MapSceneEventOrigin>();
        foreach (var quest in quests.SceneEvents.Values.Where(value => !value.Completed))
        {
            var result = scenes.GetQuestRoot(quest.Key.MissionId, quest.Key.Phase, quest.Key.SourceSlot, quest.StartNpc, quest.EventId);
            var graph = result.Graph ?? throw new InvalidDataException(result.Diagnostic);
            if (graph.MapId != map) continue;
            if (quest.SourceIdentity == Guid.Empty)
                throw new InvalidDataException("Quest graph source requires its fixed accepted outbox incarnation.");
            origins.Add(new(RunId(new { Kind = MapSceneEventOriginKind.Quest, quest.Key, quest.SourceIdentity, map, quest.EventId }),
                MapSceneEventOriginKind.Quest, map, quest.EventId, quest.StartNpc, quest.DelaySeconds)
                { QuestKey = quest.Key, OriginIdentity = quest.SourceIdentity });
        }
        foreach (var item in quests.ItemSceneEvents.Where(value => !value.Completed && value.MapId == map))
            origins.Add(new(RunId(new { Kind = MapSceneEventOriginKind.Item, item.Identity, map, item.EventId }),
                MapSceneEventOriginKind.Item, map, item.EventId, 0, 0) { OriginIdentity = item.Identity });
        foreach (var arrival in quests.SceneTransfers.Where(value => !value.Completed && value.Arrived && value.MapId == map && value.EntryEventId != 0))
            origins.Add(new(RunId(new { Kind = MapSceneEventOriginKind.Arrival, arrival.Identity, map, arrival.EntryEventId }),
                MapSceneEventOriginKind.Arrival, map, arrival.EntryEventId, 0, 0) { OriginIdentity = arrival.Identity });
        var progress = quests.SceneEventProgress.ToList(); var registrations = new List<MapSceneEventRegistration>();
        foreach (var origin in origins)
        {
            _ = RequireOrigin(quests, origin, scenes);
            var saved = progress.SingleOrDefault(value => CharacterSceneEventAssetProgress.SameOrigin(value.Origin, origin));
            if (saved is not null)
            {
                if (saved.Origin.MapId != origin.MapId || saved.Origin.RootEventId != origin.RootEventId
                    || saved.Origin.StartNpc != origin.StartNpc || saved.Origin.DelaySeconds != origin.DelaySeconds || saved.Progress.Completed)
                    throw new InvalidDataException("Pending scene root differs from its fixed registered graph progress.");
                registrations.Add(new(saved.Origin, saved.Progress));
            }
            else
            {
                var initial = new CharacterSceneEventAssetProgress(origin, MapSceneEventProgression.Start(origin, capturedUtcMs));
                progress.Add(initial); registrations.Add(new(origin, initial.Progress));
            }
        }
        foreach (var runtime in progress.Where(value => value.Origin.Kind == MapSceneEventOriginKind.Runtime
            && value.Origin.MapId == map && !value.Progress.Completed))
        {
            var result = scenes.GetForMap(map, runtime.Origin.RootEventId);
            _ = result.Graph ?? throw new InvalidDataException(result.Diagnostic);
            registrations.Add(new(runtime.Origin, runtime.Progress));
        }
        var remaining = Math.Max(0, CharacterQuestAssetState.MaximumActiveSceneGraphs - registrations.Count);
        foreach (var queued in quests.PendingSceneEvents.Where(value => value.MapId == map)
            .OrderBy(value => value.DueUtcMs).ThenBy(value => value.SourceSequence).ThenBy(value => value.SourceId).Take(remaining))
        {
            var result = scenes.GetForMap(map, queued.EventId);
            _ = result.Graph ?? throw new InvalidDataException(result.Diagnostic);
            registrations.Add(new(RuntimeOrigin(queued.SourceId, queued.MapId, queued.EventId), Initial(queued)));
        }
        var window = registrations.OrderBy(value => value.Progress.StepSequence != 0 || value.Progress.Cursor is not null ? 0 : 1)
            .ThenBy(value => value.Progress.Pending.Count == 0 ? 0 : value.Progress.Pending.Min(item => item.DueUtcMs))
            .ThenBy(value => value.Origin.RunId).Take(CharacterQuestAssetState.MaximumActiveSceneGraphs).ToArray();
        return new(progress.Count == quests.SceneEventProgress.Count ? quests : quests with { SceneEventProgress = progress }, window);
    }

    internal static CharacterQuestAssetState RetireSceneGraphs(CharacterQuestAssetState quests, uint map)
    {
        var active = quests.SceneEventProgress.Where(value => value.Origin.MapId == map && !value.Progress.Completed).ToArray();
        if (active.Length == 0) return quests;
        var retired = quests.SceneEventProgress.Select(value => value.Origin.MapId == map && !value.Progress.Completed
            ? value with { Progress = value.Progress with { StepSequence = checked(value.Progress.StepSequence + 1),
                Pending = [], Cursor = null, Completed = true, Termination = MapSceneEventTermination.SceneRetired } } : value).ToArray();
        quests = quests with { SceneEventProgress = retired };
        foreach (var source in active) quests = Complete(quests, source.Origin);
        return quests;
    }

    // Final retirement also carries the actual producer queue that has not
    // yet entered an ordinary source turn. Persist its exact identities before
    // Map may clear them. A foreign-map root keeps its intended future scene.
    internal static CharacterQuestAssetState RetireSceneGraphs(CharacterQuestAssetState quests, uint map,
        Guid retirementId, ScenePlayerLease owner, IReadOnlyList<MapSceneEventProducedSource> pendingSources, long capturedUtcMs)
    {
        if (retirementId == Guid.Empty || map == 0 || owner.ActorId == 0 || owner.Token == Guid.Empty
            || capturedUtcMs < 0 || pendingSources.Count > 4096
            || pendingSources.Select(value => value.SourceId).Distinct().Count() != pendingSources.Count)
            throw new InvalidDataException("Scene retirement requires a bounded fixed producer prefix.");
        quests = quests.NormalizeScenePendingSources();
        var pending = quests.PendingSceneEvents.ToDictionary(value => value.SourceId);
        var graphs = quests.SceneEventProgress.Where(value => value.Origin.Kind == MapSceneEventOriginKind.Runtime)
            .ToDictionary(value => value.Origin.OriginIdentity);
        foreach (var source in pendingSources)
        {
            if (source.SourceId == Guid.Empty || source.SourceSequence <= 0 || source.MapId == 0 || source.EventId == 0
                || source.Owner != owner || source.ProducerIncarnation == Guid.Empty
                || source.GatewayId != 0 && source.MapId != map)
                throw new InvalidDataException("Scene retirement producer differs from its actual owner or original event source.");
            if (graphs.TryGetValue(source.SourceId, out var active))
            {
                if (active.Origin.MapId != source.MapId || active.Origin.RootEventId != source.EventId)
                    throw new InvalidDataException("Scene retirement changed an activated original produced root.");
                continue;
            }
            if (pending.TryGetValue(source.SourceId, out var queued))
            {
                if (queued.MapId != source.MapId || queued.EventId != source.EventId
                    || queued.SourceSequence != 0 && queued.SourceSequence != source.SourceSequence)
                    throw new InvalidDataException("Scene retirement changed a fixed compact source.");
            }
            else if (source.MapId != map)
                pending.Add(source.SourceId, new(source.SourceId, source.MapId, source.EventId, source.SourceSequence,
                    Math.Max(capturedUtcMs, source.NotBeforeUtcMs)));
        }
        var captured = pendingSources.Where(value => value.MapId == map)
            .OrderBy(value => value.SourceSequence).ThenBy(value => value.SourceId).ToArray();
        var removed = Ordered(pending.Values.Where(value => value.MapId == map));
        var priorReceipt = quests.SceneEventRetirements.SingleOrDefault(value => value.RetirementId == retirementId);
        // The fixed root authenticates the complete handoff, including future
        // map sources that remain queued rather than being canceled here.
        var sourceHash = Hash(pendingSources.OrderBy(value => value.SourceSequence).ThenBy(value => value.SourceId).ToArray());
        if (priorReceipt is not null)
        {
            if (priorReceipt.MapId != map || priorReceipt.Owner != owner || priorReceipt.CapturedUtcMs != capturedUtcMs
                || priorReceipt.SourceCount != captured.Length || priorReceipt.SourceHash != sourceHash)
                throw new InvalidDataException("Original scene retirement changed its fixed compact producer receipt.");
            return quests;
        }
        var receipt = new CharacterSceneEventRetirementReceipt(retirementId, map, owner,
            captured.Length == 0 ? 0 : captured.Max(value => value.SourceSequence), captured.Length, sourceHash, capturedUtcMs)
        { QueuedSourceCount = removed.Length, QueuedSourceHash = Hash(removed) };
        return RetireSceneGraphs(quests with
        {
            PendingSceneEvents = Ordered(pending.Values.Where(value => value.MapId != map)),
            SceneEventRetirements = [.. quests.SceneEventRetirements, receipt]
        }, map);
    }

    private static Guid RunId<T>(T source) => new(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(source))).AsSpan(0, 16));

    internal static void ValidateClientTriggerProduction(CharacterQuestAssetState tasks, MapGameBusinessRequest request,
        uint map, ClientQuestSceneEventCatalog catalog)
    {
        var token = SceneClientTriggerPackets.ReadCompletion(request.Plaintext);
        var sources = request.Production!.Sources;
        if (sources.Count != 1 || sources[0] is not { ClientTrigger: { } registered } produced
            || registered.Binding != request.Binding || registered.Token != token
            || registered.RegistrationId == Guid.Empty || produced.SourceId != registered.RegistrationId
            || produced.GatewayId != 0 || produced.MapId != map || registered.Origin.MapId != map
            || produced.EventId != registered.CallbackEvent || registered.MovieOperationId == Guid.Empty
            || string.IsNullOrEmpty(registered.MovieName) || registered.BeforeStepSequence < 0)
            throw new InvalidDataException("Native movie completion changed its exact registered Map source, route or callback.");
        if (tasks.PendingClientTrigger != registered.ToPending())
            throw new InvalidDataException("Native movie completion has no matching committed durable registration outbox.");
        ValidatePendingClientTrigger(tasks.PendingClientTrigger, catalog);
    }

    internal static void ValidatePendingClientTrigger(SceneClientTriggerPending pending, ClientQuestSceneEventCatalog catalog)
    {
        pending.Validate();
        var lookup = pending.Origin.Kind == MapSceneEventOriginKind.Quest && pending.Origin.QuestKey is { } key
            ? catalog.GetQuestRoot(key.MissionId, key.Phase, key.SourceSlot, pending.Origin.StartNpc, pending.Origin.RootEventId)
            : catalog.GetForMap(pending.Origin.MapId, pending.Origin.RootEventId);
        var cursor = pending.Dispatch;
        if (lookup.Graph is not { } graph || !graph.Events.TryGetValue(cursor.EventId, out var program)
            || cursor.BranchAccepted != true || cursor.BranchIndex < 0 || cursor.BranchIndex >= program.Branches.Count
            || cursor.ActionIndex < 0 || cursor.ActionIndex >= program.Branches[cursor.BranchIndex].Actions.Count
            || program.Branches[cursor.BranchIndex].Actions[cursor.ActionIndex] is not SceneClientTriggerRegistration
                { Selector: 13, SourceMode: 0 } canonical || canonical.EventId != pending.CallbackEvent
            || !graph.Events.ContainsKey(pending.CallbackEvent)
            || !graph.Events.Values.SelectMany(value => value.Branches).SelectMany(value => value.Actions)
                .OfType<ScenePlayCutScene>().Any(movie => movie.FileName == pending.MovieName && movie.Type is not (2 or 4)))
            throw new InvalidDataException("Native movie completion differs from its canonical registered action closure.");
    }

    internal static byte[][] PendingClientTriggerReadyFrames(SceneClientTriggerPending? pending)
    {
        if (pending is null) return [];
        pending.Validate();
        return [SceneScriptPackets.CutScene(pending.MovieName), SceneClientTriggerPackets.Register(pending.Token)];
    }

    private static QuestSceneEventGraph RequireOrigin(CharacterQuestAssetState tasks, MapSceneEventOrigin origin,
        ClientQuestSceneEventCatalog catalog)
    {
        switch (origin.Kind)
        {
            case MapSceneEventOriginKind.Quest:
                if (origin.QuestKey is not { } key || !tasks.SceneEvents.TryGetValue(key, out var quest) || quest.Completed
                    || quest.EventId != origin.RootEventId || quest.StartNpc != origin.StartNpc || quest.DelaySeconds != origin.DelaySeconds
                    || quest.SourceIdentity == Guid.Empty || quest.SourceIdentity != origin.OriginIdentity)
                    throw new InvalidDataException("Scene graph quest origin no longer matches its role outbox.");
                var qualified = catalog.GetQuestRoot(quest.Key.MissionId, quest.Key.Phase, quest.Key.SourceSlot, quest.StartNpc, quest.EventId);
                return qualified.Graph is { } questGraph && questGraph.MapId == origin.MapId ? questGraph
                    : throw new InvalidDataException(qualified.Diagnostic ?? "Quest scene graph map differs from its origin.");
            case MapSceneEventOriginKind.Item:
                var item = tasks.ItemSceneEvents.SingleOrDefault(value => value.Identity == origin.OriginIdentity && !value.Completed);
                if (item is null || item.MapId != origin.MapId || item.EventId != origin.RootEventId || origin.DelaySeconds != 0)
                    throw new InvalidDataException("Scene graph item origin no longer matches its role outbox.");
                break;
            case MapSceneEventOriginKind.Arrival:
                var arrival = tasks.SceneTransfers.SingleOrDefault(value => value.Identity == origin.OriginIdentity && !value.Completed);
                if (arrival is null || !arrival.Arrived || arrival.MapId != origin.MapId || arrival.EntryEventId != origin.RootEventId || origin.DelaySeconds != 0)
                    throw new InvalidDataException("Scene graph arrival origin no longer matches its role outbox.");
                break;
            case MapSceneEventOriginKind.Runtime:
                var runtime = tasks.SceneEventProgress.SingleOrDefault(value => value.Origin == origin && !value.Progress.Completed);
                var queued = tasks.PendingSceneEvents.SingleOrDefault(value => value.SourceId == origin.OriginIdentity);
                if (runtime is null && (queued.SourceId == Guid.Empty || RuntimeOrigin(queued.SourceId, queued.MapId, queued.EventId) != origin)
                    || origin.OriginIdentity == Guid.Empty || origin.DelaySeconds != 0)
                    throw new InvalidDataException("Scene graph runtime origin no longer matches its fixed role production root.");
                break;
            default: throw new InvalidDataException("Unknown scene graph role outbox family.");
        }
        var result = catalog.GetForMap(origin.MapId, origin.RootEventId);
        var graph = result.Graph ?? throw new InvalidDataException(result.Diagnostic);
        if (origin.NativeGatewaySelection is { } selection)
        {
            if (origin.Kind != MapSceneEventOriginKind.Runtime || !catalog.Gateways.Get(origin.MapId).Gateways.Any(g =>
                    g.RequiresNativeActivation && g.Id == selection.GatewayId && g.EventId == origin.RootEventId))
                throw new InvalidDataException("Native gateway origin lost its canonical interaction identity.");
            SceneGatewaySelectionPolicy.Validate(graph.Events[origin.RootEventId], selection);
        }
        return graph;
    }

    private bool EvaluateRole(ScenePlayerEventCondition condition, CharacterAssetSnapshot state, Character character)
        => condition.Macro switch
        {
            "Event_If_Level" => SceneEventExecutor.Compare(state.Profile.Level, condition.Second, condition.First),
            "Event_If_Gender" => CharacterBodyType.TryEventSelector(condition.First, out var body)
                && (state.Appearance?.BodyType ?? CharacterBodyType.Read(character.Appearance)) == body,
            // Local once-per-completed-screen-source policy. The raw flag
            // controls stay version-specific; no official algorithm claim.
            "Event_If_ScreenMessage" => !state.Quests.SceneEventProgress.Any(p => p.Progress.Completed
                && p.Progress.Termination == MapSceneEventTermination.Completed
                && server.MapQuestServices!.SceneEvents!.GetForMap(p.Origin.MapId, p.Origin.RootEventId).Graph is { } graph
                && graph.Events.Values.SelectMany(e => e.Branches).SelectMany(b => b.Actions)
                    .OfType<SceneScreenMessage>().Any(a => a.TextIndex == condition.Second)),
            "Event_If_MissionCheck" => condition.First switch
            {
                26 => state.Quests.Progress.GetValueOrDefault(condition.Second)?.Status is QuestStatus.Active or QuestStatus.Ready,
                27 => state.Quests.Progress.GetValueOrDefault(condition.Second)?.Status == QuestStatus.Completed,
                28 => state.Quests.Progress.GetValueOrDefault(condition.Second)?.Status != QuestStatus.Completed,
                _ => false
            },
            _ => throw new InvalidDataException("Unqualified role condition in canonical scene event graph.")
        };

    private static CharacterQuestAssetState Complete(CharacterQuestAssetState tasks, MapSceneEventOrigin origin)
        => origin.Kind switch
        {
            MapSceneEventOriginKind.Quest when origin.QuestKey is { } key => tasks with
                { SceneEvents = tasks.SceneEvents.ToDictionary(pair => pair.Key, pair => pair.Key == key
                    && pair.Value.SourceIdentity == origin.OriginIdentity ? pair.Value with { Completed = true } : pair.Value) },
            MapSceneEventOriginKind.Item => tasks with { ItemSceneEvents = tasks.ItemSceneEvents.Select(value =>
                value.Identity == origin.OriginIdentity ? value with { Completed = true } : value).ToArray() },
            MapSceneEventOriginKind.Arrival => tasks with { SceneTransfers = tasks.SceneTransfers.Select(value =>
                value.Identity == origin.OriginIdentity ? value with { Completed = true } : value).ToArray() },
            MapSceneEventOriginKind.Runtime => tasks,
            _ => throw new InvalidDataException("Scene graph completion origin is missing.")
        };

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(
        ArchiveJson.Canonicalize(ArchiveJson.ToElement(value)))).ToLowerInvariant();

    private static MapSceneEventOrigin RuntimeOrigin(Guid identity, uint map, uint eventId)
        => new(RunId(new { Kind = MapSceneEventOriginKind.Runtime, SourceId = identity, MapId = map, EventId = eventId }),
            MapSceneEventOriginKind.Runtime, map, eventId, 0, 0) { OriginIdentity = identity };
    private static MapSceneEventProgress Initial(CharacterSceneEventPending source)
        => new(0, 1, [new(source.EventId, source.DueUtcMs, 1)], null, false);
    private static CharacterSceneEventPending[] Ordered(IEnumerable<CharacterSceneEventPending> sources)
        => sources.OrderBy(value => value.DueUtcMs).ThenBy(value => value.SourceSequence).ThenBy(value => value.SourceId).ToArray();
}
