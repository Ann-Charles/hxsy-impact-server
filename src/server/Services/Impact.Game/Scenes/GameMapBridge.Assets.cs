using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Service.Contracts;
using Impact.Service.Transport;
using Impact.Server.Domain.Quests;
using Impact.Server.Protocol;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private readonly ConcurrentDictionary<(CharacterOwnerIdentity Owner, SceneInstanceIdentity Scene), TaskCompletionSource> naturalOrder = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, InventoryItem>> questItems = new();
    private readonly ConcurrentDictionary<Guid, (long UtcMs, ServerConfigurationSnapshot? Policy)> naturalFacts = new();
    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context, ServiceRpcOperation operation,
        Guid requestId, JsonElement arguments, CancellationToken acceptedLifetime)
    {
        if (context.Source != map.TargetIdentity || context.Target != host.Identity)
            throw new InvalidDataException("Game accepts only its exact original authenticated Map authority.");
        switch (operation)
        {
            case ServiceRpcOperation.GameZoneBusiness:
                return ArchiveJson.ToElement(await AdmitBusiness(ArchiveJson.DeserializeValue<MapGameBusinessRequest>(arguments)));
            case ServiceRpcOperation.GameZoneBusinessResolve:
                return ArchiveJson.ToElement(ResolveBusiness(ArchiveJson.DeserializeValue<MapGameBusinessResolveRequest>(arguments)));
            case ServiceRpcOperation.GameAssetCost:
            {
                var request = ArchiveJson.DeserializeValue<MapAssetCostRequest>(arguments);
                RequireOwnerActor(request.Owner, request.Actor);
                var hash = Hash(request);
                var bytes = costs.ContainsKey(request.OperationId) || recentCosts.ContainsKey(request.OperationId) ? 0
                    : checked(ArchiveJson.Canonicalize(arguments).LongLength * 2
                        + server.MapAssets.EstimateCommonPreparationBytes(request.Owner) + 4096);
                Task<MapAssetCostResult> work;
                lock (ingress)
                {
                    if (costs.TryGetValue(request.OperationId, out var prior))
                    {
                        if (prior.Hash != hash) throw new InvalidDataException("Original Map cost changed its fixed body.");
                        work = prior.Work;
                    }
                    else if (recentCosts.TryGetValue(request.OperationId, out var completed))
                    {
                        if (completed.Hash != hash) throw new InvalidDataException("The completed fixed cost changed its original body.");
                        work = completed.Work;
                    }
                    else
                    {
                        if (request.OwnerCostSequence != costPrefixes.GetValueOrDefault((request.Owner, request.Actor)) + 1)
                            throw new InvalidDataException("Cost is outside its original actor's next fixed source sequence; it cannot execute again.");
                        if (costs.Count + natural.Count >= 1024 || bytes > MaximumRecoveryBytes - recoveryBytes
                            || bytes > 16L * 1024 * 1024 - RetainedForOwner(request.Owner)
                            || costSources.Values.Count(source => source.Owner == request.Owner)
                                + naturalSources.Values.Count(source => source.RewardOwner == request.Owner) >= 32)
                        {
                            work = Task.FromResult(new MapAssetCostResult(request.OperationId, false,
                                "Fixed cost rejected before common admission: bounded recovery capacity is full.", null, null)
                                { RejectedBeforeAdmission = true });
                            var receiptBytes = 2048L;
                            TrimRecentReceipts(receiptBytes);
                            recentCosts[request.OperationId] = (hash, work);
                            recentReceiptOrder.Enqueue((false, request.OperationId, receiptBytes)); recentReceiptBytes += receiptBytes;
                            costPrefixes[(request.Owner, request.Actor)] = request.OwnerCostSequence;
                        }
                        else
                        {
                            costSources[request.OperationId] = request;
                            costBytes.Add(request.OperationId, bytes); recoveryBytes += bytes;
                            costs[request.OperationId] = (hash, work = CostCoreAsync(request));
                        }
                    }
                }
                var result = await work;
                if (!result.Accepted && costs.TryGetValue(request.OperationId, out var rejected))
                    RetainCostReceipt(request.OperationId, rejected);
                return ArchiveJson.ToElement(result);
            }
            case ServiceRpcOperation.GameNaturalEvent:
            {
                var request = ArchiveJson.DeserializeValue<GameMapNaturalEventRequest>(arguments);
                if (request.Event.Scene.Authority != context.Source || request.Event.Sequence <= 0)
                    throw new InvalidDataException("Natural event does not match its actual Map scene incarnation.");
                var hash = Hash(request);
                var bytes = natural.ContainsKey(request.Event.SourceId) || recentNatural.ContainsKey(request.Event.SourceId) ? 0
                    : checked(ArchiveJson.Canonicalize(arguments).LongLength * 2 + 4096
                        + (request.Event.RewardOwner is { } owner ? server.MapAssets.EstimateCommonPreparationBytes(owner) : 0));
                Task<GameMapNaturalEventResult> work;
                lock (ingress)
                {
                    if (natural.TryGetValue(request.Event.SourceId, out var prior))
                    {
                        if (prior.Hash != hash) throw new InvalidDataException("Natural event source changed its fixed death.");
                        work = prior.Work;
                    }
                    else if (recentNatural.TryGetValue(request.Event.SourceId, out var completed))
                    {
                        if (completed.Hash != hash) throw new InvalidDataException("The completed natural source changed its original death.");
                        work = completed.Work;
                    }
                    else
                    {
                        if (request.Event.RewardOwner is { } recipient
                            && request.Event.OwnerSequence <= NaturalPrefixFor(recipient, request.Event.Scene))
                            throw new InvalidDataException("The accepted natural source is outside the retained receipt prefix and cannot execute again.");
                        if (costs.Count + natural.Count >= 1024 || bytes > MaximumRecoveryBytes - recoveryBytes
                            || request.Event.RewardOwner is { } byteOwner
                                && bytes > 16L * 1024 * 1024 - RetainedForOwner(byteOwner)
                            || request.Event.RewardOwner is { } target
                                && costSources.Values.Count(source => source.Owner == target)
                                    + naturalSources.Values.Count(source => source.RewardOwner == target) >= 32)
                            throw new InvalidDataException("Natural source is rejected before preparation by bounded recovery capacity; Map retains it.");
                        naturalSources[request.Event.SourceId] = request.Event;
                        naturalBytes.Add(request.Event.SourceId, bytes); recoveryBytes += bytes;
                        natural[request.Event.SourceId] = (hash, work = NaturalCoreAsync(request.Event));
                    }
                }
                var result = await work;
                if (request.Event.RewardOwner is null && natural.TryGetValue(request.Event.SourceId, out var completedSource))
                    RetainNaturalReceipt(request.Event.SourceId, completedSource);
                return ArchiveJson.ToElement(result);
            }
            case ServiceRpcOperation.CommonRetire:
            {
                var request = ArchiveJson.DeserializeValue<GameMapRetireRequest>(arguments);
                RequireOwnerActor(request.Binding.Owner, request.Binding.Actor);
                if (retiredResults.TryGetValue(request.Binding.Connection, out var retired))
                {
                    if (retired.Binding != request.Binding) throw new InvalidDataException("Retired observation changed its exact route binding.");
                    return ArchiveJson.ToElement(retired.Result);
                }
                return ArchiveJson.ToElement(await RetireRouteAsync(request));
            }
            case ServiceRpcOperation.CommonResolve:
            {
                var request = ArchiveJson.DeserializeValue<MapCommonResolveRequest>(arguments);
                RequireOwnerActor(request.Identity.Owner, request.Identity.Actor);
                var observed = common.Resolve(request.Identity)
                    ?? rejectedRoutes.Values.SelectMany(value => value.Release.Capture.Operations)
                        .FirstOrDefault(value => value.Plan.Identity == request.Identity);
                return ArchiveJson.ToElement(observed);
            }
            case ServiceRpcOperation.CommonResolveRetirement:
            {
                var request = ArchiveJson.DeserializeValue<CommonRetirementIdentity>(arguments);
                RequireOwnerActor(request.Owner, request.Actor);
                var observation = retirements.Resolve(request)
                    ?? retiredResults.Values.FirstOrDefault(value => value.Result.Retirement.Identity == request).Result?.Retirement;
                return ArchiveJson.ToElement(observation);
            }
            default: throw new InvalidDataException("Map cannot call an unrelated Game business entrance.");
        }
    }
    private void RequireOwnerActor(CharacterOwnerIdentity owner, SceneActorIdentity actor)
    {
        owner.Validate(); actor.Validate();
        if (owner.Authority != host.Identity || actor.Scene.Authority != map.TargetIdentity
            || (!routes.Values.Any(route => route.Admission.IsCompletedSuccessfully
                && route.Admission.Result.Binding.Owner == owner && route.Admission.Result.Binding.Actor == actor)
                && !retiredRoutes.Values.Any(route => route.Admission.Binding.Owner == owner && route.Admission.Binding.Actor == actor)
                && !rejectedRoutes.Values.Any(route => route.Release.Capture.Owner == owner
                    && route.Release.Capture.Operations.Any(value => value.Plan.Identity.Actor == actor))))
            throw new InvalidDataException("The original acquired owner and actor route do not match.");
    }
    private async Task<MapAssetCostResult> CostCoreAsync(MapAssetCostRequest request)
    {
        await Task.Yield();
        PlayerRevivePoint? canonicalRevive = null;
        if (request.Kind == MapAssetCostKind.Revive)
        {
            try
            {
                if (!server.MapAssets.TryRead(request.Owner.Key.AccountId, request.Owner.Key.CharacterId, out var source)
                    || source is null || source.OwnerEpoch != request.Owner.Epoch)
                    throw new InvalidDataException("Revival has no original active character qualification snapshot.");
                // Resource reads occur before the role turn/asset metadata
                // gate. The pure preparation later rechecks its exact revision.
                canonicalRevive = server.MapReviveServices?.Points.Resolve(source.Profile,
                    server.ResolveMapClientId(request.Actor.Scene.MapKey),
                    new(request.Actor.Scene.MapKey, request.Actor.Scene.InstanceId))
                    ?? throw new InvalidDataException("Canonical revive qualification is unavailable.");
            }
            catch (IOException error)
            {
                ConfirmCost(request);
                return new(request.OperationId, false, error.Message, null, null) { RejectedBeforeAdmission = true };
            }
        }
        try
        {
            var proof = await ExecuteCommon(request.OperationId, request.Owner, request.Actor, MapCommonKind.AssetCost, request,
                source => PlanCost(source, request, canonicalRevive), (plan, sequence, view) => new(plan, sequence, MapCommonKind.AssetCost,
                    Cost: request, ProposedAssets: view));
            ConfirmCost(request);
            return new(request.OperationId, true, "The original fixed cost and scene action jointly completed.", null, proof);
        }
        catch (GameMapProposalRejectedException error)
        { ConfirmCost(request); return new(request.OperationId, false, error.Message, null, null); }
        catch (GameMapProposalNotAdmittedException error)
        { ConfirmCost(request); return new(request.OperationId, false, "The common operation was rejected before admission: " + error.Message, null, null)
            { RejectedBeforeAdmission = true }; }
    }
    private void ConfirmCost(MapAssetCostRequest request)
    {
        lock (ingress)
        {
            var key = (request.Owner, request.Actor);
            if (request.OwnerCostSequence != costPrefixes.GetValueOrDefault(key) + 1)
                throw new InvalidDataException("A fixed cost completion changed its original actor source sequence.");
            costPrefixes[key] = request.OwnerCostSequence;
        }
    }
    // Called only under ingress: integer metadata accounting, no I/O or role
    // turn is retained in this shared admission gate.
    private long RetainedForOwner(CharacterOwnerIdentity owner)
        => costSources.Where(pair => pair.Value.Owner == owner).Sum(pair => costBytes.GetValueOrDefault(pair.Key))
            + naturalSources.Where(pair => pair.Value.RewardOwner == owner).Sum(pair => naturalBytes.GetValueOrDefault(pair.Key));
    private CharacterAssetMutation<MapAssetView> PlanCost(CharacterAssetMutationContext source, MapAssetCostRequest request,
        PlayerRevivePoint? canonicalRevive)
    {
        var before = source.State;
        if (before.OwnerEpoch != request.Owner.Epoch || request.BeforeAssetRevision < 0
            || before.LocalSequence < request.BeforeAssetRevision
            || request.OperationId == Guid.Empty || request.OwnerCostSequence <= 0 || request.FixedRequestHash.Length != 64
            || request.FixedRequestHash != Hash(request with { FixedRequestHash = string.Empty }))
            throw new InvalidDataException("Map cost asset revision or fixed source is stale.");
        if (request.Kind == MapAssetCostKind.Revive)
        {
            if (request.RevivePoint is not { } point || request.Death is not { } death
                || death.ActorId != request.Actor.ActorId || death.Sequence <= 0 || request.ObservedHp != 0
                || request.ObservedMaxHp == 0 || request.ObservedLevel == 0 || request.CapturedUtcMs <= 0
                || request.ItemTemplateId != 0 || request.Quantity != 0 || request.WeaponInstanceId != 0
                || request.BeforeDurability != 0 || request.GroundIncarnation != Guid.Empty || request.Treasure is not null)
                throw new InvalidDataException("Revival requires the original Map's exact reserved dead actor and safe point.");
            if (canonicalRevive != point) throw new InvalidDataException("The fixed revival point differs from the canonical character/map qualification.");
            var plannedRevive = server.MapAssets.PlanFixedRevive(source, request.ObservedLevel, request.ObservedMaxHp,
                point, request.Actor.Scene.InstanceId, request.CapturedUtcMs);
            var view = AssetResultView(before, plannedRevive.Inventory, plannedRevive.Profile,
                before.LocalSequence + (plannedRevive.Changed ? 1 : 0));
            return new(plannedRevive.Inventory, plannedRevive.Profile, view)
            { Recovery = plannedRevive.Recovery, Quests = plannedRevive.Quests, Location = plannedRevive.Location,
                Changed = plannedRevive.Changed };
        }
        if (request.Kind == MapAssetCostKind.PickUp)
        {
            if (request.Treasure is not { } treasure || request.GroundIncarnation == Guid.Empty
                || treasure.Scene != new SceneInstanceKey(request.Actor.Scene.MapKey, request.Actor.Scene.InstanceId)
                || treasure.Item.TemplateId != request.ItemTemplateId || treasure.Item.Quantity != request.Quantity
                || request.WeaponInstanceId != 0 || request.BeforeDurability != 0)
                throw new InvalidDataException("Pickup requires the real Map's exact ground claim/incarnation and original item.");
            var rewards = server.MapRewards ?? throw new InvalidDataException("Canonical delivery adapter is absent.");
            var picked = rewards.Store.PlanClaimedGroundPickup(source, request.Owner.Key.CharacterId, treasure,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var view = AssetResultView(before, picked.Inventory, picked.Profile,
                before.LocalSequence + (picked.Changed ? 1 : 0))
                with { GroundRemoved = picked.GroundRemoved };
            return new(picked.Inventory, picked.Profile, view)
            { Changed = picked.Changed, GroundRemoved = picked.GroundRemoved, GroundAdded = picked.GroundAdded };
        }
        var projection = server.MapWeapons.ProjectSnapshot(before.Profile, before.Inventory);
        if (projection.Capability is not { } weapon || weapon.Weapon.InstanceId != request.WeaponInstanceId
            || weapon.Weapon.Durability != request.BeforeDurability
            || !weapon.MeetsSkillWeapon(request.SkillWeaponMask, before.Profile.Level))
            throw new InvalidDataException("Map cost does not match the qualified current equipped weapon.");
        CharacterAssetMutation<PlayerWeaponResourceReceipt> planned;
        switch (request.Kind)
        {
            case MapAssetCostKind.CastItem:
            {
                if (request.Quantity != 1 || request.ItemTemplateId == 0) throw new InvalidDataException("Invalid canonical cast item cost.");
                planned = server.MapWeapons.PlanFixedSnapshotSkill(source, projection, null, request.SkillWeaponMask,
                    request.ObservedHp, request.ItemTemplateId);
                break;
            }
            case MapAssetCostKind.WeaponWear:
                if (request.FixedDurabilityRoll is < 0 or >= 100 || request.Quantity != 0 || request.ItemTemplateId != 0)
                    throw new InvalidDataException("Invalid fixed wear proposal.");
                planned = server.MapWeapons.PlanFixedSnapshotWear(source, projection, request.FixedDurabilityRoll, null,
                    request.SkillWeaponMask != 0, request.SkillWeaponMask, request.ObservedHp);
                break;
            default: throw new InvalidDataException("Pickup must use the actual Map ground claim, not an item-only cost.");
        }
        var projectedView = AssetResultView(before, planned.Inventory, planned.Profile,
            before.LocalSequence + (planned.Changed ? 1 : 0));
        return new(planned.Inventory, planned.Profile, projectedView) { Changed = planned.Changed };
    }
    private async Task<GameMapNaturalEventResult> NaturalCoreAsync(MapNaturalDeath value)
    {
        await Task.Yield();
        if (value.RewardOwner is not { } owner)
        {
            ConfirmNatural(value); return new(value.SourceId, value.Sequence, true, null, null)
            { Owner = null, OwnerSequence = value.OwnerSequence };
        }
        var route = routes.Values.SingleOrDefault(entry => entry.Admission.IsCompletedSuccessfully
            && entry.Admission.Result.Binding.Owner == owner && entry.Admission.Result.Binding.Actor.Scene == value.Scene)
            ?? throw new InvalidDataException("Natural reward has no exact retained character route.");
        var binding = route.Admission.Result.Binding;
        if (value.TaskOnly)
        {
            if (value.FixedDrops.Count != 0 || value.Death.KillerLease is not { } taskKiller
                || taskKiller.ActorId != binding.Actor.ActorId || taskKiller.Token != binding.Actor.LeaseToken)
                throw new InvalidDataException("Task-only death requires its exact real killer and no ordinary reward draw.");
        }
        else if (value.Death.RewardOwnerCharacterId is { } tappedOwner)
        {
            if (tappedOwner != owner.Key.CharacterId)
                throw new InvalidDataException("Natural reward changed its original first-hit recipient.");
        }
        else if (value.Death.KillerLease is not { } killer || killer.ActorId != binding.Actor.ActorId
            || killer.Token != binding.Actor.LeaseToken)
            throw new InvalidDataException("Untapped natural reward changed its actual killer fallback incarnation.");
        // First-hit reward ownership and final-hit task ownership are distinct.
        // Map froze the real killer lease; PlanOwnedDeathsMemory separately
        // tests whether this recipient actually owns the task's killer event.
        var rewards = server.MapRewards ?? throw new InvalidDataException("Canonical reward catalog is absent.");
        var ordinaryDeaths = value.TaskOnly ? Array.Empty<MonsterRewardEntry>()
            : [new(value.Death, rewards.Catalog.Get(value.Death.FinalActor.BiologyId)) { PreparedDrops = value.FixedDrops }];
        // The Map death source froze ordinary drops once. Game performs the
        // canonical recipient/delivery algorithm, never another reward roll.
        var fixedDeath = value;
        var facts = naturalFacts.GetOrAdd(value.SourceId, _ => (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), server.MapPolicy));
        var fixedItems = questItems.GetOrAdd(value.SourceId, _ => new());
        await WaitNaturalTurnAsync(value, owner);
        for (var attempt = 0; ; attempt++)
        {
            var operation = attempt == 0 ? value.SourceId : Stage(value.SourceId, "natural-attempt/" + attempt);
            IReadOnlyDictionary<ushort, ushort>? acceptedSkills = null;
            try
            {
                var proof = await ExecuteCommon(operation, owner, binding.Actor, MapCommonKind.NaturalReward,
                    new { Death = fixedDeath, facts.UtcMs, PolicyRevision = facts.Policy?.Revision ?? 0 },
            source =>
            {
                var mutation = rewards.Store.PlanDeferred(source, owner.Key.CharacterId,
                    new(value.Scene.MapKey, value.Scene.InstanceId),
                    ordinaryDeaths, facts.UtcMs, facts.Policy,
                    MonsterRewardDeathReadiness.CommittedMapDeath);
                var quests = server.MapQuestServices?.ReadStore.WithEnchantFacts(value.SourceEnchants);
                CharacterAssetMutation<IReadOnlyList<QuestEventCommit?>> task;
                if (quests is null)
                {
                    if (source.State.Quests.Progress.Count != 0)
                        throw new InvalidDataException("An active character task has no canonical memory task adapter.");
                    task = new(mutation.Inventory, mutation.Profile, Array.Empty<QuestEventCommit?>()) { Changed = false };
                }
                else
                {
                    Func<int> DeathDraw(Guid death)
                    {
                        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{death:N}/{owner.Key.CharacterId}/{value.Scene.MapKey}/{value.Scene.InstanceId}"));
                        var random = new Random(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(hash));
                        return () => random.Next(100);
                    }
                    InventoryItem PrepareItem(Guid death, uint template, Func<InventoryItem> create)
                        => fixedItems.GetOrAdd($"{death:N}/{template}", _ => create());
                    var taskSource = source with { State = source.State with { Inventory = mutation.Inventory, Profile = mutation.Profile } };
                    task = quests.PlanOwnedDeathsMemory(taskSource, owner.Key.AccountId, owner.Key.CharacterId,
                        binding.Actor.ActorId, source.HasDeath(value.Death.Incarnation) ? [] : [value.Death],
                        new(value.Scene.MapKey, value.Scene.InstanceId), facts.UtcMs, DeathDraw, PrepareItem);
                }
                var changed = mutation.Changed || task.Changed;
                var ground = mutation.GroundAdded.Concat(task.GroundAdded).ToArray();
                var registered = businessSkills.GetValueOrDefault(owner)
                    ?? server.MapSkills?.GetLevelAbilities(source.State.Profile).ToDictionary(ability => ability.SkillId,
                        ability => (ushort)ability.RawValue) ?? new Dictionary<ushort, ushort>();
                var progress = GameRewardProgressBusiness.Prepare(binding.Actor.ActorId, source.State.Profile,
                    task.Profile, mutation.Result.Settlements, server.MapSkills, registered);
                acceptedSkills = progress.Skills;
                var view = AssetResultView(source.State, task.Inventory, task.Profile,
                    source.State.LocalSequence + (changed ? 1 : 0)) with
                { GroundAdded = ground,
                    GroundRemoved = mutation.GroundRemoved.Concat(task.GroundRemoved).ToArray(),
                    QuestFrames = QuestFrames(task.Result), RegisteredSkills = progress.Skills };
                view = view with { BusinessFrames = view.BusinessFrames.Concat(progress.Frames).ToArray() };
                return new(task.Inventory, task.Profile, view)
                { Changed = changed, Deaths = mutation.Deaths, GroundAdded = ground,
                    GroundRemoved = view.GroundRemoved, Quests = task.Quests ?? mutation.Quests,
                    Recovery = task.Recovery ?? mutation.Recovery };
            }, (plan, sequence, view) => new(plan, sequence, MapCommonKind.NaturalReward,
                ProposedAssets: view, NaturalDeath: fixedDeath));
                if (acceptedSkills is not null) businessSkills[owner] = acceptedSkills;
                ConfirmNatural(value);
                return new(value.SourceId, value.Sequence, true, proof,
                    null)
                { Owner = owner, OwnerSequence = value.OwnerSequence };
            }
            catch (GameMapProposalRejectedException error) when (error.Retryable)
            {
                // Only actual both-participant Abort permits another proposal
                // attempt. The immutable death/drop/quest draws stay identical.
                await Task.Delay(Math.Min(1000, 100 + attempt * 25));
            }
            catch (GameMapProposalNotAdmittedException)
            {
                // No reservation/decision exists for this proposal, so retry
                // this very attempt after bounded capacity becomes available.
                attempt--; await Task.Delay(250);
            }
        }
    }
    private void ConfirmNatural(MapNaturalDeath value)
    {
        lock (ingress)
        {
            // Scene-wide last observation is diagnostic only. A gap belonging
            // to A does not retain an unbounded set of B's already accepted
            // events; exact retirement authority is the owner prefix below.
            naturalPrefixes[value.Scene] = Math.Max(naturalPrefixes.GetValueOrDefault(value.Scene), value.Sequence);
            if (value.RewardOwner is { } owner)
            {
                var key = (owner, value.Scene);
                if (value.OwnerSequence != naturalOwnerPrefixes.GetValueOrDefault(key) + 1)
                    throw new InvalidDataException("Natural owner acceptance must preserve its exact contiguous event prefix.");
                naturalOwnerPrefixes[key] = value.OwnerSequence;
                if (naturalOrder.TryRemove(key, out var waiting)) waiting.TrySetResult();
            }
        }
    }
    private MapAssetView AssetResultView(CharacterAssetSnapshot before, InventorySnapshot inventory,
        CharacterInitialProfile profile, long sequence)
        => MapAssetProjection.CreateView(profile, inventory, sequence,
            allowance: GameSceneEventBusiness.ProductionAllowance(before.Quests)) with
        {
            // The complete bag stays in Game. Freeze the existing public
            // inventory algorithm's native output once; Map only publishes it.
            BusinessFrames = InventoryStatePublisher.Prepare(before.Inventory, inventory,
                server.MapInventory.GetDefinition).ToArray()
        };
    internal long NaturalPrefixFor(CharacterOwnerIdentity owner, SceneInstanceIdentity scene)
        => naturalOwnerPrefixes.GetValueOrDefault((owner, scene));
    private async Task WaitNaturalTurnAsync(MapNaturalDeath value, CharacterOwnerIdentity owner)
    {
        while (true)
        {
            Task changed;
            lock (ingress)
            {
                var key = (owner, value.Scene); var accepted = naturalOwnerPrefixes.GetValueOrDefault(key);
                if (value.OwnerSequence == accepted + 1) return;
                if (value.OwnerSequence <= accepted || value.OwnerSequence <= 0)
                    throw new InvalidDataException("An older accepted natural event cannot become a new reward proposal.");
                changed = naturalOrder.GetOrAdd(key, _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
            }
            await changed;
        }
    }
    private static byte[][] QuestFrames(IReadOnlyList<QuestEventCommit?> results)
    {
        var snapshot = results.LastOrDefault(result => result?.ClientSnapshot is not null)?.ClientSnapshot;
        if (snapshot is null) return [];
        var completed = checked((ushort)snapshot.Progress.Count(progress => progress.Status == QuestStatus.Completed));
        var changed = results.Where(result => result is not null).SelectMany(result => result!.Progress)
            .GroupBy(progress => progress.MissionId).Select(group => group.Last());
        return changed.Select(progress => QuestPackets.Progress(progress, completed))
            .Concat(snapshot.MonsterGoals.Select(goal => QuestPackets.MonsterGoal(goal.MissionId, goal.MonsterId, goal.Count, completed)))
            .Concat(snapshot.InventoryGoals.Select(goal => QuestPackets.InventoryGoal(goal, completed))).ToArray();
    }
}
