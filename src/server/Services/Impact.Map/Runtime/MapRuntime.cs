using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map.Runtime;

// Map owns all live scene objects. The only supplied external business port
// accepts frozen values, never a transaction, Store, callback or live actor.
public sealed partial class MapRuntime : IAsyncDisposable
{
    private readonly ServiceInstanceIdentity identity;
    private readonly ServiceInstanceIdentity game;
    private readonly LocalSceneRegistry worlds;
    private readonly string clientHash, resourceHash;
    private readonly IMapGameAssets assets;
    private readonly Action<string> log;
    private readonly ConcurrentDictionary<Guid, ActorEntry> preparations = new();
    private readonly ConcurrentDictionary<SceneActorIdentity, ActorEntry> actors = new();
    private readonly ConcurrentDictionary<CharacterKey, Guid> admittedOwners = new();
    private readonly ConcurrentDictionary<ZoneSceneDefinition, SceneEntry> scenes = new(ReferenceEqualityComparer.Instance);
    private readonly PlayerTeamMemberships teams = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly SceneTickScheduler<SceneEntry> ticks;
    private long nextEpoch;
    private int closed;
    private readonly int maximumActors;
    public int MaximumActors => maximumActors;
    private readonly object admissionGate = new();
    private readonly ConcurrentDictionary<CharacterKey, long> retiredOwnerEpochs = new();
    private MapGameplayCatalogs? gameplay;
    private Func<ServerRuntimePolicy> operatingPolicy = () => new ServerRuntimePolicy();
    public void ConfigureOperatingPolicy(Func<ServerRuntimePolicy> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        read().Validate(); operatingPolicy = read;
    }

    public void ConfigureGameplay(MapGameplayCatalogs catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (catalog.Resources.GameSha256 != clientHash || catalog.Resources.PackageIndexSha256 != resourceHash
            || Interlocked.CompareExchange(ref gameplay, catalog, null) is not null)
            throw new InvalidDataException("Map gameplay catalogs differ or have already been installed.");
    }

    private sealed class SceneEntry(ZoneSceneDefinition definition, SceneInstanceIdentity identity,
        IReadOnlyDictionary<uint, MonsterRewardDefinition> rewardDefinitions,
        IReadOnlyDictionary<uint, string> rewardGaps)
    {
        internal ZoneSceneDefinition Definition { get; } = definition;
        internal SceneInstanceIdentity Identity { get; } = identity;
        internal string? Fault;
        internal MapNaturalEventSource Events { get; } = new(identity, rewardDefinitions, rewardGaps);
    }
    private sealed class ActorEntry(Guid operation, MapActorSeed seed, MapActorAdmission admission, SceneEntry scene)
    {
        internal Guid Operation { get; } = operation;
        internal MapActorSeed Seed { get; } = seed;
        internal MapActorAdmission Admission { get; } = admission;
        internal SceneEntry Scene { get; } = scene;
        internal SemaphoreSlim Commands { get; } = new(1, 1);
        internal ScenePlayerLease Lease => new(Admission.Actor.ActorId, Admission.Actor.LeaseToken);
        internal volatile bool Active;
        internal volatile bool Applied;
        internal volatile bool Retiring;
        internal ZoneSceneRuntime? View;
        internal MapActorRetirement? Retirement;
        internal IGameConnection? Output;
        internal CommonCompletionProof? Completion;
        internal CancellationTokenSource? MaintenanceStop;
        internal Task? Maintenance;
        internal uint GatherActionId;
        internal bool QuestTransportUnlocked = seed.QuestTransportUnlocked;
        internal long CostSequence;
        internal long BusinessSequence;
        internal SemaphoreSlim BusinessTurn { get; } = new(1, 1);
        internal MapRouteBinding? BusinessBinding;
        internal Func<MapGameBusinessRequest, Task<MapGameBusinessResult>>? SubmitBusiness;
        internal Action<MapGameTransferIntent>? OnTransfer;
        internal MapGameTransferIntent? Transfer;
        internal Impact.Server.Persistence.ItemRecoveryState Recovery = seed.Recovery;
        internal Task? RecoveryWork;
        internal MapGameItemCast? ItemCast;
        internal PendingRecallCast? RecallCast;
        internal Dictionary<ushort, long> RecallCooldowns { get; } = [];
        internal BuffStatePublisher Buffs { get; } = new();
        internal uint JumpCastId;
        internal LocalJumpState Jumps = new();
        internal MapAssetView AssetView { get; set; } = new(seed.Profile, seed.EquipmentView,
            seed.AttributeSources, seed.EquipmentEvents, seed.AssetRevision)
            { SceneEventProductionAllowance = seed.SceneEventProductionAllowance, RegisteredSkills = seed.RegisteredSkills };
        internal MapAssetView? AdmissionView;
        internal SceneMapPlayerEffectPlan? EntryEffectPlan;
        internal SceneMapActionReservation? EntryEffectReservation;
        internal SceneMapPreparedEffects? EntryEffectCut;
        internal bool AdmissionPlayerPrepared, EntryEffectsInstalled, EntryEffectsReleased;
        internal long ProjectionRevision;
        internal readonly object CombatProjectionGate = new();
        internal readonly List<(MapAssetView View, float Fury, PlayerWeaponResourceReceipt Receipt)> CombatProjections = [];
        internal readonly ConcurrentDictionary<Guid, Task<MapAssetCostResult>> Costs = new();
        internal bool PreparationSent, Ready;
        internal readonly Queue<DeferredNativeBusiness> DeferredNativeBusiness = new();
        internal long DeferredNativeBusinessBytes;
        internal long? FrozenNaturalPrefix;
        internal int NextInitialization;
        internal readonly HashSet<uint> VisibleGround = [];
    }

    public MapRuntime(ServiceInstanceIdentity identity, ServiceInstanceIdentity game,
        LocalSceneRegistry worlds, string clientHash, string resourceHash, IMapGameAssets assets,
        Action<string>? log = null, int maximumActors = 512)
    {
        identity.RequireKind(ServiceKind.Map); game.RequireKind(ServiceKind.Game);
        if (maximumActors is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumActors));
        this.identity = identity; this.game = game; this.worlds = worlds;
        this.clientHash = clientHash; this.resourceHash = resourceHash;
        this.assets = assets; this.log = log ?? (_ => { }); this.maximumActors = maximumActors;
        worlds.BindTeamMemberships(teams);
        ticks = new(scene => scene.Definition.World.NextKeepingSkillTickInterval(
                scene.Definition.RuntimePolicy.AutomaticCombatTickMilliseconds), Dispatch,
            (scene, error) => { scene.Fault = error.Message; this.log($"Map scene worker stopped: {scene.Identity}: {error}"); }, lifetime.Token);
    }

    public int ActiveActorCount => actors.Values.Count(actor => actor.Active);
    public ServiceInstanceIdentity Identity => identity;
    public IReadOnlyList<SceneInstanceIdentity> NaturalScenes => scenes.Values.Select(scene => scene.Identity).ToArray();
    public MapActorSeed GetActorSeed(SceneActorIdentity identity) => RequireActor(identity).Seed;
    public MapActorAdmission GetActorAdmission(SceneActorIdentity identity) => RequireActor(identity).Admission;
    public bool HasCompletedTransfer(SceneActorIdentity identity) => RequireActor(identity).Transfer is not null;
    public IReadOnlyList<MapActorAdmission> CurrentAdmissions => actors.Values.Select(actor => actor.Admission).ToArray();
    public int PendingActorCount => preparations.Values.Count(actor => actor.Retirement is null && !actor.Active);
    public int UnresolvedCostCount => actors.Values.Sum(actor => actor.Costs.Values.Count(task => !task.IsCompletedSuccessfully))
        + actions.Values.Count(action => action.Business is not null && !action.Released && !action.Aborted);
    public IReadOnlyList<string> SceneFaults => scenes.Values.Where(scene => scene.Fault is not null)
        .Select(scene => $"{scene.Identity}: {scene.Fault}").ToArray();

    public MapActorAdmission PrepareActor(Guid operation, MapActorSeed seed)
    {
        if (operation == Guid.Empty) throw new InvalidDataException("Map admission requires its original operation.");
        seed.Owner.Validate(); seed.Connection.Validate();
        if (seed.Owner.Authority != game || seed.ActorId is 0 or > int.MaxValue || seed.AssetRevision < 0
            || seed.Profile.MaxHp == 0 || seed.CurrentHp > seed.Profile.MaxHp || !LocalSceneRegistry.ValidPosition(seed.Position)
            || seed.ClientSha256 != clientHash || seed.ResourceIndexSha256 != resourceHash
            || seed.DurabilityDecrementPercent is < 0 or > 100)
            throw new InvalidDataException("Map actor seed has an invalid owner, catalog, revision or live value.");
        if (retiredOwnerEpochs.GetValueOrDefault(seed.Owner.Key) >= seed.Owner.Epoch)
            throw new InvalidDataException("Map actor admission belongs to an explicitly retired old owner epoch.");
        // Nonempty effect baselines require their full timed runtime, not a
        // guessed stack-only resurrection. The full seed producer must qualify it.
        if (!seed.Enchants.IsComplete || seed.Enchants.Stacks.Any(pair => !seed.PersistentSceneBuffs.Any(buff =>
            buff.EffectId == pair.Key && buff.Stack == pair.Value)
            && !seed.PersistentItemBuffs.Any(buff => buff.HpRecoveryOnly && buff.EffectId == pair.Key)))
            throw new InvalidDataException("Map entry requires complete timed effect restoration, not a stack-only seed.");
        foreach (var buff in seed.PersistentSceneBuffs)
            if (gameplay?.TargetSkills.Effects.Programs.Get(buff.EffectId).Program is not { Gaps.Count: 0 })
                throw new InvalidDataException($"Map effect restore is unqualified: effect={buff.EffectId}.");
        var frozen = ArchiveJson.Canonicalize(ArchiveJson.ToElement(seed));
        var hash = Convert.ToHexString(SHA256.HashData(frozen)).ToLowerInvariant();
        var baseline = FreezeView(new(seed.Profile, seed.EquipmentView,
            seed.AttributeSources, seed.EquipmentEvents, seed.AssetRevision)
            { RegisteredSkills = seed.RegisteredSkills, SceneEventProductionAllowance = seed.SceneEventProductionAllowance });
        seed = seed with { Profile = baseline.Profile, EquipmentView = baseline.EquipmentView,
            AttributeSources = baseline.AttributeSources, EquipmentEvents = baseline.EquipmentEvents,
            RegisteredSkills = baseline.RegisteredSkills!,
            InitializationFrames = seed.InitializationFrames.ToDictionary(pair => pair.Key, pair => pair.Value.Select(frame => frame.ToArray()).ToArray()),
            ReadyFrames = seed.ReadyFrames.Select(frame => frame.ToArray()).ToArray(),
            PersistentItemBuffs = Array.AsReadOnly(seed.PersistentItemBuffs.ToArray()),
            PersistentSceneBuffs = Array.AsReadOnly(seed.PersistentSceneBuffs.ToArray()), SceneEvents = Array.AsReadOnly(seed.SceneEvents.ToArray()) };
        worlds.BindQuestRunSource(seed.MapClientId, seed.SceneInstanceId, seed.Owner.Key.CharacterId, seed.PendingTransfer?.Identity);
        var world = worlds.Get(seed.MapClientId, seed.SceneInstanceId);
        SceneMapPlayerEffectPlan? entryEffects = null;
        if (world.Map?.PlayerEffects is { } source)
        {
            if (source.MapClientId != seed.MapClientId)
                throw new InvalidDataException("Map entry effect source belongs to another canonical map.");
            if (gameplay is null) throw new InvalidDataException("Map entry effects require the common canonical effect catalog.");
            entryEffects = ClientMapPlayerEffectCatalog.Qualify(source, gameplay.TargetSkills.Effects.Programs.Get);
        }
        // Catalog qualification belongs to one scene construction. An actor
        // reusing that scene must not rescan every placement/reward definition.
        // Qualification is outside the construction and actor admission gates;
        // simultaneous first entrants may inspect the immutable catalogs, but
        // only one actual scene installs its natural source and authority.
        if (!scenes.TryGetValue(world.Definition, out var scene))
        {
            var rewardDefinitions = new Dictionary<uint, MonsterRewardDefinition>();
            var rewardGaps = new Dictionary<uint, string>();
            var gatherables = world.Map?.Biology.Select(placement => placement.Definition)
                .DistinctBy(value => value.ClientId).Where(LocalSceneInteraction.IsGatherable).ToArray() ?? [];
            if (world.Map is { } map && gameplay is { } catalogs)
                foreach (var biology in map.Biology.Select(placement => placement.Definition).DistinctBy(value => value.ClientId)
                    .Where(biology => LocalSceneInteraction.FromDefinition(biology).Type == 5))
                    if (catalogs.Rewards.TryGet(biology.ClientId, out var reward, out var reason))
                        rewardDefinitions.Add(biology.ClientId, reward);
                    else rewardGaps.Add(biology.ClientId, reason!);
            var gatherRewards = gatherables.ToDictionary(g => g.ClientId, g =>
            {
                gameplay!.Rewards.TryGet(g.ClientId, out var reward, out var reason);
                return (Reward: reward, Reason: reason);
            });
            lock (world.Definition) scene = scenes.GetOrAdd(world.Definition, definition =>
            {
                var entry = new SceneEntry(definition, new(definition.World.Key.MapId, definition.World.Key.InstanceId,
                    Interlocked.Increment(ref nextEpoch), identity), rewardDefinitions, rewardGaps);
                foreach (var gatherable in gatherables) entry.Events.RegisterGatherableDefinition(gatherable,
                    gatherRewards[gatherable.ClientId].Reward, gatherRewards[gatherable.ClientId].Reason);
                definition.World.UseScheduledSnapshots();
                definition.World.SetDeathRewardAdmission(entry.Events);
                definition.World.EnableMapSceneEventProduction();
                return entry;
            });
        }
        if (scene.Fault is not null) throw new InvalidDataException($"Map scene requires recovery: {scene.Identity}: {scene.Fault}");
        lock (admissionGate)
        {
            // A concurrent negative reservation may have fenced this epoch
            // after the qualification above but before this final admission.
            if (retiredOwnerEpochs.GetValueOrDefault(seed.Owner.Key) >= seed.Owner.Epoch)
                throw new InvalidDataException("Map reservation owner was retired before actor allocation.");
            if (preparations.TryGetValue(operation, out var prior))
            {
                if (prior.Admission.FixedSeedHash != hash) throw new InvalidDataException("Map admission replay changed its fixed seed.");
                return prior.Admission;
            }
            if (Volatile.Read(ref closed) != 0 || preparations.Count >= maximumActors
                || actors.Values.Any(value => value.Scene == scene && value.Seed.ActorId == seed.ActorId)
                || !admittedOwners.TryAdd(seed.Owner.Key, operation))
                throw new IOException("Map actor admission is closed, full or already owns this character.");
            var admission = new MapActorAdmission(new(scene.Identity, seed.ActorId, Guid.NewGuid(), Guid.NewGuid()),
                seed.Owner, seed.AssetRevision, hash);
            var entry = new ActorEntry(operation, seed, admission, scene) { EntryEffectPlan = entryEffects };
            if (!preparations.TryAdd(operation, entry)) throw new InvalidOperationException("Map admission identity collision.");
            actors[admission.Actor] = entry;
            scene.Events.BindOwner(admission.Actor, seed.Owner);
            return admission;
        }
    }

    // Applied installs only the original compiled value. An entry-effect actor
    // stays initializing/unpublished until the exact common completion releases it.
    public void ApplyPreparedActor(MapActorAdmission admission)
    {
        var actor = RequireActor(admission.Actor);
        if (actor.Admission != admission || actor.Retiring) throw new InvalidDataException("Map prepared actor differs or is retiring.");
        if (actor.AdmissionView is null) throw new InvalidDataException("Map admission lacks its qualified final asset view.");
        InstallEntryPlayerEffects(actor);
        actor.AssetView = actor.AdmissionView;
        actor.Applied = true;
    }
    public void PrepareAdmissionResult(MapActorAdmission admission, MapAssetView view)
    {
        ValidatePreparedActor(admission);
        var actor = RequireActor(admission.Actor);
        view = FreezeView(view);
        if (view.AssetRevision < admission.AssetRevision || view.GroundAdded.Count != 0 || view.GroundRemoved.Count != 0
            || ValueHash(view with { AssetRevision = admission.AssetRevision, SceneChange = null }) != ValueHash(actor.AssetView)
            || ValueHash(view.SceneChange) != ValueHash(new MapGameSceneChange
                { Capabilities = new() { SceneEvents = actor.Seed.SceneEvents } }))
            throw new InvalidDataException("Map admission final view changed its fixed initialization/qualification snapshot.");
        if (actor.AdmissionView is { } previous && ValueHash(previous) != ValueHash(view))
            throw new InvalidDataException("Map admission final view changed on replay.");
        actor.AdmissionView = view;
        PrepareEntryPlayerEffects(actor);
    }
    public void ValidatePreparedActor(MapActorAdmission admission)
    {
        var actor = RequireActor(admission.Actor);
        if (actor.Admission != admission || actor.Retiring || actor.Active)
            throw new InvalidDataException("Map actor prepare is not its exact retained reservation.");
    }
    public void AbortPreparedActor(MapActorAdmission admission)
    {
        var actor = RequireActor(admission.Actor);
        lock (actor)
        {
            if (actor.Admission != admission || actor.Applied || actor.Active || actor.Retiring)
                throw new InvalidDataException("Map actor admission cannot Abort an applied or unknown incarnation.");
            AbortEntryPlayerEffects(actor);
            actor.Scene.Events.UnbindOwner(admission.Actor, actor.Seed.Owner);
            retiredOwnerEpochs.AddOrUpdate(actor.Seed.Owner.Key, actor.Seed.Owner.Epoch,
                (_, before) => Math.Max(before, actor.Seed.Owner.Epoch));
            actors.TryRemove(admission.Actor, out _); preparations.TryRemove(actor.Operation, out _);
            ((ICollection<KeyValuePair<CharacterKey, Guid>>)admittedOwners).Remove(new(actor.Seed.Owner.Key, actor.Operation));
            lock (admissionGate) StopUnownedQuestRun(actor.Scene);
        }
    }
    public void ValidateRetiredActor(MapActorRetirement state)
    {
        if (RequireActor(state.Actor).Retirement is not { } original || ValueHash(original) != ValueHash(state))
            throw new InvalidDataException("Map retirement no longer matches its original detached capture.");
    }

    public void ActivateActor(MapActorAdmission admission, CommonCompletionProof completion)
    {
        var actor = RequireActor(admission.Actor);
        if (completion.Finalize.Commit.Plan.Identity.Actor != admission.Actor
            || completion.Finalize.Commit.Plan.Identity.Owner != admission.Owner
            || actor.Admission != admission || !actor.Applied || actor.Retiring)
            throw new InvalidDataException("Map actor publication requires its exact jointly completed admission.");
        lock (actor)
        {
            if (actor.Active) return;
            var seed = actor.Seed;
            var profile = actor.AssetView.Profile;
            if (actor.AdmissionPlayerPrepared) ReleaseEntryPlayerEffects(actor);
            else
            {
                RegisterInitializingActor(actor);
                InitializeActorGameplay(actor);
            }
            actor.Scene.Definition.World.SynchronizeProgressFollower(actor.Lease, profile.EudemonStage == 0,
                ProgressFollowerSource(profile));
            actor.View = new(actor.Scene.Definition, actor.Lease,
                readyActorFlags: profile.ActorFlags & ~ActorStatePackets.LoadingInputBlockedFlag,
                itemDefinitions: gameplay?.Items, effectNames: id => gameplay!.TargetSkills.Effects.GetDisplayName(id),
                buffPublisher: actor.Buffs,
                publicationAllowed: () => !actor.Scene.Definition.World.IsMapActionReserved(actor.Lease),
                skillLevels: gameplay is null ? null : attributes => PlayerSkillLevelPackets.Values(attributes,
                    actor.AssetView.RegisteredSkills ?? actor.Seed.RegisteredSkills,
                    id => gameplay.Skills.GetByClientId(id)?.ClassMask ?? 0,
                    id => gameplay.Skills.GetByClientId(id)?.SpellGroup));
            teams.Set(seed.Owner.Key.CharacterId, seed.TeamId);
            actor.Active = true;
            ticks.EnsureStarted(actor.Scene);
        }
    }

    public async Task StartObserverAsync(SceneActorIdentity identity, IGameConnection output, CancellationToken cancellationToken)
    {
        var actor = RequireActive(identity);
        await actor.View!.StartAsync(output, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScenePlayerMovementObservation?> MoveAsync(SceneActorIdentity identity, MovementRequest movement,
        IGameConnection output, CancellationToken cancellationToken)
    {
        var actor = RequireActive(identity);
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await actor.View!.ObserveMovementAsync(output, movement, cancellationToken).ConfigureAwait(false); }
        finally { actor.Commands.Release(); }
    }

    public async Task<MapActorRetirement> RetireActorAsync(SceneActorIdentity identity, long acceptedInput,
        long outputSequence, CancellationToken cancellationToken)
    {
        var actor = RequireActor(identity);
        if (actor.FrozenNaturalPrefix is null) await BeginActorRetirementAsync(identity, cancellationToken);
        // Accepted costs resolve outside all actor/scene gates. Their real
        // completion paths must remain able to install this frozen owner's view.
        if (actor.Costs.Count != 0) await Task.WhenAll(actor.Costs.Values).WaitAsync(cancellationToken).ConfigureAwait(false);
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (actor.Retirement is { } retired)
            {
                if (retired.LastAcceptedInput != acceptedInput) throw new InvalidDataException("Retired input prefix changed.");
                return retired;
            }
            // Original accepted costs remain owned, and this await owns only
            // this actor's command stream. Unknown results never become Abort.
            if (actor.Costs.Values.Any(task => task.Result.Accepted && task.Result.Completion is null))
                throw new InvalidDataException("Map actor has a cost without joint completion.");
            if (!actor.Active)
                throw new InvalidDataException("Prepared actor must resolve its admission before retirement.");
            await actor.View!.StopForMenuExitAsync().ConfigureAwait(false);
            var capturedUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!actor.Scene.Definition.World.TryCaptureRetiredMapPlayer(actor.Lease, out var finalActor,
                out var effects, out var persistent, out var elapsed, out var producedEvents))
                throw new InvalidDataException("Map final live snapshot is unavailable.");
            actor.Active = false;
            actor.Retirement = new(identity, actor.Seed.Owner, acceptedInput, outputSequence,
                finalActor!.Position, finalActor.CurrentHp, finalActor.MaxHp,
                effects!, actor.FrozenNaturalPrefix!.Value, true)
            {
                CapturedUtcMs = capturedUtc,
                PendingSceneEvents = producedEvents,
                PersistentSceneBuffs = persistent.GroupBy(value => value.Definition.EffectId).Select(group => group.Last())
                    .Select(value => new MapPersistentBuff(value.Definition.EffectId, value.Level, value.Stack,
                        value.ExpiresAt is { } end ? checked(capturedUtc + (long)Math.Ceiling((end - elapsed).TotalMilliseconds))
                            : long.MaxValue, true)).ToArray()
            };
            teams.Set(actor.Seed.Owner.Key.CharacterId, null);
            return actor.Retirement;
        }
        finally { actor.Commands.Release(); }
    }

    public void ConfirmRetirement(SceneActorIdentity identity)
    {
        var actor = RequireActor(identity);
        if (actor.Retirement is null) throw new InvalidDataException("No exact Map retirement snapshot is available.");
        lock (admissionGate)
        {
            actor.Scene.Events.UnbindOwner(identity, actor.Seed.Owner);
            actor.MaintenanceStop?.Dispose();
            retiredOwnerEpochs.AddOrUpdate(actor.Seed.Owner.Key, actor.Seed.Owner.Epoch,
                (_, before) => Math.Max(before, actor.Seed.Owner.Epoch));
            actors.TryRemove(identity, out _); preparations.TryRemove(actor.Operation, out _);
            ((ICollection<KeyValuePair<CharacterKey, Guid>>)admittedOwners).Remove(new(actor.Seed.Owner.Key, actor.Operation));
            StopUnownedQuestRun(actor.Scene);
        }
    }

    private ActorEntry RequireActor(SceneActorIdentity identity)
    {
        identity.Validate();
        if (identity.Scene.Authority != this.identity || !actors.TryGetValue(identity, out var actor))
            throw new InvalidDataException("Map actor lease, scene epoch or incarnation is unknown.");
        return actor;
    }
    private ActorEntry RequireActive(SceneActorIdentity identity)
    {
        var actor = RequireActor(identity);
        if (!actor.Active || actor.Retiring || actor.Scene.Fault is not null)
            throw new InvalidDataException("Map actor is unpublished, retiring or its scene requires recovery.");
        return actor;
    }

    private void Dispatch(SceneEntry scene)
    {
        var world = scene.Definition.World;
        var started = ServicePerformanceDiagnostics.Timestamp();
        var updatesBefore = ServicePerformanceDiagnostics.Enabled ? world.ReadUpdateActorsDiagnostics() : default;
        double advanceMs = 0, furyMs = 0, monstersMs = 0, ordinaryMs = 0, playerOrdinaryMs = 0, skillsMs = 0, summonsMs = 0;
        try
        {
            var phase = ServicePerformanceDiagnostics.Timestamp();
            world.AdvanceScheduledFrame();
            advanceMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            var fury = world.DispatchPlayerFury();
            furyMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            var monsters = world.DispatchMonsterSkills();
            monstersMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            var ordinary = world.DispatchOrdinaryCombat();
            ordinaryMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            world.DispatchPlayerOrdinaryCombat();
            playerOrdinaryMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            world.DispatchPlayerTargetSkills();
            skillsMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            phase = ServicePerformanceDiagnostics.Timestamp();
            world.DispatchOwnedSummonSkills();
            summonsMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(phase);
            foreach (var fault in fury.Faults) log($"Map Fury {scene.Identity}: {fault.Reason}");
            foreach (var fault in monsters.Faults.Concat(ordinary.Faults)) log($"Map combat {scene.Identity}: {fault.Reason}");
            ReportRewardQualificationRejections(scene);
        }
        finally
        {
            if (ServicePerformanceDiagnostics.Enabled)
            {
                var after = world.ReadUpdateActorsDiagnostics();
                ServicePerformanceDiagnostics.Record("map-dispatch", "ScheduledTick", Guid.Empty, 0,
                    [("advanceMs", advanceMs), ("furyMs", furyMs), ("monstersMs", monstersMs), ("ordinaryMs", ordinaryMs),
                        ("playerOrdinaryMs", playerOrdinaryMs), ("skillsMs", skillsMs), ("summonsMs", summonsMs),
                        ("totalMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started)),
                        ("worldUpdateCount", after.Count - updatesBefore.Count),
                        ("worldUpdateMs", (after.ElapsedTicks - updatesBefore.ElapsedTicks) * 1000d / Stopwatch.Frequency)],
                    scene.Identity.MapKey + "/" + scene.Identity.InstanceId + "/" + scene.Identity.Epoch);
            }
        }
    }

    public IReadOnlyList<MapNaturalDeath> ReadNaturalEvents(SceneInstanceIdentity scene, long afterSequence)
    {
        var entry = scenes.Values.Single(value => value.Identity == scene);
        var result = entry.Events.Read(afterSequence); ReportRewardQualificationRejections(entry); return result;
    }
    private void ReportRewardQualificationRejections(SceneEntry scene)
    {
        foreach (var rejection in scene.Events.DrainQualificationRejections()) log(rejection);
    }
    public void ConfirmNaturalEvent(SceneInstanceIdentity scene, Guid source, long sequence)
        => scenes.Values.Single(value => value.Identity == scene).Events.Confirm(source, sequence);
    public void CloseAdmission() => Interlocked.Exchange(ref closed, 1);
    public async ValueTask DisposeAsync()
    {
        CloseAdmission();
        if (actors.Values.Any(actor => actor.Retirement is null))
            throw new InvalidDataException("Map requires exact actor retirement before normal stop.");
        await nativeCommands.DisposeAsync();
        await lifetime.CancelAsync(); await ticks.DisposeAsync();
        await Task.WhenAll(questRunWorkerStops.Values); lifetime.Dispose();
    }
}
