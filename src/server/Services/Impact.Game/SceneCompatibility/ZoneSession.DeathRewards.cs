using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly DeathRewardDispatcher? deathRewardDispatcher;
    private readonly bool ownsDeathRewardDispatcher;
    private DeathRewardWork? pendingDeathReward;
    private Task<DeathRewardResult>? pendingDeathRewardTask;
    private long deathRewardRetryAt;
    private Task<GroundTreasureProjection.Lease>? groundTreasureLoading;
    private sealed record DeferredDeathCompletion(DeathRewardWork Job, Task<DeathRewardResult> Task);
    private DeferredDeathCompletion[] deferredDeathCompletions = [];

    // Automatic persistent consumers must not enter a synchronous asset flush
    // while owning the input gate. Observe again after the common save finishes.
    private bool HasPendingAssetPersistence()
    {
        if (pendingDeathRewardTask is not null || deferredDeathCompletions.Length != 0
            || pendingQuestObservation is { IsCompleted: false }) return true;
        return progress.DatabasePath.Assets?.HasPendingPersistence(character.AccountId, character.Id) == true;
    }

    // Strict/direct-SQL asset mutations wait outside both locks. Pure reads and
    // common memory proposals use EnterRequestOperationAsync instead.
    // Recheck after taking the session
    // gate: a tick may have admitted another batch while the caller was waiting.
    private async Task EnterAssetOperationAsync(CancellationToken ct)
    {
        while (true)
        {
            if (progress.DatabasePath.Assets?.Commands is { } commands
                && commands.CurrentExecution is { Mode: CommandExecutionMode.LegacyCoroutine } current
                && current.Owner.CharacterId == character.Id)
            {
                var prerequisites = new Task?[] { Volatile.Read(ref pendingQuestObservation), Volatile.Read(ref pendingDeathRewardTask) }
                    .Concat(Volatile.Read(ref deferredDeathCompletions).Select(c => (Task?)c.Task))
                    .Where(task => task is { IsCompleted: false }).Cast<Task>().ToArray();
                if (prerequisites.Length != 0)
                {
                    if (commands.CurrentAcceptance is { Accepted: true })
                        throw new InvalidOperationException("An accepted operation cannot wait or replay through its successor role queue.");
                    throw new RoleDependencyPendingException(prerequisites);
                }
            }
            var questObservation = Volatile.Read(ref pendingQuestObservation);
            if (questObservation is not null)
                try { await questObservation.WaitAsync(ct); }
                catch when (!ct.IsCancellationRequested) { /* Automatic observation retries without granting rewards. */ }
            foreach (var completion in Volatile.Read(ref deferredDeathCompletions))
                try { await completion.Task.WaitAsync(ct); }
                catch when (!ct.IsCancellationRequested) { /* Retained memory work is retried under the session gate. */ }
            var task = Volatile.Read(ref pendingDeathRewardTask);
            if (task is not null)
            {
                try { await task.WaitAsync(ct); }
                catch when (!ct.IsCancellationRequested) { /* The retained intent is retried below. */ }
            }
            // Strict paths wait for this character's bounded memory admissions
            // first, then drain the resulting common asset watermark.
            if (progress.DatabasePath.Assets is { } assets) await assets.FlushAsync(character.Id, ct);
            await operationGate.WaitAsync(ct);
            if ((pendingDeathRewardTask is null || pendingDeathRewardTask.IsCompletedSuccessfully)
                && deferredDeathCompletions.All(c => c.Task.IsCompletedSuccessfully)
                && (pendingQuestObservation is null || pendingQuestObservation.IsCompleted)
                && progress.DatabasePath.Assets?.HasPendingPersistence(character.AccountId, character.Id) != true) return;
            try
            {
                deferredDeathCompletions = deferredDeathCompletions.Select(c => c.Task.IsFaulted
                    ? c with { Task = deathRewardDispatcher!.Submit(c.Job) } : c).ToArray();
                if (pendingDeathRewardTask?.IsCompleted == true && pendingDeathReward is not null)
                    pendingDeathRewardTask = deathRewardDispatcher!.Submit(pendingDeathReward);
            }
            finally { operationGate.Release(); }
            // A permanent failure cannot permit an asset write over unsynced state.
            if (task is not null && task.IsFaulted)
                await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
        }
    }

    private static bool IsCombatInput(ushort message) => message is
        MovementRequests.MoveMessage or CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage
        or CombatRequests.CenteredSkillMessage or CombatRequests.ReleasePreparationMessage or CombatRequests.StopKeepingMessage
        or SummonFormRequests.Message or TargetSelectionRequests.SelectionMessage
        or JumpRequests.RelativeHeightMessage or JumpRequests.ActionMessage or PlayerActionRequests.ActionMessage;

    private async Task AdvanceDeathRewardsAsync(IGameConnection connection, CancellationToken ct, bool admitNew)
    {
        if (deathRewardDispatcher is null || !migrationSent || closing || !sharedScene.TrySnapshot(sceneLease, out var observation)) return;
        // Recovery/input can see a death before the scene broadcaster runs.
        // Stage both consumers together instead of starting a quest-only fallback
        // that pauses the memory owner before ordinary reward admission.
        deathRewardDispatcher.StageSceneDeaths(sharedScene.Key, observation.Scene,
            sceneDefinition.Policy.BiologyDeathDelayMilliseconds);
        foreach (var completion in deferredDeathCompletions.Where(c => c.Task.IsCompleted).ToArray())
        {
            if (completion.Task.IsCompletedSuccessfully)
            {
                deferredDeathCompletions = deferredDeathCompletions.Where(c => c != completion).ToArray();
                deathRewardDispatcher.ForgetPreview(completion.Job.Id);
                if (!completion.Task.Result.MemoryAccepted)
                    await ApplyDeathRewardResultAsync(completion.Job, completion.Task.Result with { Monsters = null }, connection, ct);
            }
            else if (ServerNow() >= deathRewardRetryAt)
            {
                deathRewardRetryAt = ServerNow() + 1000;
                var retry = completion with { Task = deathRewardDispatcher.Submit(completion.Job) };
                deferredDeathCompletions = deferredDeathCompletions.Select(c => c == completion ? retry : c).ToArray();
            }
        }
        if (pendingDeathReward is { } memoryJob && pendingDeathRewardTask is { } saveTask
            && deathRewardDispatcher.TryTakePreview(memoryJob.Id, out var preview))
        {
            deferredDeathCompletions = [.. deferredDeathCompletions, new(memoryJob, saveTask)];
            // Memory assets and growth are authoritative now. Keep the durable
            // completion separately; PG waiting cannot delay the next death.
            await ApplyDeathRewardResultAsync(memoryJob, preview!, connection, ct);
        }
        if (pendingDeathRewardTask is { IsCompleted: true } task)
        {
            if (task.IsCompletedSuccessfully)
            {
                var result = task.Result;
                var job = pendingDeathReward!;
                // Apply and mark before transport; failed sends never regrant assets.
                await ApplyDeathRewardResultAsync(job, result, connection, ct);
            }
            else if (ServerNow() >= deathRewardRetryAt)
            {
                Log($"death reward retained for retry: operation={pendingDeathReward!.Id:N}, reason={task.Exception?.GetBaseException().Message}");
                deathRewardRetryAt = ServerNow() + 1000;
                pendingDeathRewardTask = deathRewardDispatcher.Submit(pendingDeathReward);
            }
        }
        if (pendingDeathRewardTask is not null || !admitNew) return;
        if (ServerNow() < deathRewardRetryAt) return;
        try { ScheduleDeathRewardBatch(); }
        catch (Exception error) when (error is IOException or CharacterAssetUnavailableException)
        {
            deathRewardRetryAt = ServerNow() + 1000;
            Log($"death reward admission deferred; original rolls retained: {error.Message}");
        }
    }

    private void ScheduleDeathRewardBatch(bool retiring = false)
    {
        if (deathRewardDispatcher is null || !migrationSent) return;
        if (pendingDeathReward is not null)
        {
            pendingDeathRewardTask = deathRewardDispatcher.Submit(pendingDeathReward);
            return;
        }
        pendingDeathReward = deathRewardDispatcher.ComposeStaged(character.Id, sharedScene.Key,
            CaptureQuestEnchantFacts(), retiring);
        if (pendingDeathReward is not null)
        {
            pendingDeathRewardTask = deathRewardDispatcher.Submit(pendingDeathReward);
            return;
        }
        if (deathRewardDispatcher.HasStaged(character.Id, sharedScene.Key)) return;
        var bound = monsterRewards?.Store.RuntimePolicy.DeathSettlementBatchSize
            ?? questServices!.ReadStore.RuntimePolicy.DeathSettlementBatchSize;
        var quests = questServices is null ? [] : sharedScene.ReadBiologyDeaths(questDeathSequence)
            .Where(d => d.KillerLease == sceneLease).Take(bound).ToArray();
        var entries = new List<MonsterRewardEntry>();
        if (monsterRewards is not null)
            foreach (var original in retiring ? sharedScene.ReadBiologyDeaths(0) : sharedScene.ReadBiologyDeathNotifications())
            {
                // Logout drains known terminal deaths even before the corpse's
                // UI notification deadline. Offline settlement sends no corpse UI.
                var death = retiring ? original with { NotificationReadyAt = original.NotificationReadyAt ?? original.DiedAt } : original;
                if (death.IsToolRemoval || death.RewardOwnerCharacterId != character.Id
                    || settledMonsterDeaths.Contains(death.Incarnation)) continue;
                if (monsterRewardRetryAt.GetValueOrDefault(death.Incarnation) > ServerNow()) continue;
                try
                {
                    if (!monsterRewards.Catalog.IsOrdinarySource(death.FinalActor.BiologyId))
                    { settledMonsterDeaths.Add(death.Incarnation); continue; }
                    entries.Add(new(death, monsterRewards.Catalog.Get(death.FinalActor.BiologyId)));
                    if (entries.Count == bound) break;
                }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                {
                    Log($"monster reward definition pending: biology={death.FinalActor.BiologyId}, reason={error.Message}");
                    monsterRewardRetryAt[death.Incarnation] = ServerNow() + 1000;
                }
            }
        if (entries.Count == 0 && quests.Length == 0) return;
        pendingDeathReward = deathRewardDispatcher.Prepare(character.AccountId, character.Id, sceneLease.ActorId,
            sharedScene.Key, entries, quests) with { Enchants = CaptureQuestEnchantFacts(), PlayerLease = sceneLease };
        pendingDeathRewardTask = deathRewardDispatcher.Submit(pendingDeathReward);
        var retained = sharedScene.ReadBiologyDeaths(0).Select(d => d.Incarnation).ToHashSet();
        settledMonsterDeaths.IntersectWith(retained);
        foreach (var key in monsterRewardRetryAt.Keys.Where(id => !retained.Contains(id)).ToArray()) monsterRewardRetryAt.Remove(key);
    }

    private async Task DrainDeathRewardsAsync()
    {
        foreach (var completion in deferredDeathCompletions)
        {
            try
            {
                var result = await completion.Task;
                await operationGate.WaitAsync();
                try
                {
                    deathRewardDispatcher!.ForgetPreview(completion.Job.Id);
                    ApplyCommittedDeathRewardState(completion.Job, result with { Monsters = null });
                }
                finally { operationGate.Release(); }
            }
            catch (Exception error) { Log($"deferred death result retained on disconnect: {error.Message}"); }
        }
        deferredDeathCompletions = [];
        while (true)
        {
            Task<DeathRewardResult>? task;
            await operationGate.WaitAsync();
            try
            {
                if (pendingDeathRewardTask is null) ScheduleDeathRewardBatch(retiring: true);
                task = pendingDeathRewardTask;
            }
            catch (Exception error)
            { Log($"death reward exit admission failed: {error.Message}"); return; }
            finally { operationGate.Release(); }
            if (task is null) return;
            DeathRewardResult result;
            try { result = await task; }
            catch (Exception error)
            { Log($"death reward retained on disconnect: {error.Message}"); return; }
            await operationGate.WaitAsync();
            try { ApplyCommittedDeathRewardState(pendingDeathReward!, result); }
            finally { operationGate.Release(); }
        }
    }

    private async Task ApplyDeathRewardResultAsync(DeathRewardWork job, DeathRewardResult result,
        IGameConnection connection, CancellationToken ct)
    {
        var beforeInventory = snapshot;
        var beforeProfile = profile;
        ApplyCommittedDeathRewardState(job, result);
        var receipt = result.Monsters;
        var currentAbilities = skillCatalog?.GetLevelAbilities(profile, registeredSkills) ?? [];
        var newAbilities = currentAbilities.Where(a => !registeredSkills.TryGetValue(a.SkillId, out var value) || value == 0).ToArray();
        var updatedAbilities = currentAbilities.Where(a => registeredSkills.TryGetValue(a.SkillId, out var value) && value != 0 && value != a.RawValue).ToArray();
        if (newAbilities.Length != 0 || updatedAbilities.Length != 0)
        {
            var skills = registeredSkills.ToDictionary(e => e.Key, e => e.Value);
            foreach (var ability in newAbilities.Concat(updatedAbilities)) skills[ability.SkillId] = ability.RawValue;
            registeredSkills = skills;
        }
        async Task Publish(CancellationToken token)
        {
            await InventoryStatePublisher.PublishAsync(connection, beforeInventory, snapshot, inventory.GetDefinition, token);
            var grants = receipt?.Settlements.Where(s => s.Receipt.Experience is not null).ToArray() ?? [];
            for (var i = 0; i < grants.Length; i++)
            {
                var xp = grants[i].Receipt.Experience!;
                var after = i == grants.Length - 1 ? profile : xp.Profile with { CurrentHp = Math.Min(profile.CurrentHp, xp.Profile.MaxHp) };
                await PlayerProgressPublisher.PublishRewardAsync(connection, sceneLease.ActorId, sceneLease.ActorId,
                    xp, after, token, i == grants.Length - 1 ? newAbilities : null,
                    i == grants.Length - 1 ? updatedAbilities : null,
                    i == grants.Length - 1 && profile.AttributeBuildPlan is not null ? sharedScene.ReadPlayerAttributes(sceneLease) : null);
            }
            if (receipt is not null && grants.Length == 0 && profile.Level != beforeProfile.Level)
                await PlayerProgressPublisher.PublishAsync(connection, sceneLease.ActorId, sceneLease.ActorId,
                    beforeProfile, profile, token, abilities: newAbilities, updatedAbilities: updatedAbilities);
            // Ordinary level registration must finish before specialization rebinds.
            if (weaponExpert is not null && beforeProfile.WeaponExpert != profile.WeaponExpert)
            {
                var side = profile.WeaponExpert.SelectedBranch;
                if (side >= 0 && profile.WeaponExpert.Weapons.TryGetValue(profile.ClassMask, out var routes))
                {
                    if (profile.Level != beforeProfile.Level || profile.WeaponExpert.Budget(profile.ClassMask)
                        != beforeProfile.WeaponExpert.Budget(beforeProfile.ClassMask))
                        await SynchronizeWeaponExpertSkillsAsync(connection, token);
                    await connection.SendAsync(WeaponExpertPackets.LevelExperience(side, routes[side]), token);
                    await connection.SendAsync(WeaponExpertPackets.Budget(sceneLease.ActorId, profile.WeaponExpert.Budget(profile.ClassMask)), token);
                }
                else await SendWeaponExpertAsync(connection, token);
            }
            if (grants.Length != 0) await PublishPassiveAttributeSnapshotAsync(connection, token);
        }
        if (scene is not null && profile.Level != beforeProfile.Level)
            await scene.PublishLevelUpAsync(profile.CurrentHp, Publish, ct);
        else await Publish(ct);
        if (result.QuestSnapshot is { } questSnapshot)
        {
            var current = AdoptQuestSnapshot(questSnapshot);
            foreach (var changed in result.ChangedProgress)
                if (current.Progress.FirstOrDefault(p => p.MissionId == changed.MissionId) is { } latest)
                    await SendQuestProgressSnapshotAsync(latest, current, connection, ct);
            if (progress.DatabasePath.Assets is not null)
            {
                await PublishLiveQuestProjectionAsync(connection, ct);
                questObservedInventory = null;
                return;
            }
            var done = checked((ushort)questSnapshot.Progress.Count(p => p.Status == Domain.Quests.QuestStatus.Completed));
            var keys = questSnapshot.InventoryGoals.Select(g => (g.MissionId, g.Kind, g.TargetId)).ToHashSet();
            foreach (var key in questInventoryCounts.Keys.Where(k => !keys.Contains(k)).ToArray()) questInventoryCounts.Remove(key);
            foreach (var goal in questSnapshot.InventoryGoals)
            {
                var key = (goal.MissionId, goal.Kind, goal.TargetId);
                if (questInventoryCounts.TryGetValue(key, out var count) && count == goal.Count) continue;
                await connection.SendAsync(QuestPackets.InventoryGoal(goal, done), ct);
                questInventoryCounts[key] = goal.Count;
            }
            // A committed task snapshot may precede newer ordinary memory assets.
            // Do not mark those assets observed; the idle tick must reconcile them.
            questObservedInventory = HasPendingAssetPersistence() ? null : snapshot;
            questObservedLevel = profile.Level; questObservedEnchantFacts = job.Enchants;
        }
    }

    private void ApplyCommittedDeathRewardState(DeathRewardWork job, DeathRewardResult result)
    {
        CharacterAssetSnapshot? latestAssets = null;
        var hasNewerAssets = progress.DatabasePath.Assets?.TryRead(character.AccountId, character.Id, out latestAssets) == true;
        snapshot = hasNewerAssets ? latestAssets!.Inventory : result.Inventory;
        var receipt = result.Monsters;
        if (receipt is not null)
        {
            var growthProfile = hasNewerAssets && latestAssets!.LocalSequence > receipt.AssetSequence
                ? latestAssets.Profile : receipt.Profile;
            if (!sharedScene.TryApplyCommittedGrowth(sceneLease, percent => weaponResources is null
                ? growthProfile : weaponResources.ProjectSnapshot(growthProfile, snapshot, FuryPercentages(percent)).Profile,
                out var applied, out _)) throw new InvalidDataException("Growth publication lost its scene lease.");
            profile = applied!;
            if (hasNewerAssets) profile = profile with { ExtendedProperties = latestAssets!.Profile.ExtendedProperties,
                GuildMemberCurrency = latestAssets.Profile.GuildMemberCurrency };
            SynchronizeAdventureRoadAttributes();
            foreach (var entry in receipt.Settlements.Select(s => s.Entry))
            { settledMonsterDeaths.Add(entry.Death.Incarnation); monsterRewardRetryAt.Remove(entry.Death.Incarnation); }
            Log($"monster reward batch: count={receipt.Settlements.Count}, database_commands={receipt.DatabaseCommands}, persistence_ms={receipt.PersistenceMilliseconds:F3}");
        }
        if (job.QuestDeaths.Length != 0) questDeathSequence = Math.Max(questDeathSequence, job.QuestDeaths[^1].Death.Sequence);
        if (pendingDeathReward?.Id == job.Id) { pendingDeathReward = null; pendingDeathRewardTask = null; }
    }
}
