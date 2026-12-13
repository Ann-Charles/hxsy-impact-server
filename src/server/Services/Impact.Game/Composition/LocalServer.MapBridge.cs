using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Server.Hosting;

public sealed partial class LocalServer
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ushort> mapClientIds = new();
    internal ushort ResolveMapClientId(string key) => mapClientIds.TryGetValue(key, out var id) ? id
        : throw new InvalidDataException("The original Game entry has no qualified client map identity.");
    internal CharacterAssetCoordinator MapAssets => store.DatabasePath.Assets
        ?? throw new InvalidOperationException("Map requires the unique online Game asset authority.");
    internal GameCharacterLifecycle MapCharacters => CharacterLifecycle;
    internal InventoryStore MapInventory => inventory;
    internal AccountBankStore MapAccountBank => new(store.DatabasePath);
    internal AccountCardStore MapCards => new(store.DatabasePath, BenefitResources, MapInventory.GetDefinition);
    internal GuardianStore MapGuardians => new(store.DatabasePath, BenefitResources);
    internal GuildStore MapGuilds => new(store.DatabasePath);
    internal PlayerMailStore MapPlayerMail => new(store.DatabasePath,inventory.GetDefinition);
    internal ItemMallStore MapMall => mall;
    internal PlayerWeaponResourceStore MapWeapons => weaponResources
        ?? throw new InvalidDataException("Canonical equipment calculation is unavailable.");
    internal MonsterRewardServices? MapRewards => monsterRewards;
    internal QuestSessionServices? MapQuestServices => questServices;
    internal BusinessDatabaseTarget ManagementDatabase => store.DatabasePath;
    internal PlayerReviveServices? MapReviveServices => reviveServices;
    internal ServerConfigurationSnapshot? MapPolicy => configuration?.Current;
    internal ServerRuntimeConfiguration ManagementConfiguration => configuration ?? throw new InvalidDataException("Game configuration is unavailable.");
    internal ItemMallStore ManagementMall => itemMallStore ?? throw new InvalidDataException("Game mall snapshot is unavailable.");
    internal GmItemGrantStore ManagementGrants => gmItemGrants ?? throw new InvalidDataException("Game grants are unavailable.");
    internal ItemUseStore MapItemUse => itemUseStore ?? throw new InvalidDataException("Canonical item use is unavailable.");
    internal ClientModelActionCatalog? MapGmModelActions => gmModelActions;
    internal StrengtheningStore MapStrengthening => strengtheningStore ?? throw new InvalidDataException("Canonical strengthening is unavailable.");
    internal NpcShopPurchaseStore? MapShopPurchases => npcShopPurchases;
    internal ClientNpcInteractionCatalog? MapNpcInteractions => npcInteractionCatalog;
    internal ClientSkillCatalog? MapSkills => skillCatalog;
    // A role enters the world with the main-weapon skills it already qualifies for.
    // The selection is the same whole-class rule the level-up spell_on reward uses,
    // so creation and level-up cannot diverge; cold initialization seeds it.
    internal IReadOnlyList<ulong>? InitialSkillShortcuts(Character character) =>
        skillCatalog is null ? null
            : SkillHotbarPlanner.MainBarValues(skillCatalog, CharacterInitialProfile.Create(checked((uint)character.ClassId)));
    internal GmGameplayServices? MapGmGameplay => gmGameplay;
    internal CostumeServices? MapCostumes => costumes;
    internal TreasureIndexExchangeStore? MapTreasureIndexExchanges => treasureIndexExchanges;
    internal CharacterAppearanceStore? MapCharacterAppearance => characterAppearance;
    internal CharacterProgressStore MapProgress => progress;
    internal CharacterStatPointStore MapStatPoints => statPoints
        ?? throw new InvalidDataException("Canonical stat point calculation is unavailable.");
    internal AdventureRoadServices? MapRoads => adventureRoad;
    private ClientWeaponGemCatalog? mapGemCatalog;
    internal ClientWeaponGemCatalog MapGems => LazyInitializer.EnsureInitialized(ref mapGemCatalog, () => new(BenefitResources));
    private ClientNewbieBenefitCatalog? mapBenefits;
    internal ClientNewbieBenefitCatalog MapBenefits => LazyInitializer.EnsureInitialized(ref mapBenefits, () => new(BenefitResources));
    private ClientAchievementCatalog? mapAchievements;
    internal ClientAchievementCatalog MapAchievements => LazyInitializer.EnsureInitialized(ref mapAchievements, () => new(BenefitResources));
    private readonly Lazy<ClientResourceCatalog> benefitResources = new(() => clientResources ?? ClientResourceIdentity.OpenData(options.Workspace));
    internal ClientResourceCatalog BenefitResources => benefitResources.Value;
    internal WeaponExpertServices MapExpert => weaponExpert ?? throw new InvalidDataException("Canonical weapon expert services are unavailable.");
    internal WeaponExpertServices? MapExpertServices => weaponExpert;
    internal PlayerTargetSkillServices MapTargetSkills => targetSkills ?? throw new InvalidDataException("Canonical effect algorithms are unavailable.");

    internal async Task<MapActorSeed> PrepareMapSeedAsync(Character character, GatewayConnectionIdentity connection,
        ServiceInstanceIdentity game, CancellationToken cancellationToken, MapEntryPreparation? preparation = null)
    {
        // Initialization and reconciliation happen in Game before the actor
        // exists. No scene is constructed and no gameplay callback reaches PG.
        var starter = StarterInventory.ForCharacter(checked((uint)character.ClassId), character.Appearance,
            inventory.GetDefinition, initialInventory?.Invoke(checked((uint)character.ClassId)) ?? Array.Empty<StarterInventoryEntry>())
            .Select(item => new InitialInventoryItem(item.ContainerId, item.Slot, item.TemplateId, item.Quantity,
                item.BindFlags, item.Field58)).ToArray();
        // A partially completed cold acquisition is not proof that no writer
        // exists. Cleanup may claim an owner only after exact Attach completes.
        var additionalContainers = new InventoryContainer[] { new(2, 32, InventoryContainerKind.Equipment, 1),
            new(3, 32, InventoryContainerKind.Equipment, 2),
            new(24, 32, InventoryContainerKind.Equipment, 4),
            new(25, 32, InventoryContainerKind.Equipment, 5),
            new(27, 32, InventoryContainerKind.Equipment, InventoryEquipmentScope.LockedEquipmentGroup),
            WeaponGemInventory.Container(MapGems.Capacity),
            new ClientBagExpansionCatalog(BenefitResources).Container };
        if (preparation is not null) preparation.AssetsStarted = true;
        CharacterSessionInitialization.Initialize(character, progress, inventory, strengtheningStore,
            StarterInventory.ProfileKey, StarterInventory.InitialContainers, starter,
            additionalContainers, InitialSkillShortcuts(character));
        await MapAssets.AttachAsync(character.AccountId, character.Id, connection.ConnectionGeneration, cancellationToken);
        if (preparation is not null) preparation.Owner = MapAssets.CaptureCommonOwner(game, character.AccountId, character.Id)
            ?? throw new InvalidDataException("Attached entry has no exact Game asset owner.");
        if (MapPlayerMail.Pending(character.AccountId, character.Id) > 0)
            await MapAssets.RunCommandAsync(character.AccountId, character.Id, "map-entry-player-mail", async () =>
            {
                var imported = await MapAssets.ExecuteStrictStorageAsync(character.Id, "player-mail-import", () => MapPlayerMail.Import(
                    character.AccountId, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                if (!MapAssets.TryRead(character.AccountId, character.Id, out _))
                    await MapAssets.ReadAsync(character.AccountId, character.Id, cancellationToken);
                return imported;
            }, cancellationToken, storageLane: true);
        var resources = BenefitResources;
        var saved = locations.Get(character.AccountId, character.Id);
        var mapId = saved?.MapClientId ?? (ushort)2;
        if (preparation is not null) preparation.MapClientId = mapId;
        var sceneKey = resources.GetSceneForMap(mapId) ?? throw new InvalidDataException("Character map has no canonical scene.");
        var beforeEntry = await MapAssets.ReadAsync(character.AccountId, character.Id, cancellationToken);
        BagExpansionInventory.Validate(beforeEntry.Inventory, inventory.GetDefinition);
        var eidolonBaseline = Eidolons?.Get(character.AccountId, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (preparation is not null) preparation.EidolonBaseline = eidolonBaseline;
        if (beforeEntry.Profile.CurrentHp == 0)
        {
            if (reviveServices is null) throw new InvalidDataException("Dead login has no qualified safe-point revival adapter.");
            var point = reviveServices.Points.Resolve(beforeEntry.Profile, mapId, new(sceneKey, saved?.InstanceId ?? 0));
            await MapAssets.RunCommandAsync(character.AccountId, character.Id, "map-entry-offline-revive", () =>
                Task.FromResult(reviveServices.Store.Commit(character.AccountId, character.Id, beforeEntry.Profile.MaxHp,
                    point, saved?.InstanceId ?? 0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())), cancellationToken,
                storageLane: true, expectedFailure: EntryQualificationFailures.IsCertain);
            saved = locations.Get(character.AccountId, character.Id);
        }
        ItemRecoveryAdvanceResult? recovery = null;
        await MapAssets.RunCommandAsync(character.AccountId, character.Id, "map-entry-qualification", () =>
        {
            if (questServices is not null)
                MapAssets.Mutate<bool>(character.AccountId, character.Id, context =>
                {
                    var restored = questServices.Catalog.RestoreCompletedFeatures(context.State.Profile,
                        context.State.Quests.Progress.Values.Where(p => p.Status == Impact.Server.Domain.Quests.QuestStatus.Completed).Select(p => p.MissionId),
                        context.State.Quests.Progress.Keys);
                    if (eidolonBaseline is not null)
                    {
                        // Existing selections must be reconciled against the
                        // actual admitted account roster. A quest grant marker
                        // is not permission to invent an old selection's star.
                        var infusion = restored.WeaponInfusion.WithOwnedStars(eidolonBaseline.Owned);
                        if (infusion != restored.WeaponInfusion) restored = restored with { WeaponInfusion = infusion, AttributeBuildPlan = null };
                    }
                    var restoredQuests = questServices.Catalog.RestoreActiveTemporarySkillBuffs(context.State.Quests,
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    return new(context.State.Inventory, restored, true)
                    {
                        Changed = restored != context.State.Profile || !ReferenceEquals(restoredQuests, context.State.Quests),
                        Quests = restoredQuests
                    };
                });
            MapAssets.Mutate<bool>(character.AccountId, character.Id, context =>
            {
                var earned = MapAchievements.RestoreEarned(context.State.Profile.Achievements,
                    context.State.Quests.Progress.Values.Where(p => p.Status == Impact.Server.Domain.Quests.QuestStatus.Completed)
                        .Select(p => p.MissionId), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (questServices?.SceneEvents is { } scenes)
                    earned = MapAchievements.RestoreCompletedScenes(earned, context.State.Quests.CompletedSceneSources,
                        scenes, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                return new(context.State.Inventory, context.State.Profile with { Achievements = earned }, true)
                    { Changed = !ReferenceEquals(earned, context.State.Profile.Achievements) };
            });
            if (itemUseStore is not null) recovery = itemUseStore.Advance(character.AccountId, character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (adventureRoad is not null) adventureRoad.Store.Reconcile(character);
            if (weaponExpert is not null) weaponExpert.Store.Reconcile(character);
            if (statPoints is not null) statPoints.Reconcile(character);
            MapWeapons.EnsurePermanentAttributeBaseline(character.AccountId, character.Id);
            // Reconcile derived acceptance objectives before building native trace
            // frames. This uses the attached Game owner, never an entry-time SQL repair.
            questServices?.ReadStore.RefreshActive(character.AccountId, character.Id);
            MapAssets.Mutate<bool>(character.AccountId, character.Id, context =>
            {
                var next = MapBenefits.ObserveDay(context.State, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                return new(context.State.Inventory, next, true) { Changed = next != context.State.Profile };
            });
            return Task.FromResult(true);
        }, cancellationToken, storageLane: true, expectedFailure: EntryQualificationFailures.IsCertain);
        var state = await MapAssets.ReadAsync(character.AccountId, character.Id, cancellationToken);
        if (state.Profile.AttributeBuildPlan is not { Sources.Count: > 0 })
            throw new InvalidDataException("Map admission requires the actual Game owner's permanent attribute baseline.");
        // A legal retired Buff-limited HP checkpoint may exceed the next
        // admission's permanent maximum. Keep that original durable baseline
        // for the existing health checkpoint, but publish the same bounded
        // live HP in both native initialization and the Map seed. Otherwise
        // S4038 starts above the seed and Map's already-bounded sent baseline
        // has no delta with which to correct the client.
        var durableProfile = state.Profile;
        var profile = durableProfile with { CurrentHp = Math.Min(durableProfile.CurrentHp, durableProfile.MaxHp) };
        Log($"Map admission health: character={character.Id}; owner_epoch={state.OwnerEpoch}; "
            + $"loaded={beforeEntry.Profile.CurrentHp}/{beforeEntry.Profile.MaxHp}; qualified={profile.CurrentHp}/{profile.MaxHp}");
        var pendingTransfer = state.Quests.SceneTransfers.SingleOrDefault(value => !value.Completed);
        if (pendingTransfer is not null)
        {
            if (saved is null || pendingTransfer.MapId != saved.MapClientId || pendingTransfer.InstanceId != saved.InstanceId
                || saved.SceneKey != sceneKey)
                throw new InvalidDataException("Pending arrival outbox does not match its committed destination checkpoint.");
            if (!pendingTransfer.Arrived && pendingTransfer.Destination is { } original && (original.MapClientId != saved.MapClientId
                || original.SceneKey != saved.SceneKey || original.InstanceId != saved.InstanceId || original.Position != saved.Position))
                throw new InvalidDataException("Pending arrival checkpoint changed its original fixed landing point.");
            pendingTransfer = pendingTransfer with { Destination = saved };
        }
        var owner = new CharacterOwnerIdentity(new(character.AccountId, character.Id), game, state.OwnerEpoch,
            MapAssets.OwnerToken(character.Id) ?? throw new InvalidDataException("Game asset owner token is absent."));
        if (!mapClientIds.TryAdd(sceneKey, mapId) && mapClientIds[sceneKey] != mapId)
            throw new InvalidDataException("Canonical map/scene mapping is ambiguous.");
        var position = saved is not null && saved.SceneKey == sceneKey ? saved.Position
            : new ClientSceneEntryCatalog(resources).Resolve(mapId, sceneKey).Position;
        var abilities = skillCatalog?.GetLevelAbilities(profile) ?? InitialPlayerAbilities.LocalBaseline;
        IReadOnlyDictionary<ushort, ushort> skillRegistrations = abilities.ToDictionary(a => a.SkillId, a => (ushort)a.RawValue);
        var frames = ZoneInitializationPackets.RequestSequence.ToDictionary(message => message, message => new[] { message switch
        {
            49132 => ZoneCharacterPackets.State(character, profile),
            44875 => ZoneCharacterPackets.ExtendedProperties(profile),
            34542 => InventoryPackets.EquipmentState(state.Inventory, inventory.GetDefinition, abilities),
            2202 or 18883 or 46055 => AuxiliaryInventoryPackets.ForRequest(message),
            42145 => InventoryPackets.FinalState(state.Inventory, inventory.GetDefinition),
            HotbarPackets.InitialRequestMessage => HotbarPackets.Initial(state.Quests.HasHotbars
                ? state.Quests.Hotbars : hotbars.Get(character.AccountId, character.Id)),
            _ => ZoneInitializationPackets.ForRequest(message)
        }});
        var readyFlags = profile.ActorFlags & ~(ActorStatePackets.LoadingInputBlockedFlag | ActorStatePackets.InCombatFlag);
        var seedCapturedUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var admissionQuests = state.Quests with
        {
            SceneTransfers = state.Quests.SceneTransfers.Select(value => pendingTransfer is not null
            && value.Identity == pendingTransfer.Identity ? pendingTransfer with { Arrived = true, Completed = pendingTransfer.EntryEventId == 0 } : value).ToArray()
        };
        var registrations = new GameSceneEventBusiness(this).PrepareRegistrations(admissionQuests, mapId, seedCapturedUtc);
        var checkpoint = combat.OpenRuntimeHealth(character.AccountId, character.Id, durableProfile);
        var appearance = state.Appearance ?? CharacterAppearance.Read(character.Appearance);
        var ready = new List<byte[]> { ActorStatePackets.ControlFlags(checked((uint)character.Id), readyFlags),
            ItemMallPackets.InitializationState() };
        ready.AddRange(PlayerDerivedStatsPublisher.Prepare(checked((uint)character.Id), profile));
        if (adventureRoad is not null) ready.Add(AdventureRoadPackets.State(profile.AdventureRoadNodes));
        if (weaponExpert is not null)
        {
            if (skillCatalog is not null)
            {
                var expert = GameWeaponExpertBusiness.PrepareSkills(skillCatalog, weaponExpert.Effects,
                    profile with { WeaponExpert = WeaponExpertState.Empty, AdventureRoadNodes = [] }, profile, skillRegistrations, admissionQuests.Hotbars);
                skillRegistrations = expert.Skills;
                // Restore already-owned skills in the initial snapshot. S41655
                // is reserved for a new learning event and triggers a toast.
                var restoredAbilities = abilities.Concat(expert.Skills.Select(pair =>
                    new InitialPlayerAbility(pair.Key, checked((byte)pair.Value))))
                    .DistinctBy(ability => ability.SkillId).ToArray();
                frames[34542] = [InventoryPackets.EquipmentState(state.Inventory, inventory.GetDefinition, restoredAbilities)];
                ready.AddRange(expert.Frames.Where(frame => new PacketReader(frame).U16()
                    != PlayerSkillRegistrationPackets.Message));
            }
            ready.Add(WeaponExpertPackets.State(profile.WeaponExpert));
            ready.Add(WeaponExpertPackets.Budget(checked((uint)character.Id),
                profile.Level < weaponExpert.Catalog.OpeningLevel ? 0 : profile.WeaponExpert.Budget(profile.ClassMask)));
            ready.Add(WeaponExpertPackets.Selection(checked((uint)character.Id),
                profile.Level < weaponExpert.Catalog.OpeningLevel ? (short)-1 : profile.WeaponExpert.SelectedBranch));
        }
        ready.Add(WeaponGemPackets.State(checked((uint)character.Id), state.Inventory, MapGems.Capacity));
        ready.Add(WeaponInfusionPackets.State(checked((uint)character.Id), profile.WeaponInfusion));
        ready.Add(HudPanelPackets.ListSnapshot(checked((uint)character.Id), 2, profile.EffectiveUnlockedHudPanels));
        ready.Add(HudPanelPackets.ListSnapshot(checked((uint)character.Id), 0, profile.EffectiveUnlockedHudPanels));
        ready.Add(LifeSkillPackets.ZeroAttributes());
        ready.Add(LifeSkillPackets.Gathering(profile.Gathering));
        if (costumes is not null) ready.Add(FashionAbilityPackets.State(profile.FashionAbilities, costumes.Catalog.Effect));
        if (profile.AttributeBuildPlan is { } build)
        {
            var initialAttributes = build.CreateFactory(checked((uint)character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
            ready.AddRange(PlayerPanelAttributePackets.ConditionalAttributes(checked((uint)character.Id), initialAttributes));
            if (initialAttributes.Core?.MovementSpeed is { } initialMovementSpeed)
                ready.Add(ActorStatePackets.MovementSpeed(checked((uint)character.Id), initialMovementSpeed));
        }
        if (statPoints is not null)
        {
            ready.Add(PlayerStatPointPackets.State(profile.StatPoints, 0));
            ready.Add(PlayerStatPointPackets.State(profile.StatPoints, 1));
        }
        if (questServices is not null)
        {
            Log($"Map quest initialization: character={character.Id}; owner_epoch={state.OwnerEpoch}; sequence={state.LocalSequence}; "
                + $"completed={state.Quests.Progress.Values.Count(value => value.Status == Impact.Server.Domain.Quests.QuestStatus.Completed)}; "
                + $"pending={string.Join(',', state.Quests.Progress.Values.Where(value => value.Status != Impact.Server.Domain.Quests.QuestStatus.Completed).OrderBy(value => value.MissionId).Select(value => $"{value.MissionId}:{value.Status}:{value.Revision}"))}; "
                + $"objective_counts={state.Quests.Objectives.Count}");
        }
        var actorProjection = MapAssetProjection.CreateView(profile, state.Inventory, state.LocalSequence,
            skillRegistrations,
            GameSceneEventBusiness.ProductionAllowance(registrations.Quests));
        return new(owner, connection, mapId, saved?.InstanceId ?? 0, checked((uint)character.Id), state.LocalSequence,
            actorProjection.Profile, appearance, actorProjection.EquipmentView, actorProjection.AttributeSources, actorProjection.EquipmentEvents,
            actorProjection.RegisteredSkills!, position,
            profile.CurrentHp, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256, TeamId: Chat.Teams.GetTeam(character.Id))
        {
            CapturedUtcMs = seedCapturedUtc,
            CharacterName = character.Name,
            InitializationFrames = frames,
            ReadyFrames = [.. CompleteMapReadyFrames(ready, questServices?.ReadStore, state, inventory.GetDefinition,
                checked((uint)character.Id)), .. NewbieBenefitPackets.Snapshot(MapBenefits, state),
                AchievementPackets.State(state.Profile.Achievements, MapAchievements.Points(state.Profile.Achievements)),
                .. GameSceneEventBusiness.PendingClientTriggerReadyFrames(registrations.Quests.PendingClientTrigger)],
            PersistentItemBuffs = recovery?.ActiveBuffs ?? [],
            QuestTransportUnlocked = new ClientQuestTransportPolicy(resources).Unlocked(state.Quests.Progress),
            Recovery = state.Recovery,
            PendingTransfer = pendingTransfer,
            SceneEvents = registrations.Registrations,
            PendingClientTrigger = registrations.Quests.PendingClientTrigger,
            SceneEventProductionAllowance = GameSceneEventBusiness.ProductionAllowance(registrations.Quests),
            PersistentSceneBuffs = itemUseStore?.ReadSceneBuffs(character.AccountId, character.Id,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ?? [],
            DurabilityDecrementPercent = MapWeapons.DurabilityDecrementPercent
        };
    }

    internal static byte[][] CompleteMapReadyFrames(IReadOnlyList<byte[]> prefix, NativeQuestStore? quests,
        CharacterAssetSnapshot state, Func<uint, ItemDefinition?> definitions, uint actorId)
    {
        var initialization = quests is null ? [] : GameQuestBusiness.PrepareInitialization(quests, state);
        // Install history before MigrationDone builds native task views. Notify
        // those views after construction, without replacing tracking slots again.
        var held = quests is null ? [] : InventoryPackets.HeldItemQuantities(state.Inventory, definitions,
            quests.ReadMemorySnapshot(state.Profile, state.Inventory, state.Quests).InventoryGoals
                .Where(g => g.Kind is 2 or 10).Select(g => g.ItemId).ToHashSet());
        return [.. prefix, .. initialization.Take(1), ZonePackets.MigrationDone(),
            ActorStatePackets.RefreshOwnDisplay(actorId), .. initialization.Skip(1), .. held,
            MailboxPackets.Counts(state.Profile.Mailbox, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),
            AchievementPackets.Titles(state.Profile.Achievements)];
    }

    // Called before any Map execution, after an actual Map reservation refusal,
    // or after both participants acknowledged Abort. No live actor or durable
    // business outcome is guessed from a transport exception.
    internal async Task AbortMapSeedAsync(CharacterOwnerIdentity owner, GatewayConnectionIdentity connection)
    {
        var delay = 250; var reported = false;
        while (true)
        {
            try { await AbortMapSeedOnceAsync(owner, connection); return; }
            catch (Exception error) when (error is IOException
                or TimeoutException or CharacterAssetUnavailableException
                or CharacterPersistenceBusyException or CharacterPersistenceRecoveryRequiredException)
            {
                // Keep observing this original writer and fixed receipts. A
                // transient cleanup failure must not cache a permanently
                // faulted admission task that can only recover after restart.
                if (!reported) { Log($"Entry cleanup retained: character={owner.Key.CharacterId}; type={error.GetType().Name}."); reported = true; }
                await Task.Delay(delay); delay = Math.Min(5000, delay * 2);
            }
        }
    }
    private async Task AbortMapSeedOnceAsync(CharacterOwnerIdentity owner, GatewayConnectionIdentity connection)
    {
        if (MapAssets.CaptureCommonReleasedOwner(owner) is not null) return;
        var retained = MapAssets.CaptureArchiveOwner(owner.Key.AccountId, owner.Key.CharacterId);
        if (retained is null || retained.OwnerEpoch != owner.Epoch || retained.OwnerToken != owner.Token)
            throw new InvalidDataException("Entry cleanup lost its original retained asset writer.");
        // Resolve fixed old results, never perform a fresh grant. Committed
        // results are installed by the common cold-load callback; absence must
        // first become a durable, non-replayable refusal.
        store.DatabasePath.Archive?.ClearFailedSessionOperations(owner.Key.AccountId, owner.Key.CharacterId);
        _ = await MapAssets.ReadAsync(owner.Key.AccountId, owner.Key.CharacterId);
        if (MapAssets.CaptureCommonOwner(owner.Authority, owner.Key.AccountId, owner.Key.CharacterId) != owner)
            throw new InvalidDataException("Entry cleanup cannot release another asset owner incarnation.");
        store.DatabasePath.Archive?.RequireResolvedRoleOperations(owner.Key.AccountId, owner.Key.CharacterId);
        if (store.DatabasePath.RuntimeHealth.Checkpoints.TryGetValue(owner.Key.CharacterId, out var checkpoint))
        { checkpoint.Retire(); await checkpoint.FlushAsync(); }
        await MapAssets.DetachAsync(owner.Key.CharacterId, connection.ConnectionGeneration);
    }

    internal async Task CompleteMapHealthAsync(CharacterOwnerIdentity owner, MapActorRetirement retired)
    {
        if (retired.Owner != owner || !retired.Detached) throw new InvalidDataException("Final HP requires exact Map retirement.");
        var profile = (await MapAssets.ReadAsync(owner.Key.AccountId, owner.Key.CharacterId)).Profile;
        if (!store.DatabasePath.RuntimeHealth.Checkpoints.TryGetValue(owner.Key.CharacterId, out var checkpoint))
            throw new InvalidDataException("The original Game HP incarnation was not retained.");
        checkpoint.RetireMap(new(retired.CurrentHp, retired.MaxHp, profile.MaxHp, profile.Level));
        await checkpoint.FlushAsync();
    }
}
