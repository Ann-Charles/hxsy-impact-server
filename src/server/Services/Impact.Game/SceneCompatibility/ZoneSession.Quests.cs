using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly QuestSessionServices? questServices;
    private sealed record QuestWindowContext(uint MissionId, ushort State, uint ActorId, uint BiologyId);
    private QuestWindowContext? questWindow;
    private long questDeathSequence;
    private ushort? questObservedLevel;
    private SceneKnownEnchantState? questObservedEnchantFacts;
    private readonly Dictionary<(uint Mission, byte Kind, uint Target), ushort> questInventoryCounts = new();
    private InventorySnapshot? questObservedInventory;
    private sealed record QuestObservationResult(InventorySnapshot Inventory, ushort Level,
        SceneKnownEnchantState Enchants, QuestClientSnapshot Snapshot, IReadOnlyList<QuestProgress> Changed,
        long? AssetSequence = null, long? AssetVersion = null);
    private Task<QuestObservationResult>? pendingQuestObservation;
    private long questObservationRetryAt;
    private long questAutomaticObservationCount;
    internal long QuestAutomaticObservationCount => Interlocked.Read(ref questAutomaticObservationCount);
    private readonly HashSet<uint> questObservationChanged = [];
    private sealed class QuestOperationRejected(string reason) : Exception(reason);

    private SceneKnownEnchantState CaptureQuestEnchantFacts()
    {
        var state = sharedScene.CaptureCommittedPlayerEnchants(sceneLease);
        var external = Volatile.Read(ref knownSelfEffects);
        var stacks = state.Stacks.ToDictionary();
        var complete = state.IsComplete && external.IsComplete;
        foreach (var pair in external.Stacks)
            if (!stacks.TryAdd(pair.Key, pair.Value)) complete = false; // no guessed duplicate-source aggregation
        return new(complete, new System.Collections.ObjectModel.ReadOnlyDictionary<uint, ushort>(stacks));
    }

    private NativeQuestStore QuestObservedStore() => questServices!.ReadStore.WithEnchantFacts(CaptureQuestEnchantFacts());

    private async Task HandleQuestOperationAsync(PacketReader reader, IGameConnection connection, CancellationToken ct)
    {
        var request = QuestPackets.ReadOperation(reader);
        var durableCommitted = false;
        try
        {
            if (questServices is null || !sharedScene.TrySnapshot(sceneLease, out var observation)
                || !observation.Player.IsAlive) throw new QuestOperationRejected("No live task session.");
            var store = QuestObservedStore();
            var diagnostics = store.Check(request.MissionId);
            if (diagnostics.Count != 0) throw new QuestOperationRejected("Task macros/backend: "
                + string.Join("; ", diagnostics.Select(d => $"{d.Name}: {d.Reason}")));
            if (request.Argument != uint.MaxValue) throw new QuestOperationRejected("Choice/share arguments are not mapped.");
            if (request.WindowState == 9)
            {
                questWindow = null;
                var previous = store.Get(character.AccountId, character.Id, request.MissionId);
                if (previous?.Status == QuestStatus.Completed) throw new QuestOperationRejected("Task is already delivered.");
                if (previous is null && !store.PreviewAcceptance(character.AccountId, character.Id, request.MissionId).Success)
                    throw new QuestOperationRejected("Task acceptance prerequisites are not met.");
                // Current task-card click / V15 op9 opens state1 with context0; it is not acceptance.
                await OpenQuestWindowAsync(request.MissionId, previous is null ? (ushort)1 : (ushort)3, 0, 0, connection, ct);
                return;
            }
            var window = questWindow;
            if (window is null || window.MissionId != request.MissionId || window.State != request.WindowState
                || request.WindowState is not (1 or 2)) throw new QuestOperationRejected("No matching server-opened task window.");
            questWindow = null; // one request consumes the capability, even when it is rejected
            if (window.ActorId != 0 && await GetTalkingTargetAsync(window.ActorId, window.BiologyId, ct) is null)
                throw new QuestOperationRejected("Task NPC is no longer visible/alive/nearby.");
            if (request.WindowState == 2 && window.ActorId == 0)
                throw new QuestOperationRejected("Turn-in requires a verified nearby NPC.");
            var operation = request.WindowState == 1 ? QuestOperation.Accept : QuestOperation.TurnIn;
            PrepareQuestSceneEvents(request.MissionId, operation == QuestOperation.Accept ? QuestPhase.AcceptAction : QuestPhase.RewardAction);
            QuestStatus? committedStatus = null;
            // HandleCoreAsync owns operationGate. The core takes scene gate, captures actual Fury,
            // commits once, then releases scene gate before transport; never call the public wrapper here.
            await CommitQuestProgressCoreAsync(request.MissionId, operation, (actor, fury) =>
            {
                if (!actor.IsAlive) throw new QuestOperationRejected("Dead player cannot operate a task.");
                var commit = questServices.Create(new(fury, 0, 0, 0, 0, 0)).WithEnchantFacts(CaptureQuestEnchantFacts(),
                    sharedScene.CaptureCommittedPlayerBuffRemoval(sceneLease)).ExecuteWithReceipt(
                    character.AccountId, character.Id, request.MissionId, operation, ValidatePlayerProgressProfile,
                    refreshBeforeTurnIn: progress.DatabasePath.Assets is not null);
                if (!commit.Commit.Planning.Success) throw new QuestOperationRejected(commit.Commit.Planning.Rejection ?? "Task rejected.");
                durableCommitted = true;
                ProtectCommittedTransfer();
                Log($"quest durable commit: mission={request.MissionId}, operation={operation}, state={(ushort)commit.Commit.Progress!.Status}, XP={commit.Profile!.Experience}, level={commit.Profile.Level}");
                return new ScenePersistedHealth<NativeQuestCommit>(commit, commit.Profile!.CurrentHp,
                    commit.Profile.MaxHp, commit.Profile);
            }, async (transition, token) =>
            {
                var commit = transition.Result;
                committedStatus = commit.Commit.Progress!.Status;
                snapshot = commit.Inventory!;
                if (operation == QuestOperation.TurnIn)
                    await connection.SendAsync(QuestPackets.Window(4, request.MissionId, window.BiologyId), token);
                var quests = AdoptQuestSnapshot(commit.ClientSnapshot
                    ?? throw new InvalidDataException("Committed quest snapshot is missing."));
                await SendQuestProgressSnapshotAsync(quests.Progress.Single(p => p.MissionId == request.MissionId), quests, connection, token);
                await SendQuestSnapshotAsync(connection, token, quests);
                await InventoryStatePublisher.PublishAsync(connection, commit.BeforeInventory!, commit.Inventory!, inventory.GetDefinition, token);
                if (commit.Hotbars is { } bars) await connection.SendAsync(HotbarPackets.Initial(bars), token);
                if (operation == QuestOperation.TurnIn)
                {
                    await CurrencyStatePublisher.PublishChangesAsync(connection, commit.Before!.ExtendedProperties,
                        profile.ExtendedProperties, token, refreshKeys: [1]);
                    await PlayerProgressPublisher.PublishAsync(connection, sceneLease.ActorId,
                        checked((uint)character.Id), commit.Before!, profile, token,
                        abilities: transition.NewAbilities, updatedAbilities: transition.UpdatedAbilities,
                        attributes: profile.AttributeBuildPlan is null ? null : sharedScene.ReadPlayerAttributes(sceneLease));
                    await PlayerNotificationPublisher.ExperienceAsync(connection, commit.ExperienceRewards, token);
                    if (weaponExpert is not null && (transition.Before.Level != profile.Level
                        || transition.Before.WeaponExpert != profile.WeaponExpert))
                        await SendWeaponExpertAsync(connection, token);
                    await PublishPassiveAttributeSnapshotAsync(connection, token);
                }
                durableCommitted = true;
                ProtectCommittedTransfer();
                Log($"quest memory admitted: mission={request.MissionId}, operation={operation}, state={(ushort)commit.Commit.Progress!.Status}, XP={profile.Experience}, level={profile.Level}");
            }, ct, operation == QuestOperation.TurnIn ? store.BuffsToRecycle(request.MissionId) : null, () => durableCommitted = true);
            if (operation == QuestOperation.TurnIn && store.BuffsToRecycle(request.MissionId).Count != 0
                && scene is not null && !await scene.RefreshAsync(connection, ct))
                throw new InvalidDataException("Buff recycling scene lease expired after the durable delivery.");
            if (AutomaticMapTransition) return;
            if (window.ActorId != 0 && await GetTalkingTargetAsync(window.ActorId, window.BiologyId, ct) is { } npc)
            {
                if (operation == QuestOperation.TurnIn) await OpenFollowupQuestAsync(npc, request.MissionId, connection, ct);
                else if (committedStatus == QuestStatus.Ready)
                    await OpenQuestWindowAsync(request.MissionId, 2, npc.ActorId, npc.BiologyId, connection, ct);
            }
        }
        catch (Exception error) when (error is QuestOperationRejected or InvalidDataException or InventoryOperationException)
        {
            // Reward persistence and subsequent presentation have different outcomes.
            // Never label an already committed reward as a failed transaction.
            if (durableCommitted)
            {
                Log($"quest post-commit publication blocked: window={request.WindowState}, mission={request.MissionId}, reason={error.Message}");
                await connection.SendAsync(ChannelTextPackets.Literal("任务变更已接纳，后续显示暂时受阻，服务端已记录原因。"), ct);
            }
            else
            {
                await connection.SendAsync(RequestFailurePackets.Failure(QuestPackets.OperationMessage), ct);
                Log($"quest operation rejected: window={request.WindowState}, mission={request.MissionId}, reason={error.Message}");
            }
        }
    }

    // The verified interaction credits conversation independently of which task,
    // item-transfer or ordinary menu is selected for presentation.
    private async Task CreditNpcQuestTalkAsync(SharedSceneActor actor, IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null || questServices.AtNpc(actor.BiologyId).Count == 0) return;
        var store = QuestObservedStore();
        await RefreshQuestGoalsAsync(connection, ct);
        var eventResult = store.RecordEvent(character.AccountId, character.Id,
            new(QuestObjectiveEventKind.NpcTalk, Guid.NewGuid(), actor.BiologyId));
        await SendQuestChangesAsync(eventResult.Progress, eventResult.ClientSnapshot, connection, ct);
    }

    private async Task<bool> TryOpenNpcQuestAsync(SharedSceneActor actor, IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null || questServices.AtNpc(actor.BiologyId).Count == 0) return false;
        var store = QuestObservedStore();
        var definitions = questServices.SupportedAtNpc(actor.BiologyId);
        var progressById = (progress.DatabasePath.Assets is not null ? CurrentLiveQuestSnapshot()?.Progress : null)
            ?? store.GetAll(character.AccountId, character.Id);
        var progressByMission = progressById.ToDictionary(p => p.MissionId);
        var acceptance = store.PreviewAcceptances(character.AccountId, character.Id,
            definitions.Where(d => d.StartNpcId == actor.BiologyId && !progressByMission.ContainsKey(d.Id)).Select(d => d.Id));
        foreach (var definition in definitions.OrderBy(d => progressByMission.GetValueOrDefault(d.Id)?.Status == QuestStatus.Ready ? 0
            : progressByMission.ContainsKey(d.Id) ? 1 : 2).ThenBy(d => d.Id))
        {
            var progress = progressByMission.GetValueOrDefault(definition.Id);
            if (progress?.Status == QuestStatus.Completed) continue;
            if (progress is null && definition.StartNpcId != actor.BiologyId
                || progress is not null && definition.FinishNpcId != actor.BiologyId) continue;
            if (progress is null && !acceptance[definition.Id].Success) continue;
            var state = progress is null ? (ushort)1 : progress.Status == QuestStatus.Ready ? (ushort)2 : (ushort)3;
            await OpenQuestWindowAsync(definition.Id, state, actor.ActorId, actor.BiologyId, connection, ct);
            return true;
        }
        foreach (var definition in questServices.AtNpc(actor.BiologyId).Where(d => d.StartNpcId == actor.BiologyId
            && !progressByMission.ContainsKey(d.Id)).OrderBy(d => d.Id))
        {
            var diagnostics = store.Check(definition.Id);
            if (diagnostics.Count == 0 || !store.AcceptancePrerequisitesMet(character.AccountId, character.Id, definition.Id)) continue;
            await PublishQuestBlockedAsync(actor.BiologyId, definition.Id, diagnostics, connection, ct);
            await connection.SendAsync(RequestFailurePackets.Failure(27827), ct);
            return true;
        }
        return false;
    }

    private async Task OpenQuestWindowAsync(uint mission, ushort state, uint actor, uint biology,
        IGameConnection connection, CancellationToken ct)
    {
        if (state == 1 && sceneRegistry is not null && questServices?.SceneEvents is not null)
        {
            try
            {
                foreach (var instruction in questServices.ReadStore.GetDefinition(mission).Scripts[QuestPhase.AcceptAction]
                    .Instructions.Where(i => i.Name == "AcceptTPA"))
                    PrepareSceneTransfer(QuestNativeRules.U(instruction.Arguments[0]),
                        QuestNativeRules.U(instruction.Arguments[1]), missionAdmission: true);
            }
            catch (InvalidDataException error)
            {
                questWindow = null;
                Log($"quest admission blocked before offer: mission={mission}, reason={error.Message}");
                await connection.SendAsync(ChannelTextPackets.Literal("目标场景的任务事件尚未接通，暂时无法接取该任务。"), ct);
                return;
            }
        }
        questWindow = new(mission, state, actor, biology);
        await connection.SendAsync(QuestPackets.Window(state, mission, biology), ct);
        Log($"quest window opened: mission={mission}, state={state}, actor=0x{actor:X8}, context={biology}");
    }

    private async Task<QuestClientSnapshot?> SendQuestChangesAsync(IReadOnlyList<QuestProgress> changed, QuestClientSnapshot? committed,
        IGameConnection connection, CancellationToken ct)
    {
        if (changed.Count == 0) return null;
        var current = AdoptQuestSnapshot(committed ?? questServices!.ReadStore.ReadClientSnapshot(character.AccountId, character.Id));
        foreach (var task in changed)
            await SendQuestProgressSnapshotAsync(current.Progress.Single(p => p.MissionId == task.MissionId), current, connection, ct);
        return current;
    }

    private async Task SendQuestProgressSnapshotAsync(QuestProgress progress, QuestClientSnapshot current,
        IGameConnection connection, CancellationToken ct)
    {
        var done = checked((ushort)current.Progress.Count(p => p.Status == QuestStatus.Completed));
        await connection.SendAsync(QuestPackets.Progress(progress, done), ct);
        if (this.progress.DatabasePath.Assets is not null) questPublishedProgress[progress.MissionId] = progress;
        if (progress.Status is not (QuestStatus.Active or QuestStatus.Ready)) return;
        foreach (var goal in current.MonsterGoals.Where(g => g.MissionId == progress.MissionId))
            await connection.SendAsync(QuestPackets.MonsterGoal(progress.MissionId, goal.MonsterId, goal.Count, done), ct);
        foreach (var goal in current.InventoryGoals.Where(g => g.MissionId == progress.MissionId))
        {
            await connection.SendAsync(QuestPackets.InventoryGoal(goal, checked((ushort)done)), ct);
            questInventoryCounts[(goal.MissionId, goal.Kind, goal.TargetId)] = goal.Count;
        }
    }

    private async Task<QuestClientSnapshot> SendQuestSnapshotAsync(IGameConnection connection, CancellationToken ct, QuestClientSnapshot? committed = null)
    {
        var current = committed ?? AdoptQuestSnapshot(questServices!.ReadStore.ReadClientSnapshot(character.AccountId, character.Id));
        await connection.SendAsync(QuestPackets.Snapshot(current), ct);
        if (progress.DatabasePath.Assets is not null)
            foreach (var task in current.Progress) questPublishedProgress[task.MissionId] = task;
        return current;
    }

    private async Task OpenFollowupQuestAsync(SharedSceneActor npc, uint delivered, IGameConnection connection, CancellationToken ct)
    {
        // Offer the next qualified task at this same verified NPC. The current official
        // 3261 -> 3234 sequence opens window1 then waits for C59378 state1 confirmation.
        var existing = questServices!.ReadStore.GetAll(character.AccountId, character.Id).Select(p => p.MissionId).ToHashSet();
        var store = QuestObservedStore();
        uint? blocked = null;
        IReadOnlyList<QuestDiagnostic>? blockedDiagnostics = null;
        var candidates = questServices.AtNpc(npc.BiologyId).Where(d => d.Id < ushort.MaxValue && d.StartNpcId == npc.BiologyId
            && !existing.Contains(d.Id) && d.Scripts[QuestPhase.AcceptCondition].Instructions.Any(i => i.Name == "If_FMS"
                && i.Arguments.Count == 2 && i.Arguments[1] == "done"
                && i.Arguments[0].Split(';').Contains(delivered.ToString(System.Globalization.CultureInfo.InvariantCulture))))
            .OrderBy(d => d.Id).ToArray();
        var acceptance = store.PreviewAcceptances(character.AccountId, character.Id,
            candidates.Where(d => store.Check(d.Id).Count == 0).Select(d => d.Id));
        foreach (var definition in candidates)
        {
            var diagnostics = store.Check(definition.Id);
            if (diagnostics.Count != 0)
            {
                if (blocked is null && store.AcceptancePrerequisitesMet(character.AccountId, character.Id, definition.Id))
                { blocked = definition.Id; blockedDiagnostics = diagnostics; }
                continue;
            }
            if (!acceptance[definition.Id].Success) continue;
            await OpenQuestWindowAsync(definition.Id, 1, npc.ActorId, npc.BiologyId, connection, ct);
            return;
        }
        // The delivered transaction is already committed. A blocked successor is
        // reported separately and must never turn that success into a failed receipt.
        if (blocked is { } mission)
            await PublishQuestBlockedAsync(npc.BiologyId, mission, blockedDiagnostics!, connection, ct);
    }

    private async Task PublishQuestBlockedAsync(uint npc, uint mission, IReadOnlyList<QuestDiagnostic> diagnostics,
        IGameConnection connection, CancellationToken ct)
    {
        Log($"quest NPC task blocked: npc={npc}, mission={mission}, reason="
            + string.Join("; ", diagnostics.Select(d => $"{d.Phase}/{d.Slot}/{d.Name}: {d.Reason}")));
        await connection.SendAsync(ChannelTextPackets.Literal($"任务 {mission} 暂时无法接取，服务端已记录原因；已交付任务和奖励已生效。"), ct);
    }

    private async Task RefreshQuestGoalsAsync(IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null) return;
        if (progress.DatabasePath.Assets is not null)
        {
            var memoryRefreshed = QuestObservedStore().RefreshActiveWithSnapshot(character.AccountId, character.Id);
            AdoptQuestSnapshot(memoryRefreshed.Snapshot);
            await PublishLiveQuestProjectionAsync(connection, ct);
            return;
        }
        var refreshed = QuestObservedStore().RefreshActiveWithSnapshot(character.AccountId, character.Id);
        await SendQuestChangesAsync(refreshed.Changed, refreshed.Snapshot, connection, ct);
        await PublishQuestInventoryGoalsAsync(refreshed.Snapshot, connection, ct);
        questObservedInventory = snapshot;
    }

    // Capture and publish under the input gate; automatic SQL runs outside it.
    // Death counters and drops are handled by the durable death dispatcher.
    private async Task CreditQuestDeathsAsync(IGameConnection connection, CancellationToken ct)
    {
        if (questServices is null || !migrationSent || closing || !sharedScene.TrySnapshot(sceneLease, out var observation)) return;
        if (progress.DatabasePath.Assets is not null)
        {
            var currentEnchants = CaptureQuestEnchantFacts();
            var memory = progress.DatabasePath.Assets;
            if (!memory.TryRead(character.AccountId, character.Id, out var currentAssets)) return;
            if (!ReferenceEquals(questObservedInventory, currentAssets!.Inventory) || questObservedLevel != observation.Player.Level
                || questObservedEnchantFacts is null || !SameQuestEnchants(questObservedEnchantFacts, currentEnchants))
            {
                var refreshed = questServices.ReadStore.WithEnchantFacts(currentEnchants).RefreshActiveWithSnapshot(character.AccountId, character.Id);
                AdoptQuestSnapshot(refreshed.Snapshot);
                questObservedInventory = currentAssets.Inventory; questObservedLevel = observation.Player.Level;
                questObservedEnchantFacts = currentEnchants;
                Interlocked.Increment(ref questAutomaticObservationCount);
            }
            await PublishLiveQuestProjectionAsync(connection, ct);
            return;
        }
        var enchants = CaptureQuestEnchantFacts();
        if (pendingQuestObservation is { IsCompleted: true } completed)
        {
            pendingQuestObservation = null;
            if (!completed.IsCompletedSuccessfully)
            {
                questObservationRetryAt = ServerNow() + 1000;
                Log($"automatic quest observation retained for retry: {completed.Exception?.GetBaseException().Message}");
            }
            else
            {
                var result = completed.Result;
                foreach (var changed in result.Changed) questObservationChanged.Add(changed.MissionId);
                var matchesInventory = ReferenceEquals(result.Inventory, snapshot);
                if (progress.DatabasePath.Assets is { } coordinator)
                {
                    AdoptQuestSnapshot(result.Snapshot);
                    await PublishLiveQuestProjectionAsync(connection, ct);
                    matchesInventory = coordinator.TryRead(character.AccountId, character.Id, out var currentAssets)
                        && currentAssets!.LocalSequence == result.AssetSequence && currentAssets.Version == result.AssetVersion;
                }
                if (matchesInventory && result.Level == observation.Player.Level
                    && SameQuestEnchants(result.Enchants, enchants) && !HasPendingAssetPersistence())
                {
                    // A discarded old projection may already have committed a
                    // Ready transition. Publish its latest absolute state too.
                    var current = progress.DatabasePath.Assets is null ? result.Snapshot : CurrentLiveQuestSnapshot()!;
                    var changes = current.Progress.Where(p => questObservationChanged.Contains(p.MissionId)).ToArray();
                    questObservationChanged.Clear();
                    foreach (var changed in changes)
                        if (progress.DatabasePath.Assets is null || questPublishedProgress.GetValueOrDefault(changed.MissionId) != changed)
                            await SendQuestProgressSnapshotAsync(changed, current, connection, ct);
                    await PublishQuestInventoryGoalsAsync(current, connection, ct);
                    questObservedInventory = snapshot; questObservedLevel = result.Level;
                    questObservedEnchantFacts = result.Enchants;
                }
                else questObservedInventory = null;
            }
        }
        if (HasPendingAssetPersistence() || pendingQuestObservation is not null || ServerNow() < questObservationRetryAt) return;
        if (!ReferenceEquals(questObservedInventory, snapshot) || questObservedLevel != observation.Player.Level || questObservedEnchantFacts is null
            || !SameQuestEnchants(questObservedEnchantFacts, enchants))
        {
            var sourceInventory = snapshot;
            CharacterAssetSnapshot? sourceAssets = null;
            progress.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out sourceAssets);
            var level = observation.Player.Level;
            var store = questServices.ReadStore.WithEnchantFacts(enchants);
            Interlocked.Increment(ref questAutomaticObservationCount);
            pendingQuestObservation = CharacterCommandExecution.StartDetached(() => ObserveQuestOutsideOriginAsync());
            async Task<QuestObservationResult> ObserveQuestOutsideOriginAsync()
            {
                // Yield before a fresh entrance; detached background work must
                // not borrow the originating turn synchronously or capture it.
                await Task.Yield();
                return await RunRoleOperationAsync("quest-observation", async () =>
                {
                    var refreshed = store.RefreshActiveWithSnapshot(character.AccountId, character.Id);
                    if (progress.DatabasePath.Assets is { } assets)
                        await assets.ReadAsync(character.AccountId, character.Id);
                    return new QuestObservationResult(sourceInventory, level, enchants,
                        refreshed.Snapshot, refreshed.Changed, sourceAssets?.LocalSequence, sourceAssets?.Version);
                }, CancellationToken.None, storageLane: true);
            }
        }
    }

    private static bool SameQuestEnchants(SceneKnownEnchantState first, SceneKnownEnchantState second) =>
        first.IsComplete == second.IsComplete && first.Stacks.Count == second.Stacks.Count
        && first.Stacks.All(p => second.Stacks.GetValueOrDefault(p.Key) == p.Value);
}
