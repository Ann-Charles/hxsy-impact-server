using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly record struct QuestSceneRunIdentity(byte Family, long PersistedId, QuestSceneEventKey? QuestKey, Guid MemoryIdentity);
    private sealed record QuestSceneRun(QuestSceneEventGraph Graph, SceneEventSchedule Schedule, Action Complete);
    private readonly Dictionary<QuestSceneRunIdentity, QuestSceneRun> questSceneRuns = new();
    private readonly HashSet<QuestSceneRunIdentity> questSceneFaults = new();
    private CharacterQuestAssetState? questSceneObservedAssets;
    private SceneEventInbox? questSceneInbox;
    private TimeSpan questSceneReloadNotBefore;
    private long questScenePendingReads, questSceneStateReads;
    internal (long PendingReads, long StateReads) QuestSceneDatabaseReads =>
        (Interlocked.Read(ref questScenePendingReads), Interlocked.Read(ref questSceneStateReads));
    private CandidateCombatEffectRuntime? questSceneEffects;
    private IReadOnlyDictionary<CombatEffectEntity, uint>? questSceneSourceKeys;
    private bool sceneBuffsRestored;
    private long persistedItemEffectRevision = -1;
    private readonly HashSet<uint> occupiedGateways = new();
    private readonly HashSet<uint> deferredGateways = new();

    private void ProduceGatewayEvents(ScenePoint position)
    {
        if (itemUse is null) return;
        foreach (var gateway in questServices!.SceneEvents!.Gateways.Get(locationMapId).Gateways)
        {
            if (!gateway.Contains(position)) { occupiedGateways.Remove(gateway.Id); continue; }
            if (occupiedGateways.Contains(gateway.Id) || deferredGateways.Contains(gateway.Id)) continue;
            try
            {
                var lookup = questServices.SceneEvents.GetForMap(locationMapId, gateway.EventId);
                var graph = lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic);
                PrepareQuestSceneGraph(graph);
                // The shared durable event producer precedes transient edge state.
                // Reentry/restart can restore a scene whose gate is still enabled.
                itemUse.SaveProducedSceneEvents(character.AccountId, character.Id, [new(locationMapId, gateway.EventId)]);
                occupiedGateways.Add(gateway.Id);
                Log($"gateway entry: map={locationMapId},gateway={gateway.Id},event={gateway.EventId}");
            }
            catch (Exception e) when (e is InvalidDataException or QuestOperationRejected)
            { deferredGateways.Add(gateway.Id); Log($"gateway deferred: map={locationMapId},gateway={gateway.Id},reason={e.Message}"); }
        }
    }

    private void CheckpointSelfItemEffects()
    {
        if (!sceneBuffsRestored || itemUse is null) return;
        if (inventory.DatabasePath.Assets is { } assets)
        {
            sharedScene.TryCheckpointPlayerMemoryItemEffects(sceneLease, persistedItemEffectRevision,
                (instances, elapsed, revision, commitScene) =>
                {
                    var now = ServerNow();
                    assets.Mutate(character.AccountId, character.Id, source =>
                    {
                        var tasks = ItemUseStore.PlanPersistentItemEffects(source.State.Quests, instances, elapsed, now);
                        return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
                        { Changed = !ReferenceEquals(tasks, source.State.Quests), Quests = tasks };
                    }, commitMemory: commitScene);
                    persistedItemEffectRevision = revision;
                });
            return;
        }
        sharedScene.PersistPlayerItemEffects(sceneLease, (instances, elapsed, revision) =>
        {
            if (revision == persistedItemEffectRevision) return;
            itemUse.SavePersistentItemEffects(character.AccountId, character.Id, instances, elapsed, ServerNow());
            persistedItemEffectRevision = revision;
        });
    }

    private void CheckpointProducedItemSceneEvents()
    {
        if (itemUse is null) return;
        if (inventory.DatabasePath.Assets is { } assets)
        {
            sharedScene.TryCheckpointProducedPlayerMemoryEvents(sceneLease, (roots, commitScene) =>
                assets.Mutate(character.AccountId, character.Id, source =>
                {
                    var tasks = ItemUseStore.PlanProducedSceneEvents(source.State.Quests, roots);
                    return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
                    { Changed = !ReferenceEquals(tasks, source.State.Quests), Quests = tasks };
                }, commitMemory: commitScene));
            return;
        }
        sharedScene.PersistProducedPlayerEvents(sceneLease,
            roots => itemUse.SaveProducedSceneEvents(character.AccountId, character.Id, roots));
    }

    private void ApplyQuestSceneBuff(ScenePlayerBuff buff, TimeSpan now, bool persist)
    {
        var effectUtc = ServerNow();
        var self = new CombatEffectEntity(sceneLease.ActorId, sceneLease.Token);
        var proposal = questSceneEffects!.PrepareBatch([new(buff.EffectId, self, self, buff.Level, buff.Stack, buff.DurationTenths)
            { RestoreWithoutOnce = buff.RestoreWithoutOnce, PersistSelfEffect = true }], now);
        if (!proposal.CanCommit) throw new InvalidDataException($"Task event buff={buff.EffectId}: {proposal.Result.Reason}");
        var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, t => questSceneSourceKeys!.GetValueOrDefault(
            (t.Change.After ?? t.Change.Before).Caster), "Current task self-buff candidate, common scene source owner");
        if (persist && inventory.DatabasePath.Assets is { } assets)
        {
            if (!sharedScene.TryCommitMemoryCombatEffectState(sceneLease, proposal, bindings, commitScene =>
                assets.Mutate(character.AccountId, character.Id, source =>
                {
                    var tasks = ItemUseStore.PlanSceneEffectTransitions(source.State.Quests, sceneLease.ActorId, proposal.Result, now, effectUtc);
                    return new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
                    { Changed = !ReferenceEquals(tasks, source.State.Quests), Quests = tasks };
                }, commitMemory: acceptAssets => commitScene(acceptAssets))))
                throw new InvalidDataException($"Task event buff={buff.EffectId} memory commit refused.");
            return;
        }
        // Persist the actual accepted stacks/deadlines before publication.
        if (!sharedScene.TryCommitCombatEffectState(proposal, bindings,
            persist ? () => itemUse?.SaveSceneEffectTransitions(character.AccountId, character.Id,
                sceneLease.ActorId, proposal.Result, now, effectUtc) : null))
            throw new InvalidDataException($"Task event buff={buff.EffectId} commit refused.");
    }

    private void PrepareQuestSceneEvents(uint missionId, QuestPhase phase)
    {
        var definition = questServices!.ReadStore.GetDefinition(missionId);
        foreach (var instruction in definition.Scripts[phase].Instructions.Where(i => i.Name == "AcceptTPA"))
            PrepareSceneTransfer(uint.Parse(instruction.Arguments[0]), uint.Parse(instruction.Arguments[1]), missionAdmission: true);
        foreach (var instruction in definition.Scripts[phase].Instructions.Where(i => i.Name == "MC"))
        {
            if (questServices.SceneEventStore is null || questServices.SceneEvents is null)
                throw new QuestOperationRejected("Task scene event session backend is not configured.");
            var graph = questServices.SceneEvents.Get(definition.StartNpcId, uint.Parse(instruction.Arguments[1])).Graph
                ?? throw new QuestOperationRejected("Task scene event graph is unqualified.");
            PrepareQuestSceneGraph(graph);
        }
    }

    private void PrepareQuestSceneGraph(QuestSceneEventGraph graph)
    {
        if (!sharedScene.TrySnapshot(sceneLease, out var current) || !current.Player.IsAlive)
            throw new QuestOperationRejected("Task scene event requires a live player lease.");
        if (graph.SceneKey != sharedScene.Key.MapId || graph.MapId != locationMapId)
            throw new QuestOperationRejected("Task scene event requires its mapped origin scene.");
        if (!sharedScene.PreparePlayerSceneEvents(sceneLease, graph.InitialEventStates, graph.Events.Values, graph.MapId))
            throw new QuestOperationRejected("Task scene event generator runtime is unqualified.");
        if (graph.Events.Values.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<ScenePlayerTransport>().Any()
            && locationStore is null) throw new QuestOperationRejected("Task event location persistence is unavailable.");
        var buffs = graph.Events.Values.SelectMany(p => p.Branches).SelectMany(b => b.Actions).OfType<ScenePlayerBuff>().ToArray();
        if (buffs.Length == 0) return;
        if (targetSkills is null || !PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills,
            out questSceneEffects, out questSceneSourceKeys)) throw new QuestOperationRejected("Task event common effect owner is unavailable.");
        var self = new CombatEffectEntity(sceneLease.ActorId, sceneLease.Token);
        foreach (var buff in buffs)
        {
            var proposal = questSceneEffects!.PrepareBatch([new(buff.EffectId, self, self, buff.Level, 1, buff.DurationTenths)], current.Scene.Elapsed);
            if (!proposal.CanCommit) throw new QuestOperationRejected($"Task event buff={buff.EffectId}: {proposal.Result.Reason}");
            _ = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, t => questSceneSourceKeys!.GetValueOrDefault(
                (t.Change.After ?? t.Change.Before).Caster), "Current task self-buff candidate, common scene source owner");
        }
    }

    // Runs only under operationGate; each scene action also verifies the current
    // lease under the scene gate. Session disposal retires the transient queues.
    private async Task AdvanceQuestSceneEventsAsync(IGameConnection connection, CancellationToken ct)
    {
        if (!migrationSent || closing) return;
        // Remote persistence never selects a legacy SQL callback beneath a
        // scene gate. Prepare the role's common authority before any action.
        if (inventory.DatabasePath.IsArchive)
            await inventory.DatabasePath.EnableAssets().ReadAsync(character.AccountId, character.Id, ct);
        if (!sharedScene.TrySnapshot(sceneLease, out var observation)) { questSceneRuns.Clear(); return; }
        if (!observation.Player.IsAlive) { CheckpointSelfItemEffects(); questSceneRuns.Clear(); questSceneInbox?.Request(PendingSceneEventKinds.All); return; }
        var now = observation.Scene.Elapsed;
        // Item Buff restore/checkpoint also serves ordinary attribute potions;
        // it has no dependency on a quest inbox or a scene event graph.
        if (!sceneBuffsRestored && itemUse is not null)
        {
            var buffs = itemUse.ReadSceneBuffs(character.AccountId, character.Id, ServerNow());
            if (buffs.Count != 0)
            {
                if (targetSkills is null || !PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills,
                    out questSceneEffects, out questSceneSourceKeys)) return;
                foreach (var buff in buffs) ApplyQuestSceneBuff(buff, now, false);
                if (scene is not null) await scene.RefreshAsync(connection, ct);
                await RefreshQuestGoalsAsync(connection, ct);
            }
            sceneBuffsRestored = true;
        }
        CheckpointSelfItemEffects();
        if (questServices?.SceneEvents is null || questServices.SceneEventStore is null) return;
        questSceneInbox ??= new(character.Id, new[] { inventory.DatabasePath, questServices.ReadStore.DatabaseTarget,
            questServices.SceneEventStore.DatabaseTarget, itemUse?.DatabaseTarget }
            .OfType<BusinessDatabaseTarget>().Select(target => target.SceneEvents));
        ProduceGatewayEvents(observation.Player.Position);
        CheckpointProducedItemSceneEvents();
        var pending = now >= questSceneReloadNotBefore ? questSceneInbox.Take() : PendingSceneEventKinds.None;
        if (inventory.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out var eventAssets) == true)
        {
            pending = now >= questSceneReloadNotBefore && !ReferenceEquals(questSceneObservedAssets, eventAssets!.Quests)
                ? PendingSceneEventKinds.All : PendingSceneEventKinds.None;
            if (pending != PendingSceneEventKinds.None) questSceneObservedAssets = eventAssets!.Quests;
        }
        if (pending != PendingSceneEventKinds.None)
        {
            try
            {
                if (pending.HasFlag(PendingSceneEventKinds.Arrival))
                {
                    if (locationStore is not null && inventory.DatabasePath.Assets is null) Interlocked.Increment(ref questScenePendingReads);
                    QueueSceneArrival(now);
                }
                if (pending.HasFlag(PendingSceneEventKinds.Item) && itemUse is not null)
                {
                    if (inventory.DatabasePath.Assets is null) Interlocked.Increment(ref questScenePendingReads);
                    foreach (var root in itemUse.PendingSceneEvents(character.AccountId, character.Id, locationMapId))
                    {
                        var receipt = new QuestSceneRunIdentity(1, root.MemoryIdentity == Guid.Empty ? root.Id : 0, null, root.MemoryIdentity);
                        if (questSceneRuns.ContainsKey(receipt) || questSceneFaults.Contains(receipt)) continue;
                        try
                        {
                            var lookup = questServices.SceneEvents.GetForMap(root.MapId, root.EventId);
                            if (lookup.Graph is not { } graph) throw new InvalidDataException(lookup.Diagnostic);
                            PrepareQuestSceneGraph(graph);
                            var schedule = new SceneEventSchedule(graph.Events);
                            schedule.Enqueue(root.EventId, 0, now);
                            questSceneRuns.Add(receipt, new(graph, schedule, () => itemUse.CompleteSceneEvent(character.AccountId, character.Id, root)));
                            Log($"item scene root queued: receipt={root.Id},map={root.MapId},event={root.EventId}");
                        }
                        catch (Exception error) when (error is QuestOperationRejected or InvalidDataException)
                        { questSceneFaults.Add(receipt); Log($"item scene root deferred: receipt={root.Id},reason={error.Message}"); }
                    }
                }
                if (pending.HasFlag(PendingSceneEventKinds.Quest))
                {
                    if (inventory.DatabasePath.Assets is null) Interlocked.Increment(ref questScenePendingReads);
                    foreach (var root in questServices.SceneEventStore.Pending(character.AccountId, character.Id))
                    {
                        var receipt = new QuestSceneRunIdentity(2, root.MemoryKey is null ? root.Id : 0, root.MemoryKey, Guid.Empty);
                        if (questSceneRuns.ContainsKey(receipt) || questSceneFaults.Contains(receipt)) continue;
                        try
                        {
                            var lookup = questServices.SceneEvents.Get(root.StartNpc, root.EventId);
                            if (lookup.Graph is not { } graph) throw new InvalidDataException(lookup.Diagnostic);
                            PrepareQuestSceneGraph(graph);
                            var schedule = new SceneEventSchedule(graph.Events);
                            schedule.Enqueue(root.EventId, root.DelaySeconds, now);
                            questSceneRuns.Add(receipt, new(graph, schedule, () => questServices.SceneEventStore.Complete(character.AccountId, character.Id, root)));
                            Log($"quest scene root queued: receipt={root.Id}, mission={root.MissionId}, scene={graph.SceneKey}, event={root.EventId}, delay={root.DelaySeconds}s");
                        }
                        catch (Exception error) when (error is QuestOperationRejected or InvalidDataException)
                        { questSceneFaults.Add(receipt); Log($"quest scene root deferred: receipt={root.Id}, reason={error.Message}"); }
                    }
                }
            }
            catch
            {
                questSceneInbox.Request(pending);
                questSceneObservedAssets = null;
                // A known failed operation may retry on a memory deadline; idle
                // successful sessions never issue a periodic discovery query.
                questSceneReloadNotBefore = now + TimeSpan.FromSeconds(1);
                throw;
            }
        }
        // Timer ticks only inspect memory. Read authoritative mission predicates
        // once for an actual due dispatch, never while waiting for its deadline.
        if (!questSceneRuns.Values.Any(run => run.Schedule.HasDue(now))) return;
        if (inventory.DatabasePath.Assets is null) Interlocked.Increment(ref questSceneStateReads);
        var missionStates = questServices.ReadStore.GetAll(character.AccountId, character.Id).ToDictionary(p => p.MissionId, p => p.Status);
        foreach (var (id, run) in questSceneRuns.ToArray())
        {
            var packets = new List<byte[]>();
            var transported = false;
            var equipmentChanged = false;
            PlayerWeaponResourceReceipt? memoryEquipmentReceipt = null;
            try
            {
                // One callback per tick; zero-delay children still get their own
                // dispatch boundary, preventing recursive scene/SQLite reentry.
                if (run.Schedule.TakeDue(now) is not { } program) continue;
                var execution = !sharedScene.EvaluatePlayerSceneCondition(sceneLease, new SceneEventStateCondition(program.EventId, true))
                    ? new SceneEventExecution(0, 0)
                    : SceneEventExecutor.Execute(program, new(run.Graph.SceneKey, ClientQuestSceneEventCatalog.Capabilities,
                    c => c is ScenePlayerEventCondition condition ? (condition.Macro == "Event_If_Level"
                        ? SceneEventExecutor.Compare(profile.Level, condition.Second, condition.First)
                        : condition.Macro == "Event_If_Gender" ? CharacterBodyType.TryEventSelector(condition.First, out var body)
                            && CharacterBodyType.Read(character.Appearance) == body
                        : condition.First switch
                        {
                            26 => missionStates.GetValueOrDefault(condition.Second) is QuestStatus.Active or QuestStatus.Ready,
                            27 => missionStates.GetValueOrDefault(condition.Second) == QuestStatus.Completed,
                            28 => missionStates.GetValueOrDefault(condition.Second) != QuestStatus.Completed,
                            _ => false
                        }) : sharedScene.EvaluatePlayerSceneCondition(sceneLease, c), Apply));
                Log($"quest scene event executed: receipt={id}, event={program.EventId}, branches={execution.MatchedBranches}, actions={execution.AppliedActions}");
                if (run.Schedule.IsComplete)
                {
                    run.Complete();
                    questSceneRuns.Remove(id);
                }
            }
            catch (Exception error) when (error is InvalidDataException or QuestOperationRejected or InventoryOperationException)
            {
                questSceneRuns.Remove(id); questSceneFaults.Add(id);
                Log($"quest scene event stopped: receipt={id}, reason={error.Message}");
            }
            // Durable mutations and queue advancement precede transport. Sending
            // cannot reapply a reward or repeat an already dispatched callback.
            foreach (var packet in packets) await connection.SendAsync(packet, ct);
            if (memoryEquipmentReceipt is not null) await PublishWeaponReceiptAsync(memoryEquipmentReceipt, connection, ct);
            else if (equipmentChanged) await RefreshWeaponAttributesAsync(connection, ct);
            if (AutomaticMapTransition) return;
            if (scene is not null) await scene.RefreshAsync(connection, ct);
            await RefreshQuestGoalsAsync(connection, ct);
            if (transported) Log(FormattableString.Invariant($"quest scene transport: x={reportedX:F3}, y={reportedY:F3}"));

            bool Apply(SceneEventAction action)
            {
                if (AutomaticMapTransition) return false;
                switch (action)
                {
                    case SceneEventStateChange or SceneGeneratorControl:
                        if (!sharedScene.TryApplyPlayerSceneState(sceneLease, action)) throw new InvalidDataException("Task scene state owner unavailable.");
                        return true;
                    case SceneTriggerEvent trigger:
                        run.Schedule.Enqueue(trigger.EventId, trigger.DelaySeconds, now); return true;
                    case SceneGeneratorAction generator:
                        if (!sharedScene.TryApplyPlayerSceneAction(sceneLease, generator)) throw new InvalidDataException("Task event actor lease expired.");
                        return true;
                    case SceneScreenMessage message: packets.Add(SceneScriptPackets.ScreenMessage(message.Text)); return true;
                    case SceneBlackOut blackOut: packets.Add(SceneScriptPackets.BlackOut(blackOut.Texts)); return true;
                    case ScenePlayCutScene cutScene: packets.Add(SceneScriptPackets.CutScene(cutScene.FileName)); return true;
                    case ScenePlayerBuff buff:
                    {
                        ApplyQuestSceneBuff(buff, now, true);
                        return true;
                    }
                    case ScenePlayerBuffRemoval removal:
                        if (inventory.DatabasePath.Assets is { } buffAssets)
                        {
                            if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, fury, scope) =>
                            {
                                CharacterInitialProfile? proposed = null;
                                var result = buffAssets.Mutate(character.AccountId, character.Id, source =>
                                {
                                    var memoryProfile = questServices!.Create(new(fury, 0, 0, 0, 0, 0)).ProjectMemoryProfile(character.Id, source.State.Profile, source.State.Inventory);
                                    proposed = memoryProfile with { CurrentHp = scope.ProjectCurrentHp(memoryProfile, [removal.EffectId]) };
                                    return new CharacterAssetMutation<bool>(source.State.Inventory, memoryProfile, true)
                                    { Quests = source.State.Quests with { SceneBuffs = source.State.Quests.SceneBuffs.Where(p => p.Key != removal.EffectId).ToDictionary() } };
                                }, commitMemory: accept => scope.Commit(proposed!, accept, [removal.EffectId]));
                                return new ScenePersistedHealth<bool>(result, proposed!.CurrentHp, proposed.MaxHp, proposed);
                            }, out var memoryRemoval)) throw new InvalidDataException($"Task event buff={removal.EffectId} removal owner unavailable.");
                            profile = memoryRemoval!.AppliedProfile ?? profile;
                            return true;
                        }
                        if (!sharedScene.TryCommitPlayerHealth(sceneLease, actor =>
                        {
                            sharedScene.CaptureCommittedPlayerBuffRemoval(sceneLease)!.Authorize(character.Id, [removal.EffectId]);
                            itemUse?.RemoveSceneBuff(character.AccountId, character.Id, removal.EffectId);
                            return new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp);
                        }, out _, [removal.EffectId]))
                            throw new InvalidDataException($"Task event buff={removal.EffectId} removal owner unavailable.");
                        return true;
                    case ScenePlayerEquipOwned equip:
                    {
                        if (inventory.DatabasePath.Assets is not null)
                        {
                            memoryEquipmentReceipt = ExecuteOwnedEquipmentMutation(equip.ItemIds);
                            return true;
                        }
                        var before = inventory.Get(character.AccountId, character.Id);
                        snapshot = ExecuteCombatEquipmentMutation(() =>
                            snapshot = inventory.EquipOwnedTemplates(character.AccountId, character.Id, equip.ItemIds));
                        packets.AddRange(InventoryStatePublisher.Prepare(before, snapshot, inventory.GetDefinition));
                        equipmentChanged |= !CombatEquipment(before).SequenceEqual(CombatEquipment(snapshot));
                        return true;
                    }
                    case ScenePlayerTransport transport:
                        if (transport.MapId != locationMapId)
                        {
                            PrepareSceneTransfer(transport.MapId, transport.AreaId);
                            if (inventory.DatabasePath.Assets is { } transportAssets)
                                transportAssets.Mutate(character.AccountId, character.Id, source =>
                                {
                                    var context = new QuestMemoryEffectsContext(character.Id, source);
                                    SceneTransferStore.PlanMemory(context, questServices!.SceneEvents!, transport.MapId, transport.AreaId);
                                    return new CharacterAssetMutation<bool>(context.Inventory, context.Profile, true)
                                    { Quests = context.Quests, Location = context.Location };
                                });
                            else using (var db = BusinessDatabase.Open(inventory.DatabasePath))
                            using (var tx = db.BeginTransaction(deferred: false))
                            {
                                BusinessDatabase.RequireOwner(db, tx, character.AccountId, character.Id);
                                SceneTransferStore.Commit(db, tx, character.Id, questServices!.SceneEvents!, transport.MapId, transport.AreaId);
                                tx.Commit();
                            }
                            ProtectCommittedTransfer();
                            return true;
                        }
                        if (!sharedScene.TryTransportPlayer(sceneLease, transport.Position, () =>
                        {
                            if (inventory.DatabasePath.Assets is { } locationAssets)
                            {
                                locationAssets.Mutate(character.AccountId, character.Id, source =>
                                    new CharacterAssetMutation<bool>(source.State.Inventory, source.State.Profile, true)
                                    { Location = new(locationMapId, sharedScene.Key.MapId, sharedScene.Key.InstanceId, transport.Position, ServerNow()) });
                                return;
                            }
                            if (!locationStore!.Save(character.AccountId, character.Id,
                                new(locationMapId, sharedScene.Key.MapId, sharedScene.Key.InstanceId, transport.Position, ServerNow())))
                                throw new InvalidDataException("Task event location checkpoint was superseded.");
                        }, out var scenePublished))
                            throw new InvalidDataException("Task event transport lease expired.");
                        if (!scenePublished) return true; // Durable success for a detached lease; never repeat location storage.
                        reportedX = transport.Position.X; reportedY = transport.Position.Y; preserveUnavailableLocation = false;
                        jumps = new(); npcInteraction.Clear(); npcShopContext = null; questWindow = null;
                        packets.Add(MovementPackets.PositionAcknowledgement(sceneLease.ActorId, reportedX, reportedY));
                        packets.Add(SceneEntityPackets.Stop(sceneLease.ActorId, reportedX, reportedY));
                        transported = true; return true;
                    default: throw new InvalidDataException("Unqualified task scene action.");
                }
            }
        }
    }
}
