using System.Diagnostics;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Server.Runtime;

namespace Impact.Server.Hosting;

// A Zone connection retains its selected character and initializes it once.
// Impact .58 repeats 12767/43672 later on the same connection; it must not reset the scene.
public sealed partial class ZoneSession : IAsyncDisposable
{
    private const float SpawnX = 517.00f;
    private const float SpawnY = 299.00f;
    private Character character;
    private readonly CharacterProgressStore progress;
    private readonly PlayerHealthCheckpoint? healthCheckpoint;
    private readonly CharacterLocationStore? locationStore;
    private readonly HotbarStore? hotbarStore;
    private readonly ushort locationMapId;
    private readonly LocalSceneRegistry? sceneRegistry;
    private ushort? pendingMapClientId;
    public ushort ReturnMapClientId => pendingMapClientId ?? locationMapId;
    public bool AutomaticMapTransition { get; private set; }
    private bool preserveUnavailableLocation;
    private CharacterInitialProfile combatProfile = null!;
    private CharacterInitialProfile profile
    {
        get { lock (combatEquipmentGate) return combatProfile; }
        set { lock (combatEquipmentGate) combatProfile = value; }
    }
    private void UpdatePublishedProfile(Func<CharacterInitialProfile, CharacterInitialProfile> update)
    {
        lock (combatEquipmentGate) combatProfile = update(combatProfile);
    }
    private readonly InventoryStore inventory;
    private readonly ItemUseStore? itemUse;
    private readonly StrengtheningStore? strengthening;
    private readonly ClientSkillCatalog? skillCatalog;
    private readonly AdventureRoadServices? adventureRoad;
    private readonly WeaponExpertServices? weaponExpert;
    private readonly CostumeServices? costumes;
    private readonly CharacterAppearanceStore? characterAppearance;
    private readonly CharacterStatPointStore? statPoints;
    private IReadOnlyDictionary<ushort, ushort> registeredSkills = new Dictionary<ushort, ushort>();
    private readonly ClientPlayerOrdinaryCombatCatalog? playerCombatCatalog;
    private readonly ClientMainWeaponCatalog? mainWeaponCatalog;
    private readonly PlayerWeaponResourceStore? weaponResources;
    private readonly PlayerTargetSkillServices? targetSkills;
    private SceneKnownEnchantState knownSelfEffects = SceneKnownEnchantState.KnownEmpty;
    private IReadOnlyList<ItemBuffState> attributeItemBuffs = [];
    private long itemBuffAttributeRevision;
    private InventorySnapshot? combatEquipmentSnapshot;
    private bool equipmentEffectsQualified = true;
    private readonly ICandidateOrdinaryMeleeRandom resourceRandom = new PlayerResourceRandom();
    private readonly IReadOnlyDictionary<uint, SceneBiologyPlayerCombatProfile> biologyCombatProfiles;
    private readonly float playerCombatRadius;
    private readonly ClientEidolonCatalog? eidolonCatalog;
    private readonly ClientNpcInteractionCatalog? npcInteractionCatalog;
    private readonly NpcInteractionState npcInteraction = new();
    private readonly NpcShopPurchaseStore? npcShopPurchases;
    private NpcShopContext? npcShopContext;
    private CancellationTokenSource? recoveryShutdown;
    private Task? recoveryTicking;
    private long? nextRecoveryUtcMs;
    private readonly BuffStatePublisher buffPublisher = new();
    private readonly SemaphoreSlim operationGate = new(1, 1);
    private readonly object disposalGate = new();
    private Task? disposalTask;
    private volatile bool closing;
    private volatile bool sessionExitRequested;
    private TimeSpan? pendingMenuExitAt;
    // Native LogoutWnd uses float now+11 and tests float remaining==0. The
    // ten-second floor allows clock/render rounding while rejecting immediate replay.
    private static readonly TimeSpan MinimumMenuExitWait = TimeSpan.FromSeconds(10);
    private volatile bool disposed;
    private LocalJumpState jumps = new();
    private readonly ZoneSceneRuntime? scene;
    private readonly SharedSceneInstance sharedScene;
    private readonly ZoneSceneDefinition sceneDefinition;
    private readonly ScenePlayerLease sceneLease;
    private readonly long sessionStart = Stopwatch.GetTimestamp();
    private float reportedX = SpawnX;
    private float reportedY = SpawnY;
    private uint nextJumpCastId;
    private InventorySnapshot combatInventory = null!;
    private InventorySnapshot snapshot
    {
        get { lock (combatEquipmentGate) return combatInventory; }
        set
        {
            lock (combatEquipmentGate)
            {
                combatInventory = value;
                var qualified = combatEquipmentSnapshot;
                if (qualified is not null && CombatEquipment(qualified).SequenceEqual(CombatEquipment(value)))
                    Volatile.Write(ref combatEquipmentSnapshot, value);
            }
        }
    }
    private bool preparationSent;
    private volatile bool migrationSent;
    private int nextRequest;

    // The connection owner completes disposal outside operationGate, then refreshes
    // the issuing World connection after the client's native countdown confirmation.
    public bool SessionExitRequested => sessionExitRequested;

    public ZoneSession(Character character, CharacterProgressStore progress, InventoryStore inventory,
        IReadOnlyList<InitialInventoryItem> starter, SceneMapData? sceneMap = null, ItemUseStore? itemUse = null,
        ClientSkillCatalog? skillCatalog = null, ClientEidolonCatalog? eidolonCatalog = null,
        StrengtheningStore? strengthening = null, ZoneSceneDefinition? sharedSceneDefinition = null,
        ClientNpcInteractionCatalog? npcInteractionCatalog = null, CharacterCombatStore? combatStore = null,
        NpcShopPurchaseStore? npcShopPurchases = null,
        ClientPlayerOrdinaryCombatCatalog? playerCombatCatalog = null,
        ClientMainWeaponCatalog? mainWeaponCatalog = null, PlayerWeaponResourceStore? weaponResources = null,
        PlayerTargetSkillServices? targetSkills = null, CharacterLocationStore? locationStore = null,
        HotbarStore? hotbarStore = null, QuestSessionServices? questServices = null,
        PlayerReviveServices? reviveServices = null, MonsterRewardServices? monsterRewards = null,
        ScenePoint? landingPoint = null, LocalSceneRegistry? sceneRegistry = null,
        ClientModelActionCatalog? gmModelActions = null, GmGameplayServices? gmGameplay = null,
        AdventureRoadServices? adventureRoad = null, CharacterStatPointStore? statPoints = null,
        DeathRewardDispatcher? deathRewardDispatcher = null, TreasureIndexExchangeStore? treasureIndexExchanges = null,
        WeaponExpertServices? weaponExpert = null, CostumeServices? costumes = null,
        CharacterAppearanceStore? characterAppearance = null)
    {
        var started = Stopwatch.GetTimestamp();
        this.character = character;
        this.characterAppearance = characterAppearance;
        this.progress = progress;
        this.treasureIndexExchanges = treasureIndexExchanges;
        this.locationStore = locationStore;
        this.sceneRegistry = sceneRegistry;
        this.gmModelActions = gmModelActions;
        this.gmGameplay = gmGameplay;
        this.adventureRoad = adventureRoad;
        this.weaponExpert = weaponExpert;
        this.costumes = costumes;
        this.statPoints = statPoints;
        if (landingPoint is { } point)
        {
            if (!LocalSceneRegistry.ValidPosition(point)) throw new InvalidDataException("Landing position does not fit current movement coordinates.");
            reportedX = point.X;
            reportedY = point.Y;
        }
        this.hotbarStore = hotbarStore;
        this.questServices = questServices;
        this.reviveServices = reviveServices;
        this.monsterRewards = monsterRewards;
        this.deathRewardDispatcher = deathRewardDispatcher;
        if (this.deathRewardDispatcher is null && (monsterRewards is not null || questServices is not null))
        {
            // Direct session fixtures have a per-character owner. Production
            // supplies the single host dispatcher and recovers before login.
            this.deathRewardDispatcher = new(progress.DatabasePath, inventory, monsterRewards?.Store,
                questServices?.ReadStore, Path.Combine("work", "runtime", "death-rewards", "sessions",
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
                        progress.DatabasePath.RewardJournalIdentity)))[..24], character.Id.ToString()), monsterRewards?.Catalog);
            ownsDeathRewardDispatcher = true;
            this.deathRewardDispatcher.RecoverAsync().GetAwaiter().GetResult();
        }
        locationMapId = checked((ushort)(sceneMap?.MapClientId ?? 2));
        this.inventory = inventory;
        this.itemUse = itemUse;
        this.strengthening = strengthening;
        this.skillCatalog = skillCatalog;
        this.playerCombatCatalog = playerCombatCatalog;
        this.mainWeaponCatalog = mainWeaponCatalog;
        this.weaponResources = weaponResources;
        this.targetSkills = targetSkills;
        var biologyProfiles = new Dictionary<uint, SceneBiologyPlayerCombatProfile>();
        foreach (var biology in (sceneMap?.Biology ?? []).Where(value => value.Definition is not null)
            .Select(value => value.Definition!).DistinctBy(value => value.ClientId))
            if (SceneBiologyPlayerCombatProfile.TryCreate(biology, out var combatProfile, out _))
                biologyProfiles.Add(biology.ClientId, combatProfile);
        biologyCombatProfiles = biologyProfiles;
        this.eidolonCatalog = eidolonCatalog;
        this.npcInteractionCatalog = npcInteractionCatalog;
        this.npcShopPurchases = npcShopPurchases;
        // Resolve only a retained final save from a preceding session. Live
        // checkpoints never save or drain asset work at this boundary.
        combatStore?.FlushRuntimeHealth(character.AccountId, character.Id);
        // .58 S4480 has independent costume equipment group1. Include both
        // auxiliary equipment containers without repeating the starter grant.
        var initial = CharacterSessionInitialization.Initialize(character, progress, inventory, strengthening,
            StarterInventory.ProfileKey, StarterInventory.InitialContainers, starter,
            [new(2, 32, InventoryContainerKind.Equipment, 1), new(3, 32, InventoryContainerKind.Equipment, 2)],
            skillCatalog is null ? null
                : SkillHotbarPlanner.MainBarValues(skillCatalog, CharacterInitialProfile.Create(checked((uint)character.ClassId))));
        profile = initial.Profile;
        snapshot = initial.Inventory;
        // Reconcile persisted recovery before S4038 constructs the player's initial HP.
        if (itemUse is not null)
        {
            var recovered = itemUse.Advance(character.AccountId, character.Id, ServerNow());
            profile = recovered.Profile;
            SetKnownSelfEffects(recovered.ActiveBuffs);
            nextRecoveryUtcMs = recovered.NextTickUtcMs;
        }
        var persistenceComplete = Stopwatch.GetTimestamp();
        if (adventureRoad is not null) profile = adventureRoad.Store.Reconcile(character).Profile;
        if (weaponExpert is not null) profile = weaponExpert.Store.Reconcile(character).Profile;
        if (statPoints is not null) profile = statPoints.Reconcile(character);
        var definition = sharedSceneDefinition ?? ZoneSceneRuntime.CreateSharedScene(sceneMap);
        sceneDefinition = definition;
        if (sceneMap is not null && (sceneMap.MapClientId is 0 or > ushort.MaxValue
            || sceneMap.SceneKey != definition.World.Key.MapId))
            throw new InvalidDataException("Selected map and shared scene resource identities differ.");
        if (weaponResources is not null)
        {
            try
            {
                var receipt = weaponResources.Recalculate(character.AccountId, character.Id);
                profile = receipt.Profile;
                RememberCombatEquipment(receipt);
            }
            catch (InvalidDataException error) { Log($"weapon profile not qualified: {error.Message}"); }
        }
        var weaponComplete = Stopwatch.GetTimestamp();
        playerCombatRadius = definition.Policy.PlayerAiRadius;
        sharedScene = definition.World;
        if (questServices is not null) questDeathSequence = sharedScene.ReadBiologyDeaths().LastOrDefault()?.Death.Sequence ?? 0;
        PrepareDeadPlayerLogin();
        var savedLocation = locationStore?.Get(character.AccountId, character.Id);
        if (sceneMap is { MapClientId: not 2 } && landingPoint is null
            && savedLocation?.BelongsTo(locationMapId, sharedScene.Key) != true)
            throw new InvalidDataException($"Map {locationMapId}/{sharedScene.Key.MapId}: no qualified local landing or matching saved location.");
        if (savedLocation is not null)
        {
            if (savedLocation.BelongsTo(locationMapId, sharedScene.Key))
            {
                reportedX = savedLocation.Position.X;
                reportedY = savedLocation.Position.Y;
                Log(FormattableString.Invariant($"saved location restored: map={locationMapId}, scene={sharedScene.Key.MapId}, x={reportedX:F3}, y={reportedY:F3}"));
            }
            else
            {
                preserveUnavailableLocation = true;
                Log("saved location belongs to an unavailable scene; using the current landing point");
            }
        }
        PlayerCombatCacheSnapshot.TryCreate(profile, out var combatCache);
        PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offensiveCache);
        healthCheckpoint = combatStore?.OpenRuntimeHealth(character.AccountId, character.Id, profile);
        profile = profile with { CurrentHp = Math.Min(profile.CurrentHp, profile.MaxHp) };
        var authority = healthCheckpoint is null ? null : ScenePlayerCombatAuthority.BufferedRuntimeAttributes(
            healthCheckpoint.Observe, healthCheckpoint.Retire, CombatEquipmentIsCurrent);
        if (authority is not null) authority.MemoryOwnedCombatResources = progress.DatabasePath.Assets is not null;
        try
        {
            sceneLease = sharedScene.RegisterPlayer(checked((uint)character.Id), character.Id,
                new(reportedX, reportedY), profile.CurrentHp, profile.MaxHp, profile.Level, combatCache, authority, offensiveCache,
                profile.DerivedField64 / 100f, profile);
            PushItemBuffAttributes();
            SynchronizeAdventureRoadAttributes();
            sharedScene.ReconcilePlayerBuffAttributes(sceneLease);
            RegisterWeaponClassResources();
            if (targetSkills is not null && sharedScene.TrySelectCombatEffectRuntime(
                targetSkills.Effects.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy),
                random => sharedScene.CreateOrdinarySpellEffectRuntime(targetSkills.Effects.Programs.Get, random), out var equipmentRuntime))
            {
                if (!sharedScene.RegisterPlayerEquipmentEffects(sceneLease, equipmentRuntime!))
                {
                    Volatile.Write(ref equipmentEffectsQualified, false);
                    Log("equipment event runtime owner unavailable; outgoing combat remains unqualified");
                }
            }
            if (((profile.ClassMask | profile.SecondaryClassMask) & 4096) != 0 && targetSkills is not null)
                sharedScene.RegisterPlayerHolySword(sceneLease, targetSkills.Variables.HolySwordChargeStep);
            if (((profile.ClassMask | profile.SecondaryClassMask) & 8192) != 0 && targetSkills is not null)
                sharedScene.RegisterPlayerShuriken(sceneLease, checked(targetSkills.Variables.ShurikenRechargeTenths
                    * (profile.ClassMask == 8192 ? 1 : 3)));
            if (((profile.ClassMask | profile.SecondaryClassMask) & (64 | 1024 | 131072 | 524288)) != 0 && targetSkills is not null)
            {
                if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var professionRuntime, out _)
                    || !sharedScene.RegisterPlayerProfession(sceneLease, professionRuntime!, profile.ClassMask | profile.SecondaryClassMask))
                    Log("profession resource owner unavailable");
            }
            scene = new ZoneSceneRuntime(definition, sceneLease, itemDefinitions: inventory.GetDefinition,
                readyActorFlags: profile.ActorFlags & ~ActorStatePackets.LoadingInputBlockedFlag, buffPublisher: buffPublisher,
                effectNames: targetSkills is null ? null : targetSkills.Effects.GetDisplayName);
            if (this.deathRewardDispatcher is not null)
            {
                this.deathRewardDispatcher.BindOwner(character.AccountId, character.Id, sceneLease, sharedScene.Key);
                scene.BeforeDeathPublication = value => this.deathRewardDispatcher.StageSceneDeaths(sharedScene.Key, value,
                    definition.Policy.BiologyDeathDelayMilliseconds);
            }
            Log(FormattableString.Invariant($"session timing: persistence_ms={ElapsedMs(started, persistenceComplete):F3}, weapon_ms={ElapsedMs(persistenceComplete, weaponComplete):F3}, scene_fury_ms={ElapsedMs(weaponComplete):F3}, total_ms={ElapsedMs(started):F3}"));
            Log($"shared scene joined: eligible={scene.PlacementCount}, skipped={scene.SkippedPlacementCount}, offensive targets={scene.OffensiveTargetPlacementCount}, source issues={sceneMap?.Issues.Count ?? 0}");
            if (progress.DatabasePath.Assets is { } assets)
                assets.AttachAsync(character.AccountId, character.Id, sceneLease.Token).GetAwaiter().GetResult();
        }
        catch (Exception initialization)
        {
            // Every post-registration failure retires the exact same lease.
            // Cleanup attempts are independent; a failed phase must not skip
            // another owned resource or silently release the lifecycle lease.
            var failures = new List<Exception>();
            void Retire(Action action) { try { action(); } catch (Exception error) { failures.Add(error); } }
            if (scene is not null) Retire(() => scene.DisposeAsync().AsTask().GetAwaiter().GetResult());
            if (sceneLease.Token != Guid.Empty)
            {
                Retire(() => sharedScene.DetachPlayer(sceneLease));
                if (this.deathRewardDispatcher is not null)
                    Retire(() => this.deathRewardDispatcher.UnbindOwner(character.Id, sceneLease));
            }
            else failures.Add(new InvalidOperationException("Scene registration failed before publishing its exact lease; ownership remains unknown."));
            healthCheckpoint?.Retire();
            if (ownsDeathRewardDispatcher && this.deathRewardDispatcher is not null)
                Retire(() => this.deathRewardDispatcher.DisposeAsync().AsTask().GetAwaiter().GetResult());
            // Preserve persistence ownership if any scene retirement is unknown.
            if (failures.Count == 0 && progress.DatabasePath.Assets is { } assets)
                Retire(() => assets.DetachAsync(character.Id, sceneLease.Token).GetAwaiter().GetResult());
            if (failures.Count != 0) throw new GameCharacterInitializationRetirementException(initialization, failures);
            throw;
        }
    }

    // The legacy progress adapter runs in the role's bounded storage lane.
    // Existing scene resource reservation keeps storage outside the scene gate;
    // the complete result is validated and installed through the common commit.
    // Publication follows the scene commit and admits frames to the unique writer.
    // Neither callback may re-enter this session's operation gate.
    public Task<PlayerProgressCommit<T>?> CommitPlayerProgressAsync<T>(
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist,
        Func<PlayerProgressCommit<T>, CancellationToken, Task> publish,
        CancellationToken cancellationToken)
        => RunRoleOperationAsync("player-progress", () => CommitPlayerProgressScheduledAsync(persist, publish, cancellationToken),
            cancellationToken, storageLane: true);

    private async Task<PlayerProgressCommit<T>?> CommitPlayerProgressScheduledAsync<T>(
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist,
        Func<PlayerProgressCommit<T>, CancellationToken, Task> publish,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(persist);
        ArgumentNullException.ThrowIfNull(publish);
        await EnterAssetOperationAsync(cancellationToken);
        try { return await CommitPlayerProgressCoreAsync(persist, publish, cancellationToken); }
        finally { operationGate.Release(); }
    }

    // Pure validation, suitable for a reward store's before-commit callback.
    public void ValidatePlayerProgressProfile(CharacterInitialProfile proposed)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        if (proposed.ClassMask != character.ClassId || proposed.Level is < 1 or > 100
            || proposed.MaxHp == 0 || proposed.CurrentHp > proposed.MaxHp
            || !proposed.HasQualifiedEudemonStage || proposed.SurvivalGhostMode != ushort.MaxValue
            || !PlayerCombatCacheSnapshot.TryCreate(proposed, out _)
            || !PlayerOffensiveCacheSnapshot.TryCreate(proposed, out _))
            throw new InvalidDataException("Progress commit must return a qualified complete normal player profile.");
        if (!sharedScene.ValidatePlayerAttributeProfile(sceneLease, proposed))
            throw new InvalidDataException("attribute-profile-preflight-owner-unavailable");
    }

    // HandleCoreAsync callers already own operationGate and use this core directly.
    private async Task<PlayerProgressCommit<T>?> CommitPlayerProgressCoreAsync<T>(
        Func<SharedSceneActor, float, ScenePersistedHealth<T>> persist,
        Func<PlayerProgressCommit<T>, CancellationToken, Task> publish,
        CancellationToken cancellationToken, IReadOnlyList<uint>? removeCombatEffects = null,
        Func<CharacterAssetMutationContext, float, SceneMemoryProfileCommit, CharacterAssetMutation<ScenePersistedHealth<T>>>? memoryPlan = null,
        bool restoreLivingHealth = false)
    {
        if (disposed || closing || !migrationSent) return null;
        CharacterInitialProfile? before = null, committed = null;
        SceneHealthCommit<T>? health;
        if (memoryPlan is not null && progress.DatabasePath.Assets is { } assets)
        {
            if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, fury, scope) =>
            {
                var result = assets.Mutate(character.AccountId, character.Id, source =>
                {
                    before = source.State.Profile;
                    if (before.Level != actor.Level || before.MaxHp != (actor.CommittedMaxHp ?? actor.MaxHp))
                        throw new InvalidDataException("Progress memory baseline differs from the live player.");
                    before = before with { CurrentHp = actor.CurrentHp };
                    var proposed = memoryPlan(source, fury, scope);
                    committed = proposed.Result.CommittedProfile
                        ?? throw new InvalidDataException("Progress memory proposal has no complete runtime profile.");
                    ValidatePlayerProgressProfile(committed);
                    return proposed;
                }, commitMemory: accept => scope.Commit(committed!, accept, removeCombatEffects));
                return result;
            }, out health, growth: true, restoreLivingHealth: restoreLivingHealth)) return null;
        }
        else if (!sharedScene.TryCommitPlayerWeaponAttributes(sceneLease, (actor, furyPercent) =>
        {
            before = progress.GetOrCreate(character);
            if (before.Level != actor.Level || before.MaxHp != (actor.CommittedMaxHp ?? actor.MaxHp))
                throw new InvalidDataException("Progress persistence must match the live player before committing.");
            before = before with { CurrentHp = actor.CurrentHp };
            var result = persist(actor, furyPercent);
            committed = result.CommittedProfile
                ?? throw new InvalidDataException("Progress commit must return its complete committed profile.");
            ValidatePlayerProgressProfile(committed);
            return result;
        }, out health, removeCombatEffects)) return null;
        profile = health!.AppliedProfile ?? committed!;
        if (!health.ScenePublished) return new(health.Result, before!, profile, health.Change);
        if (adventureRoad is not null)
        {
            SynchronizeAdventureRoadAttributes();
        }
        var currentAbilities = skillCatalog?.GetLevelAbilities(profile, registeredSkills) ?? [];
        var newAbilities = currentAbilities
            .Where(a => !registeredSkills.TryGetValue(a.SkillId, out var value) || value == 0).ToArray();
        var updatedAbilities = currentAbilities
            .Where(a => registeredSkills.TryGetValue(a.SkillId, out var value) && value != 0 && value != a.RawValue).ToArray();
        if (newAbilities.Length != 0 || updatedAbilities.Length != 0)
        {
            var updatedSkills = registeredSkills.ToDictionary(entry => entry.Key, entry => entry.Value);
            foreach (var ability in newAbilities.Concat(updatedAbilities)) updatedSkills[ability.SkillId] = ability.RawValue;
            registeredSkills = updatedSkills;
        }
        var transition = new PlayerProgressCommit<T>(health!.Result, before!, profile, health.Change)
        { NewAbilities = Array.AsReadOnly(newAbilities), UpdatedAbilities = Array.AsReadOnly(updatedAbilities) };
        if (scene is not null && transition.Profile.Level != transition.Before.Level)
            await scene.PublishLevelUpAsync(transition.Profile.CurrentHp,
                token => publish(transition, token), cancellationToken);
        else
            await publish(transition, cancellationToken);
        return transition;
    }

    public async Task<bool> HandleAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        if (!HandlesMessage(message)) return false;
        var ownedReader = reader.Fork();
        var source = InputCommandSource(connection);
        var access = DescribeRequestAccess(message, ownedReader);
        var operationKind = SessionExitRequests.IsLifecycleMessage(message) ? "zone-lifecycle" : "zone-request";
        var result = await RunRoleOperationAsync(operationKind, () => access.SceneOwned
                ? HandleSceneCommandAsync(message, ownedReader, connection, cancellationToken)
                : HandleScheduledInputAsync(message, ownedReader, connection, cancellationToken, access),
            cancellationToken, !access.SceneOwned && NeedsLegacyStorageLane(message, ownedReader),
            checked(ownedReader.Remaining + 4096L), source, access,
            new { Message = message, Body = ownedReader.Fork().Raw(ownedReader.Remaining) });
        // Initialization needs an actual completed wire prefix. This wait starts
        // after the role ticket and session gate have both been released.
        if (ZoneInitializationPackets.RequestSequence.Contains(message) || message == 15433)
            await connection.FlushAsync(cancellationToken);
        return result;
    }

    // This refuses only a root that has not accepted a business change. Keep
    // the original source/ticket: never re-admit a low receive sequence behind
    // newer pipelined input or await its own queued dependency.
    private async Task<bool> HandleScheduledInputAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken, CharacterCommandAccess access)
    {
        try { return await HandleScheduledAsync(message, reader, connection, cancellationToken, access); }
        catch (RoleDependencyPendingException)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(message), cancellationToken);
            await connection.SendAsync(ChannelTextPackets.Literal("角色前置操作尚未完成，本次操作未执行，请稍后再试。"), cancellationToken);
            Log($"request busy before acceptance: message={message}; original input root was not replayed");
            return true;
        }
    }

    private async Task<bool> HandleScheduledAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken, CharacterCommandAccess access)
    {
        if (!HandlesMessage(message)) return false;
        var started = Stopwatch.GetTimestamp();
        var memoryRecovery = IsMemoryRecoveryRequest(message, reader);
        var memoryHealth = IsMemoryHealthRequest(message, reader);
        var memoryRevive = IsMemoryReviveRequest(message, reader);
        var memoryPurchase = (message is NpcInteractionPackets.BuyMessage or GroundTreasurePackets.PickUpMessage)
            && progress.DatabasePath.Assets is not null;
        var memoryAssets = UsesMemoryAssetRequest(message) || progress.DatabasePath.Assets is not null
            && ReadMemoryGmCommand(message, reader) is "exp" or "level";
        if ((memoryPurchase || memoryRecovery || memoryRevive || memoryAssets) && !closing && !disposed)
            await progress.DatabasePath.Assets!.ReadAsync(character.AccountId, character.Id, cancellationToken);
        var combatInput = IsCombatInput(message);
        var assetBarrier = await EnterRequestOperationAsync(message, reader,
            combatInput || memoryPurchase || memoryRecovery || memoryHealth || memoryAssets, cancellationToken);
        var mayPublishProgress = (access.Writes & (CommandDomain.PermanentAttributes | CommandDomain.Quests)) != 0;
        var observesRewards = mayPublishProgress && !memoryHealth && (assetBarrier || combatInput || memoryPurchase || memoryRecovery
            || memoryAssets && RequiresMemoryRewardPublication(message));
        var entered = Stopwatch.GetTimestamp();
        try
        {
            if (disposed) throw new InvalidDataException("The Zone session has closed.");
            if (closing && !SessionExitRequests.IsLifecycleMessage(message))
                throw new InvalidDataException("The Zone session is closing.");
            if (observesRewards) await CreditMonsterDeathsAsync(connection, cancellationToken, admitNew: combatInput);
            if (assetBarrier && mayPublishProgress) await CreditQuestDeathsAsync(connection, cancellationToken);
            var handled = await HandleCoreAsync(message, reader, connection, cancellationToken);
            if (assetBarrier && mayPublishProgress) await CreditQuestDeathsAsync(connection, cancellationToken);
            if (observesRewards) await CreditMonsterDeathsAsync(connection, cancellationToken);
            return handled;
        }
        finally
        {
            operationGate.Release();
            if (ElapsedMs(started) >= 50 || message is NpcInteractionPackets.BuyMessage or InventoryRequests.MoveMessage
                or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage or InventoryRequests.OrganizeMessage)
                Log(FormattableString.Invariant($"handler timing: message={message}, gate_ms={ElapsedMs(started, entered):F3}, handler_ms={ElapsedMs(entered):F3}, total_ms={ElapsedMs(started):F3}, asset_barrier={assetBarrier}"));
        }
    }

    // World mall claims and Zone slot operations share one gate, keeping wire updates in commit order.
    public async Task<ItemMallClaimResult> ClaimMallAsync(ItemMallStore mall, long accountId, uint deliveryId,
        IGameConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            return await RunRoleOperationAsync("mall-claim", () => ClaimMallScheduledAsync(mall, accountId, deliveryId, connection, cancellationToken),
                cancellationToken, storageLane: true, access: CharacterCommandAccess.AssetOnly,
                requestValue: new { AccountId = accountId, DeliveryId = deliveryId },
                persistence: CommandPersistencePolicy.DurableBeforeSuccess);
        }
        catch (RoleDependencyPendingException)
        {
            Log($"mall claim busy before acceptance: delivery={deliveryId}; original root was not replayed");
            return new(99, deliveryId);
        }
    }

    private async Task<ItemMallClaimResult> ClaimMallScheduledAsync(ItemMallStore mall, long accountId, uint deliveryId,
        IGameConnection connection, CancellationToken cancellationToken)
    {
        await EnterAssetOperationAsync(cancellationToken);
        try
        {
            await CreditMonsterDeathsAsync(connection, cancellationToken, admitNew: false);
            if (disposed || closing || !migrationSent || accountId != character.AccountId) return new(99, deliveryId);
            var result = mall.Claim(accountId, character.Id, deliveryId);
            if (result.Status == 0)
            {
                snapshot = result.After!;
                await InventoryStatePublisher.PublishAsync(connection, result.Before!, snapshot, inventory.GetDefinition, cancellationToken);
                Log($"mall delivery claimed: id={deliveryId}, occupied slots={snapshot.Items.Count}");
            }
            return result;
        }
        finally { operationGate.Release(); }
    }

    private async Task<bool> HandleCoreAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        if (IsCombatInput(message))
            return await HandleSceneCommandAsync(message, reader, connection, cancellationToken);
        if (message == WeaponClassRequests.Message)
        {
            await HandleWeaponClassAsync(WeaponClassRequests.Parse(reader), connection, cancellationToken);
            return true;
        }
        if (message is PlayerStatPointPackets.AllocateRequest or PlayerStatPointPackets.ResetRequest)
        {
            await HandleStatPointsAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (message is AdventureRoadPackets.LearnRequest or AdventureRoadPackets.ResetRequest)
        {
            await HandleAdventureRoadAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (message == FashionAbilityPackets.Request)
        {
            await HandleFashionAbilityAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message == CharacterAppearancePackets.Request)
        {
            await HandleCharacterAppearanceAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message is WeaponExpertPackets.ChangeRequest or WeaponExpertPackets.LearnRequest or WeaponExpertPackets.ResetRequest)
        {
            await HandleWeaponExpertAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (message == TreasureIndexRequests.ExchangeMessage)
        {
            await HandleTreasureIndexExchangeAsync(reader, connection, cancellationToken);
            return true;
        }
        if (pendingSelfItem is not null && message is MovementRequests.MoveMessage
            or CombatRequests.OrdinaryAttackMessage or CombatRequests.TargetedSkillMessage or CombatRequests.CenteredSkillMessage
            or JumpRequests.ActionMessage or InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.OrganizeMessage
            or SessionExitRequests.RequestMessage or PlayerRevivePackets.RequestMessage)
            await CancelSelfEventItemAsync(connection, cancellationToken, "player action interrupted casting");
        if (message == GroundTreasurePackets.PickUpMessage)
        {
            var treasureId = reader.U32();
            reader.End();
            await PickUpGroundTreasureAsync(treasureId, connection, cancellationToken);
            return true;
        }
        if (message == GmChatPackets.RequestMessage)
        {
            await HandleGmTextAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message == PlayerRevivePackets.RequestMessage)
        {
            var mode = reader.U32(); reader.End();
            await RevivePlayerAsync(mode, connection, cancellationToken);
            return true;
        }
        if (message == SessionExitRequests.RequestMessage)
        {
            var request = SessionExitRequests.Parse(reader);
            if (request.Field8 != checked((uint)character.Id))
                throw new InvalidDataException("The exit request does not belong to this Zone character.");
            if (!migrationSent || !request.IsCharacterMenuExit) return false;
            if (closing || pendingMenuExitAt is not null) return true;
            if (!sharedScene.TryGetPlayerMenuExitState(sceneLease, out var exitState)
                || !exitState.IsAlive || exitState.InCombat)
            {
                await connection.SendAsync(SessionExitPackets.Cancellation(), cancellationToken);
                Log("character menu exit denied: player dead, in combat or lease unavailable");
                return true;
            }
            pendingMenuExitAt = exitState.Elapsed;
            await connection.SendAsync(SessionExitPackets.Countdown(), cancellationToken);
            Log("character menu exit prepared; native countdown=41293, confirmation=80");
            return true;
        }
        if (message == SessionExitRequests.CancelMessage)
        {
            reader.End();
            if (!migrationSent) return false;
            await CancelMenuExitAsync(connection, cancellationToken, "client canceled");
            return true;
        }
        if (message == SessionExitRequests.ConfirmMessage)
        {
            var channelChange = SessionExitRequests.ParseConfirmation(reader);
            if (!migrationSent || channelChange) return false;
            if (closing) return true;
            if (pendingMenuExitAt is not { } started) return true;
            if (!sharedScene.TryGetPlayerMenuExitState(sceneLease, out var exitState)
                || !exitState.IsAlive || exitState.InCombat
                || exitState.Elapsed - started < MinimumMenuExitWait)
            {
                await CancelMenuExitAsync(connection, cancellationToken, "confirmation not qualified");
                return true;
            }
            pendingMenuExitAt = null;
            sessionExitRequested = true;
            closing = true;
            Log("character menu exit confirmed; World refresh awaits scene cleanup");
            return true;
        }
        if (message == 43672)
        {
            reader.End();
            if (!preparationSent)
            {
                // Original C_Node map identity and qualified local/saved position.
                // .58 0x1403C3970 -> 0x1403EEC40 consumes the first two DWORDs as float32 XY;
                // the next is heading, not Z. The client computes height from terrain.
                var preparation = ZoneInitializationPackets.ScenePreparation(
                    mapId: locationMapId,
                    field40: BitConverter.SingleToUInt32Bits(reportedX),
                    field44: BitConverter.SingleToUInt32Bits(reportedY));
                await connection.SendAsync(preparation, cancellationToken);
                preparationSent = true;
                Log(FormattableString.Invariant($"scene preparation sent: map={locationMapId}, x={reportedX:F3}, y={reportedY:F3}, message=28745"));
            }
            return true;
        }

        var requests = ZoneInitializationPackets.RequestSequence;
        if (requests.Contains(message))
        {
            reader.End();
            if (!preparationSent || nextRequest >= requests.Count || requests[nextRequest] != message)
                throw new InvalidDataException("Out-of-order local scene initialization request.");
            var view = ReadRequestAssetView();
            var initialAbilities = message == 34542
                ? skillCatalog?.GetLevelAbilities(view.Profile) ?? InitialPlayerAbilities.LocalBaseline : null;
            var response = message switch
            {
                49132 => ZoneCharacterPackets.State(character, view.Profile),
                44875 => ZoneCharacterPackets.ExtendedProperties(view.Profile),
                34542 => InventoryPackets.EquipmentState(view.Inventory, inventory.GetDefinition,
                    initialAbilities!),
                2202 or 18883 or 46055 => AuxiliaryInventoryPackets.ForRequest(message),
                42145 => InventoryPackets.FinalState(view.Inventory, inventory.GetDefinition),
                HotbarPackets.InitialRequestMessage => HotbarPackets.Initial(hotbarStore?.Get(character.AccountId, character.Id) ?? []),
                _ => ZoneInitializationPackets.ForRequest(message)
            };
            await connection.SendAsync(response, cancellationToken);
            if (message == 34542)
            {
                registeredSkills = initialAbilities!.ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
                Log($"initial learned skills sent: class={profile.ClassMask}, level={profile.Level}, entries=" +
                    string.Join(',', initialAbilities!.Select(a => $"{a.SkillId}/{a.RawValue}")));
            }
            nextRequest++;
            Log($"scene initialization {nextRequest}/{requests.Count}: {message} -> {ZoneInitializationPackets.ResponseMessage(message)}");
            return true;
        }

        if (message == 15433)
        {
            reader.End();
            if (nextRequest != requests.Count)
                throw new InvalidDataException("Scene ready arrived before player initialization completed.");
            if (!migrationSent)
            {
                // The official .58 ready transition clears the transient input block before migration.
                // Keeping the captured loading flags here blocks both movement and camera input.
                var readyFlags = profile.ActorFlags & ~(ActorStatePackets.LoadingInputBlockedFlag | ActorStatePackets.InCombatFlag);
                await connection.SendAsync(ActorStatePackets.ControlFlags(checked((uint)character.Id), readyFlags), cancellationToken);
                // Main ItemMall checks this separate runtime vector before sending any World queries.
                // Official .58 sends it after ready and before derived stats/migration.
                await connection.SendAsync(ItemMallPackets.InitializationState(), cancellationToken);
                // Official .58 sends this own-player update after creation and before MigrationDone.
                await PublishPlayerDerivedSnapshotAsync(connection, checked((uint)character.Id), profile, cancellationToken);
                if (adventureRoad is not null) await SendAdventureRoadAsync(connection, cancellationToken);
                if (weaponExpert is not null) await SendWeaponExpertAsync(connection, cancellationToken);
                await SendFashionAbilitiesAsync(connection, cancellationToken);
                await PublishPassiveAttributeSnapshotAsync(connection, cancellationToken);
                if (statPoints is not null) await SendStatPointsAsync(connection, cancellationToken);
                await connection.SendAsync(ZonePackets.MigrationDone(), cancellationToken);
                migrationSent = true;
                Log($"client scene-ready request=15433; control flags=63709/0x{readyFlags:X8}, mall state=34943, derived stats=8825 and migration=55735 sent");
                // Player/UI now exists. Send only the surviving effects, with remaining time;
                // offline recovery has already reconciled before initial HP was constructed.
                if (itemUse is not null) await AdvanceRecoveryAsync(connection, ServerNow(), cancellationToken);
                if (scene is not null) await scene.StartAsync(connection, cancellationToken);
                if (questServices is not null)
                {
                    var initialQuests = await SendQuestSnapshotAsync(connection, cancellationToken);
                    foreach (var savedQuest in initialQuests.Progress
                        .Where(p => p.MissionId <= ushort.MaxValue))
                        await SendQuestProgressSnapshotAsync(savedQuest, initialQuests, connection, cancellationToken);
                }
                // The same serialized reconciliation tick also cancels a prepared
                // menu exit if an incoming attack starts, including without item use.
                recoveryShutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                recoveryTicking = CharacterCommandExecution.StartDetached(() => TickRecoveryAsync(connection, recoveryShutdown.Token));
            }
            return true;
        }

        if (message == HotbarPackets.UpdateMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Hotbar update arrived before scene ready.");
            var request = HotbarPackets.ParseUpdate(reader);
            if (hotbarStore is null) return false;
            hotbarStore.Save(character.AccountId, character.Id, request);
            Log($"hotbar slot committed: bar={request.Bar}, slot={request.Slot}, value=0x{request.Value:X16}");
            return true;
        }

        if (message == InventoryRequests.OrganizeMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Inventory organization before scene readiness.");
            await HandleInventoryOrganizationAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message is InventoryRequests.MoveMessage or InventoryRequests.SplitMessage or InventoryRequests.DiscardMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Inventory operation arrived before scene ready.");
            await HandleInventoryAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (message == StrengtheningPackets.RequestMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Strengthening arrived before scene ready.");
            await HandleStrengtheningAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message is ItemUseRequests.NormalMessage or ItemUseRequests.BatchMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Item use arrived before scene ready.");
            await HandleItemUseAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (EidolonRequests.IsMessage(message))
        {
            if (!migrationSent) throw new InvalidDataException("Eidolon operation arrived before scene ready.");
            var detail = EidolonRequests.Describe(message, reader);
            // S synchronization and the generic request's field-to-command mapping are unverified.
            // Never mutate the draft store on the basis of these raw fields.
            await connection.SendAsync(RequestFailurePackets.Failure(message), cancellationToken);
            Log($"eidolon/generic request {message}: {detail}; native adapter unavailable, no mutation");
            return true;
        }
        if (message == QuestPackets.OperationMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Task operation arrived before scene ready.");
            await HandleQuestOperationAsync(reader, connection, cancellationToken);
            return true;
        }
        if (message is NpcInteractionPackets.InteractMessage or NpcInteractionPackets.SelectMessage)
        {
            if (!migrationSent) throw new InvalidDataException("NPC interaction arrived before scene ready.");
            await HandleNpcInteractionAsync(message, reader, connection, cancellationToken);
            return true;
        }
        if (message == NpcInteractionPackets.BuyMessage)
        {
            if (!migrationSent) throw new InvalidDataException("Shop purchase arrived before scene ready.");
            await HandleNpcShopPurchaseAsync(reader, connection, cancellationToken);
            return true;
        }
        return false;
    }

    private async Task HandleNpcInteractionAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        if (message == NpcInteractionPackets.InteractMessage)
        {
            var actorId = NpcInteractionPackets.ReadActor(reader);
            npcInteraction.Clear();
            npcShopContext = null;
            if (actorId == 0 && questServices is not null)
            {
                // .58 S19722 close -> NpcTalkWnd UI1002/211 clears mission+768
                // and restores interaction+791. A task-card's trailing actor0
                // must not reset the mission just installed by S14457/UI87.
                // QuestWnd's actual local close already emits NPC UI211.
                if (questWindow is not null)
                {
                    Log("NPC interaction context cleared: actor=0; active task window retained without native close reply");
                    return;
                }
                await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), cancellationToken);
                Log("NPC interaction context closed: actor=0; no active task window, native dialogue reset");
                return;
            }
            questWindow = null;
            var actor = await GetTalkingTargetAsync(actorId, null, cancellationToken);
            if (actor is not null) await CreditNpcQuestTalkAsync(actor, connection, cancellationToken);
            if (actor is not null && await TryOpenNpcQuestItemTransferAsync(actor, connection, cancellationToken)) return;
            if (actor is not null && await TryOpenNpcQuestAsync(actor, connection, cancellationToken)) return;
            var definition = actor is null ? null : npcInteractionCatalog?.GetDialogue(actor.BiologyId);
            if (definition is null)
            {
                await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), cancellationToken);
                Log($"NPC interaction rejected: actor=0x{actorId:X8}; current live visible nearby type3 NPC/dialogue required");
                return;
            }
            npcInteraction.Open(actorId, definition);
            await connection.SendAsync(NpcInteractionPackets.Dialogue(definition.BiologyId,
                definition.GreetingDialogueId, definition.Options), cancellationToken);
            Log($"NPC dialogue opened: actor=0x{actorId:X8}, biology={definition.BiologyId}, dialogue={definition.GreetingDialogueId}, options={definition.Options.Count}, deferred scripts={definition.Issues.Count}");
            return;
        }

        var index = NpcInteractionPackets.ReadSelection(reader);
        npcShopContext = null;
        var context = npcInteraction.Take();
        if (index == ushort.MaxValue || context is null || index >= context.Definition.Options.Count
            || await GetTalkingTargetAsync(context.ActorId, context.Definition.BiologyId, cancellationToken) is null)
        {
            await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), cancellationToken);
            Log($"NPC selection closed/rejected: index={index}; no reusable server menu or target is no longer authorized");
            return;
        }
        var option = context.Definition.Options[index];
        if (option.Kind == NpcDialogueActionKind.QuestItemTransfer)
        {
            await SelectNpcQuestItemTransferAsync(context, option, connection, cancellationToken);
            return;
        }
        if (option.Kind == NpcDialogueActionKind.Shop)
        {
            if (scene is null || !sharedScene.TryCreateNpcShopContext(sceneLease, context.ActorId,
                context.Definition.BiologyId, await scene.IsVisibleAsync(context.ActorId, cancellationToken),
                option, out npcShopContext))
            {
                await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), cancellationToken);
                return;
            }
            await connection.SendAsync(NpcInteractionPackets.CloseDialogue(), cancellationToken);
            await connection.SendAsync(NpcInteractionPackets.EnterShop(context.Definition.BiologyId, option), cancellationToken);
            Log($"NPC shop opened: biology={context.Definition.BiologyId}, server menu index={index}, store={option.StoreId}, type={option.ShopType}");
        }
        else
        {
            await connection.SendAsync(NpcInteractionPackets.Dialogue(context.Definition.BiologyId,
                option.NextDialogueId, []), cancellationToken);
            Log($"NPC dialogue selected: biology={context.Definition.BiologyId}, server menu index={index}, dialogue={option.NextDialogueId}");
        }
    }

    private async Task HandleNpcShopPurchaseAsync(PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var request = NpcInteractionPackets.ReadBuy(reader);
        try
        {
            if (npcShopPurchases is null || npcShopContext is null || scene is null)
                throw new NpcShopPurchaseException(NpcShopPurchaseError.InvalidContext);
            var context = npcShopContext;
            var visible = await scene.IsVisibleAsync(context.ActorId, cancellationToken);
            var visibleComplete = Stopwatch.GetTimestamp();
            NpcShopPurchaseReceipt receipt;
            if (progress.DatabasePath.Assets is { } assets)
            {
                var liveHp = sharedScene.AdmitNpcShopPurchase(context, visible);
                receipt = assets.Purchase(character.AccountId, character.Id,
                    (state, allocate) => npcShopPurchases.Preview(state, character.Id, context, request, liveHp, allocate));
            }
            else
            {
                // Compatibility fallback also releases the scene gate before PG.
                sharedScene.AdmitNpcShopPurchase(context, visible);
                receipt = npcShopPurchases.Purchase(character.AccountId, character.Id, context, request);
            }
            var businessComplete = Stopwatch.GetTimestamp();
            snapshot = receipt.After;
            UpdatePublishedProfile(current => current with { ExtendedProperties = receipt.Profile.ExtendedProperties,
                GuildMemberCurrency = receipt.Profile.GuildMemberCurrency });
            var updates = InventoryStatePublisher.Prepare(receipt.Before, snapshot, inventory.GetDefinition);
            var encodingComplete = Stopwatch.GetTimestamp();
            await InventoryStatePublisher.PublishAsync(connection, updates, cancellationToken);
            await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, profile.ExtendedProperties.GetValueOrDefault((ushort)1), cancellationToken);
            await connection.SendAsync(NpcInteractionPackets.BuyComplete(), cancellationToken);
            Log(FormattableString.Invariant($"shop timing: store={context.StoreId}, index={request.Index}, visibility_ms={ElapsedMs(started, visibleComplete):F3}, business_ms={ElapsedMs(visibleComplete, businessComplete):F3}, encode_ms={ElapsedMs(businessComplete, encodingComplete):F3}, send_ms={ElapsedMs(encodingComplete):F3}, total_ms={ElapsedMs(started):F3}"));
            Log($"shop purchase accepted: store={context.StoreId}, item={receipt.TemplateId}, quantity={receipt.Quantity}, gold={receipt.GoldSpent}, deferred={progress.DatabasePath.Assets is not null}, responses=17962/30580/49136");
        }
        catch (NpcShopPurchaseException error)
        {
            var storeId = npcShopContext?.StoreId;
            if (error.Error == NpcShopPurchaseError.InvalidContext) npcShopContext = null;
            await connection.SendAsync(RequestFailurePackets.Failure(NpcInteractionPackets.BuyMessage), cancellationToken);
            Log($"shop purchase refused by business check: {error.Error}; store={storeId}, index={request.Index}, number={request.Number}, mode={request.Mode}; transaction unchanged");
        }
        catch (CharacterAssetUnavailableException error)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(NpcInteractionPackets.BuyMessage), cancellationToken);
            Log($"shop purchase paused by bounded asset admission: {error.Message}");
        }
    }

    private async Task<SharedSceneActor?> GetTalkingTargetAsync(uint actorId, uint? expectedBiologyId,
        CancellationToken cancellationToken)
    {
        if (scene is null || !await scene.IsVisibleAsync(actorId, cancellationToken)
            || !sharedScene.TrySnapshot(sceneLease, out var observation)) return null;
        return NpcInteractionState.ValidateTarget(observation, actorId, visible: true, expectedBiologyId);
    }

    private async Task HandleInventoryAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var before = snapshot;
        snapshot = before;
        InventoryMoveRequest? move = null;
        InventorySplitRequest? split = null;
        InventoryDiscardRequest? discard = null;
        if (message == InventoryRequests.MoveMessage) move = InventoryRequests.ParseMove(reader);
        else if (message == InventoryRequests.SplitMessage) split = InventoryRequests.ParseSplit(reader);
        else discard = InventoryRequests.ParseDiscard(reader);
        var addresses = move is not null ? new[] { move.Source, move.Target } :
            split is not null ? [split.Source, split.Target] : [discard!.Source];
        var success = false;
        InventoryOperationException? inventoryFailure = null;
        var mayChangeEquipment = addresses.Any(address => address.Kind == (ushort)InventoryContainerKind.Equipment);
        PlayerWeaponResourceReceipt? equipmentReceipt = null;
        bool? equipmentScenePublished = null;
        InventoryMoveResult ExecuteMove(Func<WeaponAttributePercentages?, bool, Func<CharacterInitialProfile, uint>?,
            Action<CharacterInitialProfile, Action>?, InventoryMoveResult> mutation)
        {
            if (!mayChangeEquipment || weaponResources is null) return mutation(null, false, null, null);
            var moved = ExecuteInventoryEquipmentMutation((percentages, hp, commit) => mutation(percentages, true, hp, commit), out var published);
            equipmentScenePublished = published;
            return moved;
        }
        if (mayChangeEquipment) Interlocked.Increment(ref combatEquipmentMutations);
        try
        {
            if (move is not null)
            {
                // Equipment slotFFFF is auto-equip; bag groupFFFF+slotFFFF is auto-unequip.
                // Resolve in the current owner proposal, then ACK the actual group/slot.
                var automaticUnequip = move.Target.Kind == (ushort)InventoryContainerKind.Bag &&
                    move.Target.Group == ushort.MaxValue && move.Target.Slot == ushort.MaxValue;
                var resolved = ExecuteMove((percentages, requireReceipt, hp, commit) => inventory.MoveResolved(character.AccountId, character.Id,
                    current => (Map(current, move.Source), automaticUnequip ? default : Map(current, move.Target)),
                    automaticUnequip, attributes: weaponResources, healthProjection: hp,
                    activeAttributePercentages: percentages, requireEquipmentReceipt: requireReceipt, commitMemory: commit));
                before = resolved.Before!;
                equipmentReceipt = resolved.EquipmentReceipt;
                snapshot = resolved.Snapshot;
                var targetContainer = snapshot.Containers.Single(value => value.Id == resolved.Target.ContainerId);
                move = move with { Target = new((ushort)targetContainer.Kind, targetContainer.GroupId, resolved.Target.Slot) };
            }
            else if (split is not null)
            {
                if (split.Quantity == 0) throw new InventoryOperationException(InventoryError.InvalidQuantity);
                var resolved = ExecuteMove((percentages, requireReceipt, hp, commit) => inventory.MoveResolved(character.AccountId, character.Id,
                    current => (Map(current, split.Source), Map(current, split.Target)), false, split.Quantity,
                    weaponResources, hp, percentages, requireReceipt, commit));
                before = resolved.Before!;
                snapshot = resolved.Snapshot;
                equipmentReceipt = resolved.EquipmentReceipt;
            }
            else
            {
                before = snapshot = ReadInventoryOperationSnapshot();
                snapshot = inventory.Discard(character.AccountId, character.Id, Map(discard!.Source), discard.Quantity);
            }
            success = true;
        }
        catch (Exception error) when (error is InventoryOperationException or CharacterAssetUnavailableException or InvalidDataException)
        {
            Log($"inventory {message} rejected: {error.Message}");
            inventoryFailure = error as InventoryOperationException;
            if (progress.DatabasePath.Assets is { } assets)
            {
                if (assets.TryRead(character.AccountId, character.Id, out var memory)) snapshot = memory!.Inventory;
            }
            else snapshot = inventory.Get(character.AccountId, character.Id);
        }
        finally { if (mayChangeEquipment) Interlocked.Decrement(ref combatEquipmentMutations); }
        var businessComplete = Stopwatch.GetTimestamp();
        // The client's move ACK performs its own local swap/merge. Authoritative updates follow it.
        if (move is not null)
            await connection.SendAsync(InventoryPackets.MoveReply(move, success), cancellationToken);
        var ackComplete = Stopwatch.GetTimestamp();
        var equipmentChanged = success && !CombatEquipment(before).SequenceEqual(CombatEquipment(snapshot));
        var updatesComplete = ackComplete;
        var refreshMs = 0d;
        if (success)
        {
            await InventoryStatePublisher.PublishAsync(connection, before, snapshot, inventory.GetDefinition, cancellationToken);
            updatesComplete = Stopwatch.GetTimestamp();
            if (equipmentChanged)
            {
                if (equipmentScenePublished is { } published)
                {
                    if (published) await PublishWeaponReceiptAsync(equipmentReceipt! with
                        { Before = snapshot, After = snapshot }, connection, cancellationToken);
                }
                else await RefreshWeaponAttributesAsync(connection, cancellationToken, equipmentReceipt);
                refreshMs = ElapsedMs(updatesComplete);
            }
            await RefreshQuestGoalsAsync(connection, cancellationToken);
        }
        else
        {
            foreach (var address in addresses.Distinct())
            {
                var container = snapshot.Containers.SingleOrDefault(c => (ushort)c.Kind == address.Kind && c.GroupId == address.Group);
                if (container is null || address.Slot >= container.Capacity) continue;
                var item = snapshot.Items.SingleOrDefault(i => i.ContainerId == container.Id && i.Slot == address.Slot);
                await connection.SendAsync(InventoryPackets.SlotUpdate(address, item, inventory.GetDefinition), cancellationToken);
            }
            await connection.SendAsync(InventoryPackets.RejectionNotice(inventoryFailure), cancellationToken);
            updatesComplete = Stopwatch.GetTimestamp();
        }
        Log(FormattableString.Invariant($"inventory timing: message={message}, success={success}, equipment_changed={equipmentChanged}, business_ms={ElapsedMs(started, businessComplete):F3}, ack_ms={ElapsedMs(businessComplete, ackComplete):F3}, updates_ms={ElapsedMs(ackComplete, updatesComplete):F3}, refresh_ms={refreshMs:F3}, total_ms={ElapsedMs(started):F3}"));
        if (success) Log($"inventory {message} committed; occupied slots={snapshot.Items.Count}");
    }

    private InventorySlot Map(InventoryAddress address) => Map(snapshot, address);

    private InventorySnapshot ReadInventoryOperationSnapshot()
    {
        if (progress.DatabasePath.Assets is not { } assets) return inventory.Get(character.AccountId, character.Id);
        return assets.TryRead(character.AccountId, character.Id, out var memory) ? memory!.Inventory
            : throw new CharacterAssetUnavailableException("Inventory memory owner is unavailable.");
    }

    private static InventorySlot Map(InventorySnapshot current, InventoryAddress address)
    {
        var container = current.Containers.SingleOrDefault(c => (ushort)c.Kind == address.Kind && c.GroupId == address.Group)
            ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
        return new InventorySlot(container.Id, address.Slot);
    }

    private async Task HandleStrengtheningAsync(PacketReader reader, IGameConnection connection, CancellationToken cancellationToken)
    {
        StrengtheningRequest request;
        try { request = StrengtheningPackets.Parse(reader); }
        catch (InvalidDataException)
        {
            await connection.SendAsync(StrengtheningPackets.Rejected(), cancellationToken);
            Log("strengthening rejected: malformed packet; no consumption");
            return;
        }
        try
        {
            if (strengthening is null || !StrengtheningPackets.Supported(request))
                throw new StrengtheningOperationException(StrengtheningError.InvalidRequest);
            var result = ExecuteStrengtheningMutation(request, out var scenePublished);
            // Result UI reads the selected item immediately. Publish authoritative inventory
            // BEFORE the result callback, unlike the move ACK which locally swaps slots.
            await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, cancellationToken);
            await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, profile.ExtendedProperties[(ushort)1], cancellationToken);
            await connection.SendAsync(StrengtheningPackets.Result(result), cancellationToken);
            if (scenePublished && result.EquipmentReceipt is { } equipment)
                await PublishWeaponReceiptAsync(equipment with { Before = result.After, After = result.After }, connection, cancellationToken);
            Log($"strengthening accepted: instance={result.Equipment.InstanceId}, level={result.Equipment.StrengthLevel}, potential={result.Equipment.StrengthPotential}, attempts={result.Attempts}, promotions={result.Promotions}, gold={result.GoldSpent}, policy={result.ConfigurationRevision}, deferred={progress.DatabasePath.Assets is not null}");
        }
        catch (Exception error) when (error is StrengtheningOperationException or InventoryOperationException or CharacterAssetUnavailableException)
        {
            if (progress.DatabasePath.Assets is not { } assets)
                snapshot = inventory.Get(character.AccountId, character.Id);
            else if (assets.TryRead(character.AccountId, character.Id, out var current)) snapshot = current!.Inventory;
            await connection.SendAsync(StrengtheningPackets.Rejected(request.Kind), cancellationToken);
            Log($"strengthening rejected: {error.Message}; no consumption");
        }
    }

    private async Task HandleOrdinaryAttackAsync(OrdinaryAttackRequest request, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        // Current mode2 can carry zero or the previous command target. It cancels
        // this lease's pending cuts; it never chooses another player's plan.
        if (request.Mode == 2)
        {
            sharedScene.CancelPlayerOrdinaryAttack(sceneLease);
            Log($"ordinary attack canceled: target=0x{request.TargetActorId:X8}");
            return;
        }
        if (!sharedScene.TrySnapshot(sceneLease, out var source) || !source.Player.IsAlive)
        {
            await connection.SendAsync(RequestFailurePackets.Failure(CombatRequests.OrdinaryAttackMessage), cancellationToken);
            Log("ordinary attack refused: reason=source-dead-or-lease-unavailable");
            return;
        }
        string? reason = request.Mode != 0 ? "unmapped-ordinary-mode" :
            playerCombatCatalog is null ? "ordinary-catalog-unavailable" : null;
        if (reason is null)
        {
            // Recovery is an independent owner/scene maintenance command. A
            // combat request never borrows its asset mutation as a prerequisite.
            if (scene is null || !await scene.IsVisibleAsync(request.TargetActorId, cancellationToken)
                || !sharedScene.TryGetBiologyCombatTarget(sceneLease, request.TargetActorId, out var target))
                reason = "target-not-live-visible-biology";
            else if (!TryGetBiologyProfile(target!.Actor.BiologyId, out var targetProfile))
                reason = "biology-combat-attributes-unavailable";
            else if (targetProfile.BodyRadius is not { } targetBodyRadius)
                reason = "biology-combat-body-bounds-unavailable";
            else if (weaponResources is not null && !CombatEquipmentIsCurrent())
                reason = "source-equipment-effects-not-qualified";
            else
            {
                var furyPercent = sharedScene.PlayerFuryAttackPercent(sceneLease);
                var equipment = weaponResources is null ? null : ReadCombatEquipment(furyPercent);
                MainWeaponCombatCapability? weapon = null;
                PlayerUnarmedCombatCapability? unarmed = null;
                ScenePlayerOrdinaryAttackProfile? attackProfile;
                string? weaponQualificationReason = null;
                weapon = equipment?.Capability;
                unarmed = equipment?.UnarmedCapability;
                var hasWeapon = weapon is not null;
                var hasUnarmed = !hasWeapon && unarmed is not null;
                var created = hasWeapon ? playerCombatCatalog!.TryCreateQualified(profile, character.Appearance,
                        weapon!.Attacker, weapon.SourceCache, weapon.ActionId, weapon.EffectiveBaseRange,
                        playerCombatRadius, targetBodyRadius, out attackProfile, out reason)
                    : hasUnarmed ? playerCombatCatalog!.TryCreateQualified(profile, character.Appearance,
                        unarmed!.Attacker, unarmed.SourceCache, unarmed.ActionId, unarmed.EffectiveBaseRange,
                        playerCombatRadius, targetBodyRadius, out attackProfile, out reason)
                    : playerCombatCatalog!.TryCreate(profile, character.Appearance, snapshot,
                        playerCombatRadius, targetBodyRadius, out attackProfile, out reason);
                if (!created && !hasWeapon && weaponQualificationReason is not null)
                    reason = weaponQualificationReason;
                if (created)
                {
                    PlayerWeaponResourceReceipt? resources = null;
                    var error = sharedScene.TryBeginPlayerOrdinaryAttack(sceneLease, target,
                        targetProfile.Attributes, attackProfile!, () =>
                        {
                            if (weapon is null)
                            {
                                if (unarmed is not null && weaponResources is not null)
                                {
                                    try
                                    {
                                        if (!CombatEquipmentIsCurrent()) return new(false, Detail: "source-equipment-changed");
                                        resources = PlayerWeaponResourceStore.ProjectSnapshotHealth(equipment!, ProjectRuntimeHp);
                                    }
                                    catch (InvalidDataException error) { return new(false, Detail: error.Message); }
                                    return new(true, resources.Profile, Attacker: resources.UnarmedCapability!.Attacker,
                                        SourceCache: resources.UnarmedCapability.SourceCache);
                                }
                                return ClientPlayerOrdinaryCombatCatalog.CommitNoMainWeaponResources(
                                    snapshot);
                            }
                            if (weaponResources is null) return new(false, Detail: "weapon-resource-adapter-unavailable");
                            try
                            {
                                if (!CombatEquipmentIsCurrent()) return new(false, Detail: "source-equipment-changed");
                                resources = PlayerWeaponResourceStore.ProjectSnapshotHealth(equipment!, ProjectRuntimeHp);
                            }
                            catch (Exception error) when (error is InvalidDataException or CharacterAssetUnavailableException)
                            { return new(false, Detail: error.Message); }
                            return new(true, resources.Profile, Attacker: resources.Capability!.Attacker,
                                SourceCache: resources.Capability.SourceCache);
                        }, out var plan, weapon is null ? null : () =>
                        {
                            try
                            {
                                if (!CombatEquipmentIsCurrent()) return new(false, Detail: "source-equipment-changed");
                                resources = weaponResources!.CommitSnapshotWear(character.AccountId, character.Id,
                                    equipment!, resourceRandom, FuryPercentages(furyPercent), false, null, ProjectRuntimeHp);
                                if (resources.DurabilityChanged || resources.AttributesChanged) RememberCombatEquipment(resources);
                            }
                            catch (Exception error) when (error is InvalidDataException or CharacterAssetUnavailableException)
                            { return new(false, Detail: error.Message); }
                            return new(true, resources.Profile, Attacker: resources.Capability!.Attacker,
                                SourceCache: resources.Capability.SourceCache);
                        });
                    if (resources is not null) await PublishWeaponReceiptAsync(resources, connection, cancellationToken);
                    if (error is null)
                    {
                        if (scene is null || !await scene.RefreshAsync(connection, cancellationToken))
                            throw new InvalidDataException("The shared scene player lease is no longer active.");
                        Log(plan is null ? $"ordinary attack effect resolved: target=0x{request.TargetActorId:X8}, target died before base attack"
                            : $"ordinary attack started: target=0x{request.TargetActorId:X8}, action={plan.ActionId}, cuts={plan.Deadlines.Count}, result={plan.Result.Outcome}");
                        return;
                    }
                    reason = error.Value.ToString();
                }
            }
        }
        await connection.SendAsync(RequestFailurePackets.Failure(CombatRequests.OrdinaryAttackMessage), cancellationToken);
        Log($"ordinary attack refused: target=0x{request.TargetActorId:X8}, mode={request.Mode}, reason={reason}");
    }

    private async Task HandleTargetedSkillAsync(TargetedSkillRequest request, IGameConnection connection,
        CancellationToken cancellationToken, bool centered = false)
    {
        if (!sharedScene.TrySnapshot(sceneLease, out var source) || !source.Player.IsAlive)
        {
            await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
            Log($"targeted skill refused: skill={request.SkillId}, reason=source-dead-or-lease-unavailable");
            return;
        }
        if (sharedScene.ContinuePlayerSkillKeeping(sceneLease, request.SkillId, request.TargetActorId, out var retainsNativeLoop))
        {
            if (!retainsNativeLoop) await connection.SendAsync(SkillCastPackets.InstantStart(request.SkillId), cancellationToken);
            if (scene is not null) await scene.RefreshAsync(connection, cancellationToken);
            Log($"skill keeping input retained: skill={request.SkillId}, target=0x{request.TargetActorId:X8}");
            return;
        }
        sharedScene.StopPlayerSkillKeepingForDifferentSkill(sceneLease, request.SkillId, request.TargetActorId);
        if (skillCatalog?.Gathering.Get(request.SkillId) is { } gathering)
        {
            await HandleGatherAsync(request, gathering, connection, cancellationToken); return;
        }
        string? reason = "target-skill-services-unavailable";
        if (targetSkills is not null && skillCatalog is not null && mainWeaponCatalog is not null && weaponResources is not null)
        {
            var percent = sharedScene.PlayerFuryAttackPercent(sceneLease);
            // This is the same server registration snapshot sent in S4480,
            // never a client-provided rank or a re-grant during every cast.
            var learning = skillCatalog.AssessLearning(request.SkillId,
                new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills));
            if (!PlayerSkillExecutionAdapter.TryAssessBookVoidLearning(sharedScene, sceneLease, targetSkills,
                skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                ref learning, out reason)) goto RefusedSkill;
            if (!PlayerSkillExecutionAdapter.TryAssessLanceLearning(sharedScene, sceneLease, targetSkills,
                skillCatalog, request.SkillId, new(profile.Level, profile.ClassMask, profile.SecondaryClassMask, registeredSkills),
                ref learning, out reason)) goto RefusedSkill;
            var furyDelta = 0;
            var holyBurst = false;
            SceneBiologyCombatTarget? target = null;
            SceneBiologyPlayerCombatProfile? targetProfile = null;
            float targetBodyRadius = 0;
            SceneKnownEnchantState? targetEffects = SceneKnownEnchantState.KnownEmpty;
            if (!learning.MeetsKnownConditions) reason = $"skill-learning-{learning.Status}";
            else if (profile.ClassMask == 4 && !sharedScene.PlayerFuryQualified(sceneLease)) reason = "fury-effect-owner-not-qualified";
            else if (!CombatEquipmentIsCurrent()) reason = "source-equipment-effects-not-qualified";
            else if (!centered && (scene is null || !await scene.IsVisibleAsync(request.TargetActorId, cancellationToken)
                || !sharedScene.TryGetBiologyCombatTarget(sceneLease, request.TargetActorId, out target)))
                reason = "target-not-live-visible-biology";
            else if (!centered && !TryGetBiologyProfile(target!.Actor.BiologyId, out targetProfile))
                reason = "biology-combat-attributes-unavailable";
            else if (!centered && (targetProfile!.BodyRadius is not { } bounds || (targetBodyRadius = bounds) < 0))
                reason = "biology-combat-body-bounds-unavailable";
            else if (!TryQualifyRegisteredSkillFormulaModifiers(learning.Definition!, out var formulaModifiers, out var formulaSource, out var sourceQualification, out reason)) { }
            else if (targetSkills.Definitions.GetRegistered(request.SkillId, learning, formulaModifiers, out reason) is not { Presentation: not null } definition)
                reason ??= "skill-result-or-area-consumer-unavailable";
            else if (!TryApplyPassiveSkillEffects(definition, out definition, out reason)) { }
            else if (centered != (definition.TargetMode <= 3)) reason = "skill-request-target-mode-mismatch";
            else if (!TrySelectHolySwordVariant(request.SkillId, request.Field24, definition, out definition, out holyBurst, out reason)) { }
            else if (ReadCombatEquipment(percent).Capability is not { } weapon
                || !weapon.MeetsSkillWeapon(definition.WeaponMask, profile.Level))
                reason ??= "skill-weapon-requirements";
            else if (!centered && (!sharedScene.TryGetBiologyEnchantState(sceneLease, target!, out targetEffects)
                || !targetSkills.Effects.TryQualifyOrdinarySpellTarget(targetEffects!, out reason,
                    sharedScene.ReadCombatAttributes(new(target!.Actor.ActorId, target.Incarnation)))))
                reason ??= "target-enchant-state-unavailable";
            else if (!TryQualifySkillResource(targetSkills.Variables.GetForDefinition(definition), definition,
                out furyDelta, out reason)) { }
            else if (!ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var castGateTenths, out reason)) { }
            else if (targetSkills.Timing.TryCreateQualified(weapon, character.Appearance,
                definition with { CooldownTenths = PlayerSkillMacroTiming.InitialCooldown(definition.CooldownTenths,
                    definition.SpellGroup, sharedScene.ReadPlayerAttributes(sceneLease)!, definition.DefinitionFlags) },
                playerCombatRadius, targetBodyRadius,
                new(sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.RecoveryRateExtra,
                    sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.SpellModifier(10, definition.SpellGroup),
                    castGateTenths,
                    "Qualified normal source: no registered cooldown modifier or group10; current col10 + V15 actor gate")
                {
                    ProfessionPreparationQualified = definition.RawFields[31] is "8" or "34" || (definition.DefinitionFlags & 0x400000000UL) != 0,
                    QualifiedFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var requiredForm)
                        && requiredForm != 0 && (sharedScene.ReadPlayerFormFlags(sceneLease) & requiredForm) != 0 ? requiredForm : (ushort)0,
                    QualifiedCastItem = uint.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var requiredItem)
                        && requiredItem != 0 && inventory.GetDefinition(requiredItem) is not null ? requiredItem : 0,
                    ContinuousPursuitQualified = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program
                        is { Gaps.Count: 0 } root && root.Definition.Macros.Any(m => m.Kind == 1813))
                },
                out var skillProfile, out reason))
            {
                skillProfile = skillProfile with
                {
                    ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition),
                    FormulaSourceState = formulaSource
                };
            var professionVariables = targetSkills.Variables.GetForDefinition(definition);
            if (!PlayerSkillExecutionAdapter.TryAttachBookVoid(sharedScene, sceneLease, targetSkills,
                skillProfile, out skillProfile, out reason)) goto RefusedSkill;
            if (!PlayerSkillExecutionAdapter.TryAttachLance(sharedScene, sceneLease, targetSkills,
                skillProfile, out skillProfile, out reason)) goto RefusedSkill;
            if (!PlayerSkillExecutionAdapter.TryAttachCasterEffects(sharedScene, sceneLease, profile, targetSkills,
                skillProfile, out skillProfile, out reason)) goto RefusedSkill;
                if (professionVariables?.DefinitionSelectorRaw == 9)
                    skillProfile = skillProfile with
                    {
                        ShurikenCost = professionVariables.First(0)!.Value,
                        ShurikenPartnerEffect = checked((uint)professionVariables.First(1)!.Value),
                        ShurikenPartnerDuration = professionVariables.First(2) is > 0 and var duration ? duration : -1,
                        ShurikenPartnerOriginalCaster = professionVariables.First(3) == 1
                    };
                if ((definition.WeaponMask & 1024) != 0)
                {
                    if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var tachiRuntime, out _))
                    { reason = "tachi-cast-resource-runtime-unavailable"; goto RefusedSkill; }
                    skillProfile = skillProfile with { ProfessionRuntime = tachiRuntime,
                        GrudgeDelta = professionVariables?.DefinitionSelectorRaw == 7 ? professionVariables.First(0)!.Value : 0,
                        RequiresGrudge = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Forms.Any(f => f.Form == 3) == true),
                        // Current Tachi family flags distinguish its burst-only root;
                        // state admission is a local candidate backed by current tooltip.
                        RequiresGrudgeBurst = (definition.DefinitionFlags & 0x10000000000UL) != 0,
                        RequiredFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var formMask) ? formMask : (ushort)0 };
                }
                if ((definition.WeaponMask & 131072) != 0)
                {
                    if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var bloodRuntime, out _))
                    { reason = "blood-energy-cast-runtime-unavailable"; goto RefusedSkill; }
                    var bloodSpell = professionVariables?.DefinitionSelectorRaw == 29 ? PlayerSkillWhipHook.Read(professionVariables) : null;
                    if (bloodSpell is not null)
                        foreach (var hit in bloodSpell.HitEffects)
                            if (targetSkills.Effects.Programs.Get(hit.EffectId).Program is not { Gaps.Count: 0 })
                            { reason = $"blood-energy-hit-effect-unavailable/{hit.EffectId}"; goto RefusedSkill; }
                    skillProfile = skillProfile with { ProfessionRuntime = bloodRuntime, BloodEnergySpell = bloodSpell,
                        RequiresBloodEnergy = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Forms.Any(f => f.Form == 8) == true),
                        RequiresBloodSouls = definition.EffectIds.Any(id => targetSkills.Effects.Programs.Get(id).Program?.Once.OfType<CandidateEffectBloodSoulCommand>().Any() == true),
                        RequiredFormMask = ushort.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredFormMaskIndex], out var bloodFormMask) ? bloodFormMask : (ushort)0 };
                }
                if (professionVariables?.DefinitionSelectorRaw is >= 33 and <= 36)
                {
                    if (!PlayerSkillExecutionAdapter.TryPrepareRuntime(sharedScene, sceneLease, targetSkills, out var starRuntime, out _)
                        || starRuntime!.ProfessionResource(new(sceneLease.ActorId, sceneLease.Token)) is not { } starResource)
                    { reason = "starball-cast-runtime-unavailable"; goto RefusedSkill; }
                    var selector = professionVariables.DefinitionSelectorRaw;
                    var releasing = selector is 35 or 36;
                    var duration = definition.RootEffects?.CandidateDurationTenths ?? 0;
                    if (releasing && (duration <= 0 || starResource.DestinyPoints == 0))
                    { reason = "starball-release-empty-resource-or-duration"; goto RefusedSkill; }
                    skillProfile = skillProfile with { ProfessionRuntime = starRuntime,
                        StarballCast = new(selector, selector == 33 ? professionVariables.First(0)!.Value : 0,
                            releasing ? starResource.DestinyPoints : 0, duration),
                        CooldownTenths = releasing ? checked(duration * 2) : skillProfile.CooldownTenths };
                    if (selector == 34 && (request.Field24 & CombatRequests.DirectReleaseFlag) == 0)
                    {
                        if (!targetSkills.Timing.TryCreatePreparation(character.Appearance, learning.Definition!, out var preparation, out reason))
                            goto RefusedSkill;
                        skillProfile = skillProfile with { Preparation = preparation,
                            HitOffsets = skillProfile.HitOffsets.Select(t => t + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray() };
                    }
                }
                if (holyBurst)
                {
                    if (!targetSkills.Timing.TryCreatePreparation(character.Appearance, learning.Definition!,
                        out var preparation, out reason)) goto RefusedSkill;
                    skillProfile = skillProfile with
                    {
                        ConsumesHolySword = true, CooldownOwnerSkillId = request.SkillId, Preparation = preparation,
                        EarlyReleaseFallbackQualified = furyDelta == 0
                            && learning.Definition!.Source!.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0"
                            && definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0",
                        HitOffsets = skillProfile.HitOffsets.Select(t => t
                            + TimeSpan.FromMilliseconds(preparation.Tenths * 100L)).ToArray()
                    };
                }
                if (definition.Damage.Attribute == 7 && centered)
                {
                    if (!PlayerSkillExecutionAdapter.TryAttachSelf(sharedScene, sceneLease, targetSkills, sourceQualification!,
                        skillProfile, out var executable, out reason)) goto RefusedSkill;
                    skillProfile = executable!;
                }
                else
                {
                    if (!PlayerSkillExecutionAdapter.TryAttach(sharedScene, sceneLease, targetSkills, weapon,
                        sourceQualification!, ReadBiologyProfiles().ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
                        skillProfile, out var executable, out reason))
                    {
                        await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
                        Log($"targeted skill refused: skill={request.SkillId}, target=0x{request.TargetActorId:X8}, reason={reason}");
                        return;
                    }
                    skillProfile = executable!;
                }
                if ((definition.DefinitionFlags & 0x400000000UL) != 0)
                {
                    ScenePlayerSkillPreparation? preparation = null;
                    if ((request.Field24 & CombatRequests.DirectReleaseFlag) == 0
                        && !targetSkills.Timing.TryCreatePreparation(character.Appearance, learning.Definition!, out preparation, out reason))
                        goto RefusedSkill;
                    if (!PlayerSkillExecutionAdapter.TryAttachCharge(sharedScene, sceneLease, targetSkills,
                        skillProfile, sourceQualification!, preparation, out skillProfile, out reason)) goto RefusedSkill;
                }
                CurrentPlayerSkillChainPolicy? chainPolicy = null;
                float areaExtent = definition.AreaShapeExtent;
                if (definition.AreaShapeMode == 9)
                {
                    if (!ClientPlayerSkillChainCatalog.TryCreate(skillProfile, out chainPolicy, out reason))
                        goto RefusedSkill;
                    areaExtent = chainPolicy!.Radius;
                }
                if (areaExtent > 0)
                    skillProfile = skillProfile with
                    {
                        Area = new ScenePlayerTargetSkillAreaPolicy(definition.AreaShapeMode == 9 ? areaExtent : Math.Max(0, areaExtent
                            + sharedScene.ReadPlayerAttributes(sceneLease)!.Modifiers.SpellModifier(12, definition.SpellGroup)),
                            ReadBiologyProfiles().ToDictionary(pair => pair.Key, pair => pair.Value.Attributes),
                            state => targetSkills.Effects.TryQualifyOrdinarySpellTarget(state, out _),
                            definition.AreaShapeMode == 9
                                ? chainPolicy!.Provenance
                                : "Impact .58 original col41 + local centered/circle policy; qualified group12=0")
                        {
                            Center = centered ? source.Player.Position : null,
                            ShapeMode = definition.AreaShapeMode, ForwardRange = definition.MaximumRange,
                            ChainLinks = chainPolicy?.Links ?? 0, ChainSpeed = chainPolicy?.Travel.Speed ?? 0,
                            ChainTravel = chainPolicy?.Travel,
                            TargetAttributesQualified = (state, frame) => targetSkills.Effects.TryQualifyOrdinarySpellTarget(state, out _, frame)
                        }
                    };
                if (!PlayerSkillExecutionAdapter.TryAttachLinked(sharedScene, sceneLease, targetSkills,
                    skillProfile, out var linkedProfile, out reason)) goto RefusedSkill;
                skillProfile = linkedProfile!;
                PlayerWeaponResourceReceipt? receipt = null;
                Func<ScenePlayerSkillResourceCommit> commitResources = () =>
                    {
                        // The scene compares its captured source state under
                        // the reservation gate; this callback must not reenter it.
                        var external = Volatile.Read(ref knownSelfEffects);
                        if (!OnlyQualifiedRecoveryEffects(external))
                            return new(false, Detail: "source-formula-modifiers-changed-before-cast");
                        if (!CombatEquipmentIsCurrent()) return new(false, Detail: "source-equipment-changed-before-cast");
                        receipt = weaponResources.CommitSnapshotSkill(character.AccountId, character.Id, ReadCombatEquipment(percent),
                            FuryPercentages(percent), definition.WeaponMask, ProjectRuntimeHp,
                            uint.TryParse(definition.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex], out var castItem) ? castItem : 0);
                        if (receipt.Capability is not { } current || current.Weapon != weapon.Weapon
                            || current.SourceCache != weapon.SourceCache
                            || !current.MeetsSkillWeapon(definition.WeaponMask, receipt.Profile.Level))
                            return new(false, Detail: "current-weapon-changed-before-cast");
                        return new(true, receipt.Profile, ClientMainWeaponCatalog.ComposeSkillAttacker(current), current.SourceCache);
                    };
                var impactAssets = progress.DatabasePath.Assets is { } assetOwner
                    ? new SceneDeferredAssetCommit<ScenePlayerSkillResourceCommit>(assetOwner, character.AccountId, character.Id) : null;
                ScenePlayerTargetSkillPlan? plan = null;
                Func<PlayerOffensiveCacheSnapshot, float, ScenePlayerSkillResourceCommit> commitImpact = (sourceCache, currentPercent) =>
                    {
                        ScenePlayerSkillResourceCommit Commit()
                        {
                            if (plan is null || !sharedScene.IsPlayerSkillResourceActionCurrent(sceneLease, plan.CastId))
                                return new(false, Detail: "first-impact-action-retired-before-resource-commit");
                            if (!CombatEquipmentIsCurrent()) return new(false, Detail: "source-equipment-changed-before-hit");
                            var equipment = ReadCombatEquipment(currentPercent);
                            if (equipment.Capability is not { } current || current.SourceCache != sourceCache
                                || current.Weapon.InstanceId != weapon.Weapon.InstanceId
                                || !current.MeetsSkillWeapon(definition.WeaponMask, equipment.Profile.Level))
                                return new(false, Detail: "first-impact-source-weapon-changed");
                            var worn = weaponResources.CommitSnapshotWear(character.AccountId, character.Id, equipment,
                                resourceRandom, FuryPercentages(currentPercent), true, definition.WeaponMask, ProjectRuntimeHp);
                            if (worn.DurabilityChanged || worn.AttributesChanged) RememberCombatEquipment(worn);
                            return new(true, worn.Profile, ClientMainWeaponCatalog.ComposeSkillAttacker(worn.Capability!),
                                worn.Capability!.SourceCache, WeaponReceipt: worn);
                        }
                        return impactAssets is not null && weaponResources.MayCommitDurability
                            && weapon.Weapon.Durability != 0 ? impactAssets.Resolve(Commit) : Commit();
                    };
                var error = centered
                    ? sharedScene.TryBeginPlayerCenteredSkill(sceneLease, skillProfile, commitResources, out plan, furyDelta,
                        definition.Damage.Attribute == 7 ? null : commitImpact)
                    : sharedScene.TryBeginPlayerTargetSkill(sceneLease, target!, targetProfile!.Attributes, skillProfile,
                        commitResources, out plan, furyDelta, commitImpact);
                // A qualified transaction may complete while the actor/target
                // changes. Publish its actual asset receipt even if the action
                // is then interrupted; never retry the committed consumption.
                if (receipt is not null) await PublishWeaponReceiptAsync(receipt, connection, cancellationToken);
                if (error is null)
                {
                    if (scene is null || !await scene.RefreshAsync(connection, cancellationToken))
                        throw new InvalidDataException("The shared scene player lease is no longer active.");
                    Log($"targeted skill started: skill={request.SkillId}, target=0x{request.TargetActorId:X8}, field24={request.Field24}, preparation={skillProfile.Preparation?.Tenths ?? 0}, cast={plan!.CastId}, action={definition.AnimationSelector}, cuts={plan.DamageSlices.Count}, areaExtent={definition.AreaShapeExtent}, cooldownTenths={skillProfile.CooldownTenths}, furyDelta={furyDelta}");
                    return;
                }
                reason = error.Value.ToString();
            }
        }
        RefusedSkill:
        await connection.SendAsync(TargetedSkillFailurePackets.Refused(request.SkillId), cancellationToken);
        Log($"targeted skill refused: skill={request.SkillId}, target=0x{request.TargetActorId:X8}, field24={request.Field24}, reason={reason}");
    }

    private bool TryQualifyRegisteredSkillFormulaModifiers(PlayerSkillDefinition skill, out CurrentPlayerSkillFormulaModifiers? modifiers,
        out SceneKnownEnchantState? sourceState, out CurrentUnmodifiedSpellSourceQualification? qualification, out string? reason)
    {
        modifiers = null;
        sourceState = null;
        qualification = null;
        reason = "source-skill-level-modifiers-unavailable";
        // The external owner remains separately qualified. The complete scene
        // snapshot may contain implemented effects whose commands provably
        // produce no level/group14/kind0 modifiers. Unknown producers require
        // their real composition. The ordered executor consumes implemented
        // element channels. Fury has its separate qualified owner.
        var external = Volatile.Read(ref knownSelfEffects);
        if (!OnlyQualifiedRecoveryEffects(external)
            || !sharedScene.TryReadCombatEnchantState(new(sceneLease.ActorId, sceneLease.Token), out var sceneState)
            || targetSkills is null
            || !targetSkills.Effects.TryQualifyUnmodifiedSpellSource(sceneState!, out var qualified, out reason,
                sharedScene.ReadPlayerAttributes(sceneLease))) return false;
        var attributes = sharedScene.ReadPlayerAttributes(sceneLease);
        if (attributes is null || !attributes.CanCalculateCombat) return false;
        var formula = qualified!.Formula with
        {
            SkillKindLevel = unchecked((short)(qualified.Formula.SkillKindLevel!.Value + attributes.Skills.Level(skill.ClassMask))),
            Provenance = qualified.Formula.Provenance + $"; compiled passive snapshot {attributes.Generation:N}/{attributes.Revision}"
        };
        qualification = qualified with { Formula = formula };
        modifiers = formula;
        sourceState = qualified.State;
        reason = null;
        return true;
    }

    private bool TryQualifySkillResource(ClientSpellVariableData? variables, CurrentTargetedSkillDefinition definition,
        out int furyDelta, out string? reason)
    {
        if (variables is { DefinitionSelectorRaw: 0 } && variables.Variables.Count == 2
            && (definition.DefinitionFlags & 0x400000000UL) != 0
            && variables.Variables.TryGetValue(2, out var half) && half.Count == 1
            && variables.Variables.TryGetValue(3, out var full) && full.Count == 1
            && half[0] is > 0 and <= ushort.MaxValue && full[0] is > 0 and <= ushort.MaxValue)
        { furyDelta = 0; reason = null; return true; }
        if (targetSkills is not null)
            return targetSkills.ProfessionHooks.TryPrepare(profile, variables,
                sharedScene.PlayerFuryQualified(sceneLease), out furyDelta, out reason);
        furyDelta = 0;
        reason = "current-skill-resource-selector-unavailable";
        return false;
    }

    private async Task RefreshWeaponAttributesAsync(IGameConnection connection, CancellationToken cancellationToken,
        PlayerWeaponResourceReceipt? committed = null)
    {
        if (weaponResources is null) return;
        try
        {
            if (!sharedScene.TryCommitPlayerEquipment(sceneLease, (_, furyPercent) =>
            {
                var result = committed is null
                    ? weaponResources.Recalculate(character.AccountId, character.Id, FuryPercentages(furyPercent), ProjectRuntimeHp)
                    : PlayerWeaponResourceStore.ProjectSnapshotHealth(
                        weaponResources.ProjectSnapshot(committed.Profile, committed.After, FuryPercentages(furyPercent)), ProjectRuntimeHp)
                        with { AttributesChanged = true };
                return new ScenePersistedHealth<PlayerWeaponResourceReceipt>(result,
                    result.Profile.CurrentHp, result.Profile.MaxHp, result.Profile);
            }, out var commit)) return;
            var receipt = commit!.Result with { Profile = commit.AppliedProfile ?? commit.Result.Profile };
            RememberCombatEquipment(receipt);
            if (!commit.ScenePublished) return;
            await PublishWeaponReceiptAsync(receipt, connection, cancellationToken);
        }
        catch (InvalidDataException error) { Log($"weapon recalculation not qualified: {error.Message}"); }
    }

    private async Task PublishWeaponReceiptAsync(PlayerWeaponResourceReceipt result, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        // A no-op cast receipt is an observation, not a new committed inventory.
        // A first hit can already have published a newer wear receipt by now.
        if (result.DurabilityChanged || result.AttributesChanged || !ReferenceEquals(result.Before, result.After))
            RememberCombatEquipment(result);
        await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, cancellationToken);
        if (result.AttributesChanged)
            await PublishPlayerDerivedSnapshotAsync(connection, checked((uint)character.Id), profile, cancellationToken);
    }

    private sealed class PlayerResourceRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int exclusiveUpperBound) => Random.Shared.Next(exclusiveUpperBound);
    }

    private async Task HandleItemUseAsync(ushort message, PacketReader reader, IGameConnection connection,
        CancellationToken cancellationToken)
    {
        var normal = message == ItemUseRequests.NormalMessage ? ItemUseRequests.ParseNormal(reader) : null;
        if (normal is not null && costumes is not null && inventory.GetDefinition(normal.TemplateId)?.ItemType == 64)
        {
            await HandleCostumeEnchantmentAsync(normal, connection, cancellationToken);
            return;
        }
        var batch = normal is null ? ItemUseRequests.ParseBatch(reader) : null;
        var memoryUse = progress.DatabasePath.Assets is not null;
        var source = normal?.Source ?? batch!.Source;
        var parameter = normal?.Parameter ?? batch!.Parameter;
        var selectionParameter = parameter.Length != 0 && itemUse?.SupportsSelectionParameter(
            normal?.TemplateId ?? batch!.TemplateId,
            batch is null ? ItemUseRequestKind.Normal : ItemUseRequestKind.Batch, parameter) == true;
        var reason = batch is not null ?
            batch.Field16 != 0 || parameter.Length != 0 && !selectionParameter ? "unsupported-batch-context" :
            itemUse is null ? "item-use-unavailable" : null :
            normal!.Parameter.Length != 0 && !selectionParameter || normal.Field56 != 0 || normal.Field58 != 0 || normal.Field60 != 0
                ? "unsupported-use-context" :
            eidolonCatalog?.GetKey(normal.TemplateId) is not null ? "eidolon-native-sync-unavailable" :
            itemUse is null ? "item-use-unavailable" : null;
        if (pendingSelfItem is not null) reason = "item-cast-already-active";
        else if (sharedScene.IsGathering(sceneLease)) reason = "gather-action-active";
        if (reason is null)
        {
            var now = ServerNow();
            // Settle the old effect before a new use can refresh the same effect ID.
            await AdvanceRecoveryAsync(connection, now, cancellationToken);
            try
            {
                snapshot = ReadInventoryOperationSnapshot();
                if (normal is not null && itemUse!.TargetTool(normal.TemplateId) is { } tool)
                {
                    await HandleTargetToolAsync(normal, tool, now, connection, cancellationToken);
                    return;
                }
                if (normal is not null && itemUse!.SelfEventItem(normal.TemplateId) is { } selfEvent)
                {
                    await BeginSelfEventItemAsync(normal, selfEvent, connection, cancellationToken);
                    return;
                }
                if (normal is not null && itemUse!.CurrencyItem(normal.TemplateId) is { CastTenths: > 0 } currency)
                {
                    await BeginCurrencyItemAsync(normal, currency, connection, cancellationToken);
                    return;
                }
                if (itemUse!.CurrencyItem(normal?.TemplateId ?? batch!.TemplateId) is not null && !SelfItemAllowed())
                    throw new ItemUseOperationException(ItemUseError.RequirementNotMet, "currency-item-use-control-unavailable");
                if (normal is not null && normal.TargetActorId != 0 && normal.TargetActorId != character.Id)
                    throw new ItemUseOperationException(ItemUseError.InvalidTarget, "unsupported-target");
                if (normal is not null && itemUse!.WeaponClassReset(normal.TemplateId) is not null)
                {
                    await HandleWeaponClassResetAsync(normal, now, connection, cancellationToken);
                    return;
                }
                ItemUseExecutionResult result;
                if (memoryUse)
                    result = ExecuteMemoryItemUse(source, normal?.TemplateId ?? batch!.TemplateId,
                        batch?.Quantity ?? 1, now, batch is null ? ItemUseRequestKind.Normal : ItemUseRequestKind.Batch, parameter);
                else
                {
                    if (!sharedScene.TryCommitPlayerHealth(sceneLease, actor =>
                    {
                        if (actor.CurrentHp == 0) throw new ItemUseOperationException(ItemUseError.Dead);
                        var used = itemUse!.Execute(character.AccountId, character.Id, Map(source),
                            normal?.TemplateId ?? batch!.TemplateId, batch?.Quantity ?? 1, now,
                            batch is null ? ItemUseRequestKind.Normal : ItemUseRequestKind.Batch, parameter: parameter,
                            runtimeHealth: PlayerRuntimeHealth.FromActor(actor));
                        return new ScenePersistedHealth<ItemUseExecutionResult>(used,
                            used.Profile.CurrentHp, used.Profile.MaxHp, used.Recovery is null ? used.Profile : null);
                    }, out var committed))
                        throw new InvalidDataException("The shared scene player lease is no longer active.");
                    result = committed.Result;
                    if (committed.AppliedProfile is { } applied) result = result with { Profile = applied };
                    if (!committed.ScenePublished) { snapshot = result.After; profile = result.Profile; return; }
                }
                snapshot = result.After; profile = result.Profile;
                await InventoryStatePublisher.PublishAsync(connection, result.Before, result.After, inventory.GetDefinition, cancellationToken);
                if (result.Currency is { } award)
                {
                    await CurrencyStatePublisher.PublishChangesAsync(connection,
                        award.CurrencyBalances.ToDictionary(balance => balance.CurrencyKey, balance => balance.Before),
                        award.CurrencyBalances.ToDictionary(balance => balance.CurrencyKey, balance => balance.After), cancellationToken);
                    Log($"item use committed: template={award.TemplateId}, quantity={award.Quantity}, currencies={award.CurrencyBalances.Count}");
                }
                if (result.Recovery is { } recovery)
                {
                    // No HP is awarded at use time: the first recovery tick is scheduled later.
                    var scheduled = CommitRecovery(now);
                    profile = scheduled.Profile; nextRecoveryUtcMs = scheduled.NextTickUtcMs;
                    await SynchronizeItemBuffsAsync(scheduled.ActiveBuffs, connection, now, cancellationToken);
                    Log($"item use committed: template={recovery.TemplateId}, group={recovery.CooldownGroup}, readyUtcMs={recovery.CooldownReadyUtcMs}, recovery effects={recovery.RecoveryCount}");
                }
                if (result.Container is { } opened)
                    Log($"item container committed: template={opened.TemplateId}, quantity={opened.Quantity}, instances={opened.AwardedInstances}, source={opened.Source}");
                if (result.QuestCredit?.ClientSnapshot is { } taskSnapshot)
                    await SendQuestChangesAsync(result.QuestCredit.Progress, taskSnapshot, connection, cancellationToken);
                return;
            }
            catch (ItemUseOperationException error) { reason = error.Diagnostic ?? error.Error.ToString(); }
            catch (InventoryOperationException error) { reason = error.Error.ToString(); }
            catch (QuestOperationRejected error) { reason = error.Message; }
            catch (CharacterAssetUnavailableException error) { reason = error.Message; }
        }
        snapshot = ReadItemResponseInventory();
        var container = snapshot.Containers.SingleOrDefault(value =>
            (ushort)value.Kind == source.Kind && value.GroupId == source.Group);
        if (container is not null && source.Slot < container.Capacity)
        {
            var currentItem = snapshot.Items.SingleOrDefault(value => value.ContainerId == container.Id && value.Slot == source.Slot);
            await connection.SendAsync(ItemUsePackets.SlotState(source, currentItem, inventory.GetDefinition), cancellationToken);
        }
        Log($"item use {message} rejected: {reason}; no consumption");
    }

    private async Task TickRecoveryAsync(IGameConnection connection, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        var maintenance = new SessionMaintenanceSchedule(
            error => !cancellationToken.IsCancellationRequested && !connection.IsClosed
                && (StorageFailure.IsDatabase(error) || error is CharacterAssetUnavailableException
                    or ItemUseOperationException or InvalidDataException or IOException or RoleDependencyPendingException),
            (responsibility, error) => Log($"maintenance deferred: responsibility={responsibility}, error={error.GetType().Name}: {error.Message}"));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (disposed || closing) return;
                await maintenance.RunAsync("role-maintenance", () => RunRoleOperationAsync("zone-maintenance", async () =>
                {
                    await operationGate.WaitAsync(cancellationToken);
                    try
                    {
                        if (disposed || closing) return;
                        await maintenance.RunAsync("death-rewards", () => CreditMonsterDeathsAsync(connection, cancellationToken));
                        if (progress.DatabasePath.Assets is { } memoryLifecycle
                            && memoryLifecycle.TryRead(character.AccountId, character.Id, out _))
                        {
                            await maintenance.RunAsync("quest-deaths", () => CreditQuestDeathsAsync(connection, cancellationToken));
                            await maintenance.RunAsync("self-event", () => AdvanceSelfEventItemAsync(connection, cancellationToken));
                            await maintenance.RunAsync("scene-events", () => AdvanceQuestSceneEventsAsync(connection, cancellationToken));
                        }
                        if (!HasPendingAssetPersistence())
                        {
                            await maintenance.RunAsync("gather", () => AdvanceGatherAsync(connection, cancellationToken));
                            if (progress.DatabasePath.Assets is null)
                            {
                                await maintenance.RunAsync("quest-deaths", () => CreditQuestDeathsAsync(connection, cancellationToken));
                                await maintenance.RunAsync("self-event", () => AdvanceSelfEventItemAsync(connection, cancellationToken));
                                await maintenance.RunAsync("scene-events", () => AdvanceQuestSceneEventsAsync(connection, cancellationToken));
                            }
                        }
                        if (pendingMenuExitAt is not null
                            && (!sharedScene.TryGetPlayerMenuExitState(sceneLease, out var exitState)
                                || !exitState.IsAlive || exitState.InCombat))
                            await maintenance.RunAsync("menu-exit", () => CancelMenuExitAsync(connection, cancellationToken, "combat or lease changed"));
                        var now = ServerNow();
                        if ((progress.DatabasePath.Assets is not null || !HasPendingAssetPersistence()) && nextRecoveryUtcMs is { } next && now >= next)
                            await maintenance.RunAsync("recovery", () => AdvanceRecoveryAsync(connection, now, cancellationToken));
                    }
                    finally { operationGate.Release(); }
                }, cancellationToken));
                if (progress.DatabasePath.Assets is { } assets
                    && !assets.TryRead(character.AccountId, character.Id, out _))
                    await maintenance.RunAsync("asset-reload", async () => { await assets.ReadAsync(character.AccountId, character.Id, cancellationToken); });
                // Storage maintenance does not own player/session state. Keep
                // its bounded SQL work outside input serialization.
                await maintenance.RunAsync("ground-expiry", () => { MaintainGroundTreasures(); return Task.CompletedTask; });
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            // Unrecoverable/transport failures must end the session visibly,
            // not leave a connected player whose only maintenance loop died.
            Log($"session maintenance stopped: {error.GetType().Name}; closing transport for ordered cleanup");
            await connection.DisposeAsync();
        }
    }

    private async Task CancelMenuExitAsync(IGameConnection connection, CancellationToken cancellationToken, string reason)
    {
        if (closing || pendingMenuExitAt is null) return;
        pendingMenuExitAt = null;
        await connection.SendAsync(SessionExitPackets.Cancellation(), cancellationToken);
        Log($"character menu exit canceled: {reason}");
    }

    private async Task AdvanceRecoveryAsync(IGameConnection connection, long now, CancellationToken cancellationToken)
    {
        if (itemUse is null || nextRecoveryUtcMs is not { } due || due > now) return;
        if (progress.DatabasePath.Assets is { } assets && !assets.TryRead(character.AccountId, character.Id, out _)) return;
        ItemRecoveryAdvanceResult result;
        try { result = CommitRecovery(now); }
        catch (CharacterAssetUnavailableException) { return; } // Bounded owner recovery never waits under input/scene gates.
        profile = result.Profile;
        nextRecoveryUtcMs = result.NextTickUtcMs;
        // The scene view publishes final-minus-sent HP for both damage and recovery.
        // Sending the raw restored amount here would duplicate the same commit.
        if (scene is null || !await scene.RefreshAsync(connection, cancellationToken))
            throw new InvalidDataException("The shared scene player lease is no longer active.");
        // S219 is presentation only. Send the committed, capped HP for each effect rather
        // than its nominal value; it must never add HP a second time or show healing at full HP.
        foreach (var tick in result.Ticks)
        {
            var displayAmount = (ulong)tick.RestoredHp;
            while (displayAmount > 0)
            {
                var amount = (uint)Math.Min(displayAmount, int.MaxValue);
                await connection.SendAsync(HealingPackets.HpRecovery(checked((uint)character.Id), amount), cancellationToken);
                displayAmount -= amount;
            }
            await PlayerNotificationPublisher.RecoveryAsync(connection, tick.EffectId, tick.RestoredHp,
                targetSkills is null ? null : targetSkills.Effects.GetDisplayName, cancellationToken);
        }
        // The final healing result precedes removal of its expired buff.
        await SynchronizeItemBuffsAsync(result.ActiveBuffs, connection, now, cancellationToken);
        if (result.ProcessedTicks != 0)
            Log($"item recovery committed: ticks={result.ProcessedTicks}, hp={profile.CurrentHp}/{profile.MaxHp}, remaining effects={result.RemainingEffects}");
    }

    private async Task SynchronizeItemBuffsAsync(IReadOnlyList<ItemBuffState> activeBuffs,
        IGameConnection connection, long now, CancellationToken cancellationToken)
    {
        SetKnownSelfEffects(activeBuffs);
        var owner = new CombatEffectEntity(sceneLease.ActorId, sceneLease.Token);
        if (!sharedScene.TrySnapshot(sceneLease, out var snapshot))
            throw new InvalidDataException("The shared scene player lease is no longer active.");
        var views = activeBuffs.Select(buff => new BuffDisplayState(
            new(BuffSourceKind.ItemRecovery, owner, buff.InstanceId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            buff.EffectId, owner.ActorId, new(1, 0, 1, ushort.MaxValue, 0), BuffClockDomain.Utc,
            checked(buff.ExpiresUtcMs * TimeSpan.TicksPerMillisecond))).ToArray();
        await buffPublisher.SynchronizeAsync(connection, BuffSourceKind.ItemRecovery, views,
            BuffDisplayTime.FromUtcMilliseconds(now, snapshot.Scene.Elapsed), candidate => candidate == owner, cancellationToken);
    }

    private static WeaponAttributePercentages FuryPercentages(float percent) => new(percent, 0, 0, 0, 0, 0);
    private uint ProjectRuntimeHp(CharacterInitialProfile proposed) => sharedScene.ProjectPlayerCurrentHp(sceneLease, proposed);

    private void RememberCombatEquipment(PlayerWeaponResourceReceipt receipt)
    {
        lock (combatEquipmentGate)
        {
            profile = receipt.Profile;
            snapshot = receipt.After;
            Volatile.Write(ref equipmentEffectsQualified, receipt.EquipmentProjection?.UnappliedEffects.Count is null or 0);
            if (receipt.EquipmentProjection is { UnappliedEffects.Count: > 0 } unqualified)
                Log("combat equipment unqualified: " + ClientMainWeaponCatalog.DescribeUnappliedEffects(unqualified.UnappliedEffects));
            Volatile.Write(ref combatEquipmentSnapshot, receipt.After);
            projectedEquipmentProfile = receipt.Profile with { CurrentHp = 0 };
            projectedEquipmentInventory = receipt.After;
            projectedEquipmentPercentages = receipt.ActiveAttributePercentages ?? FuryPercentages(0);
            projectedEquipment = receipt.Capability is null && receipt.UnarmedCapability is null ? null : receipt with
            {
                Before = receipt.After, DurabilityChanged = false,
                AttributesChanged = false, PersistentAttributesChanged = false
            };
        }
    }

    private bool CombatEquipmentIsCurrent()
    {
        if (Volatile.Read(ref combatEquipmentMutations) != 0 || !Volatile.Read(ref equipmentEffectsQualified)) return false;
        var expected = Volatile.Read(ref combatEquipmentSnapshot);
        if (expected is null) return weaponResources is null;
        var current = snapshot;
        return ReferenceEquals(expected, current) || CombatEquipment(expected).SequenceEqual(CombatEquipment(current));
    }

    private static IEnumerable<InventoryItem> CombatEquipment(InventorySnapshot value)
    {
        var groups = value.Containers.Where(group => group.Kind == InventoryContainerKind.Equipment && group.GroupId is 0 or 1)
            .Select(group => group.Id).ToHashSet();
        return value.Items.Where(item => groups.Contains(item.ContainerId)).OrderBy(item => item.InstanceId);
    }

    private static double ElapsedMs(long started) => Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    private static double ElapsedMs(long started, long ended) => Stopwatch.GetElapsedTime(started, ended).TotalMilliseconds;

    private void SetKnownSelfEffects(IReadOnlyList<ItemBuffState> active)
    {
        attributeItemBuffs = Array.AsReadOnly(active.ToArray());
        if (sceneLease.Token != Guid.Empty) PushItemBuffAttributes();
        Volatile.Write(ref knownSelfEffects, new SceneKnownEnchantState(true,
            active.Select(buff => buff.EffectId).Distinct().ToDictionary(id => id, _ => (ushort)1)));
    }

    private void PushItemBuffAttributes()
    {
        // The admitted item family only schedules HP ticks, which are mutable
        // health, not attributes. Its complete empty contribution states still
        // withdraw stale rows on use/expiry/death cleanup and login recovery.
        var sources = attributeItemBuffs.Select(buff => new PlayerAttributeSourceUpdate(
            sharedScene.PlayerBuffAttributeSource(sceneLease, BuffAttributeProducer.ItemRecovery,
                buff.InstanceId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                ?? throw new InvalidDataException("Item Buff contribution owner has expired."), [])).ToArray();
        if (!sharedScene.ApplyPlayerBuffAttributeSnapshot(sceneLease, BuffAttributeProducer.ItemRecovery,
            checked(++itemBuffAttributeRevision), sources))
            throw new InvalidDataException("Item Buff contribution lease has expired.");
    }

    private ItemRecoveryAdvanceResult CommitRecovery(long now)
    {
        if (itemUse is null) throw new InvalidOperationException("Item recovery is unavailable.");
        // The live owner advances the pure HP schedule under the damage gate;
        // its inventory/cooldown/schedule batch saves outside scene and input gates.
        if (!sharedScene.TryCommitPlayerHealth(sceneLease, actor =>
        {
            var result = progress.DatabasePath.Assets is not null
                ? itemUse.AdvanceMemory(character.AccountId, character.Id, now, PlayerRuntimeHealth.FromActor(actor))
                : itemUse.Advance(character.AccountId, character.Id, now, actor.CurrentHp, PlayerRuntimeHealth.FromActor(actor));
            return new ScenePersistedHealth<ItemRecoveryAdvanceResult>(result,
                result.Profile.CurrentHp, result.Profile.MaxHp);
        }, out var committed, memoryOnly: progress.DatabasePath.Assets is not null))
            throw new InvalidDataException("The shared scene player lease is no longer active.");
        SetKnownSelfEffects(committed.Result.ActiveBuffs);
        return progress.DatabasePath.Assets is not null
            ? committed.Result with { Profile = AdoptMemoryItemRuntimeProfile(committed.Result.Profile) }
            : committed.Result;
    }

    private static long ServerNow() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // Live movement stays in the shared scene. Persist the final qualified
    // position only when this session exits, before releasing its scene lease.
    private void SaveLocationOnExit()
    {
        if (locationStore is null || !migrationSent || preserveUnavailableLocation) return;
        if (!sharedScene.TrySnapshot(sceneLease, out var current)) return;
        var next = new CharacterLocation(locationMapId, sharedScene.Key.MapId, sharedScene.Key.InstanceId,
            current.Player.Position, ServerNow());
        try
        {
            locationStore.Save(character.AccountId, character.Id, next);
        }
        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException)
        { Log($"location checkpoint failed; last saved position retained: {error.Message}"); }
    }

    private void Log(string message) =>
        Console.WriteLine($"[{DateTimeOffset.Now:O}] zone character={character.Id}: {message}");

    public ValueTask DisposeAsync()
    {
        // Menu exit and transport finally can both finalize the same session.
        // Share one completion so an old finalizer cannot checkpoint or reset a new lease.
        lock (disposalGate)
            return new(disposalTask ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        closing = true;
        // An in-flight recovery send holds operationGate. Cancel its I/O before
        // waiting for that gate; closing prevents another tick from starting work.
        var initialShutdown = Volatile.Read(ref recoveryShutdown);
        try { if (initialShutdown is not null) await initialShutdown.CancelAsync(); }
        catch (Exception error)
        { Log($"recovery cancellation failed; scene cleanup continues: {error.GetType().Name}"); }
        CancellationTokenSource? shutdown;
        Task? ticking;
        await operationGate.WaitAsync();
        try
        {
            disposed = true;
            sharedScene.StopPlayerActions(sceneLease);
            questSceneInbox?.Dispose();
            questSceneInbox = null;
            shutdown = recoveryShutdown;
            ticking = recoveryTicking;
            recoveryShutdown = null;
        }
        finally { operationGate.Release(); }
        // The recovery task itself takes operationGate; join it with the gate released.
        // A handler already in progress may have installed its source after the
        // first read. Capture it under the gate and cancel it before joining.
        try
        {
            if (shutdown is not null && !ReferenceEquals(shutdown, initialShutdown))
                await shutdown.CancelAsync();
        }
        catch (Exception error)
        { Log($"recovery cancellation failed; scene cleanup continues: {error.GetType().Name}"); }
        try
        {
            if (ticking is not null) await ticking;
        }
        catch (Exception error)
        { Log($"recovery shutdown failed; scene cleanup continues: {error.GetType().Name}"); }
        finally
        {
            shutdown?.Dispose();
            if (!ReferenceEquals(shutdown, initialShutdown)) initialShutdown?.Dispose();
        }
        // Complete in-flight durable writes without either gate. Failed intents
        // remain on disk for host recovery; disconnect does not cancel a commit.
        if (pendingQuestObservation is { } questObservation)
            try { await questObservation; }
            catch (Exception error) { Log($"automatic quest observation exit failed: {error.Message}"); }
        await DrainDeathRewardsAsync();
        if (groundTreasures is null && groundTreasureLoading is not null)
            try { groundTreasures = await groundTreasureLoading; }
            catch (Exception error) { Log($"ground projection load failed during exit: {error.Message}"); }
        try
        {
            await RunRoleOperationAsync("zone-exit-memory", async () =>
            {
                await operationGate.WaitAsync();
                try
                {
                    try { SaveLocationOnExit(); }
                    catch (Exception error)
                    { Log($"location checkpoint failed during exit; scene cleanup continues: {error.GetType().Name}"); }
                    try
                    {
                        if (scene is not null)
                        {
                            if (SessionExitRequested) await scene.StopForMenuExitAsync();
                            else await scene.DisposeAsync();
                        }
                    }
                    finally
                    {
                        groundTreasures?.Dispose();
                        groundTreasures = null;
                        try
                        {
                            CheckpointSelfItemEffects();
                            CheckpointProducedItemSceneEvents();
                        }
                        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException or CharacterAssetUnavailableException or CharacterAssetVersionConflictException)
                        { Log($"Item effect exit checkpoint failed: {error.Message}"); }
                        try { sharedScene.ResetPlayerFury(sceneLease); }
                        catch (Exception error) when (Impact.Server.Persistence.StorageFailure.IsDatabase(error) || error is InvalidDataException)
                        { Log($"Fury reset will reconcile on next login: {error.Message}"); }
                        finally
                        {
                            sharedScene.DetachPlayer(sceneLease);
                        }
                    }
                }
                finally { operationGate.Release(); }
            }, CancellationToken.None, storageLane: true);
        }
        catch (Exception error) when (error is CharacterAssetUnavailableException or CharacterCommandExecutionException
            or TimeoutException or OperationCanceledException)
        {
            // Quarantined role work has no safe new asset authority. Retire the
            // exact scene/transport projection, but leave its PG owner retained.
            Log($"Exit memory checkpoint unavailable; scene retirement continues: {error.GetType().Name}");
            if (scene is not null) await scene.DisposeAsync();
            groundTreasures?.Dispose(); groundTreasures = null;
            sharedScene.DetachPlayer(sceneLease);
        }
        deathRewardDispatcher?.UnbindOwner(character.Id, sceneLease);
        if (ownsDeathRewardDispatcher && deathRewardDispatcher is not null) await deathRewardDispatcher.DisposeAsync();
        // The exact scene incarnation is retired before I/O. Only this role's
        // final save waits; its asset lease is released after that attempt.
        if (healthCheckpoint is not null)
            try { await healthCheckpoint.FlushAsync(); }
            catch (Exception error) when (StorageFailure.IsDatabase(error) || error is InvalidDataException
                or CharacterAssetUnavailableException or CharacterAssetVersionConflictException or TimeoutException)
            { Log($"Final HP checkpoint retained for background retry: {error.Message}"); }
        if (progress.DatabasePath.Assets is { } assets) await assets.DetachAsync(character.Id, sceneLease.Token);
    }
}
