using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

// Composes the character authority used by Game and by the compatibility host.
public static class WorldComposition
{
    public static async Task RunAsync(ServerOptions options, BusinessRuntimeSettings databases,
        Action<LocalServer> created, CancellationToken cancellationToken)
    {
        var workspace = options.Workspace;
        var store = new CharacterStore(databases.Business);
        const string clientSha256 = ClientResourceIdentity.GameSha256;
        const string packageIndexSha256 = ClientResourceIdentity.PackageIndexSha256;
        var resources = ClientResourceIdentity.OpenData(workspace);
        var npcInteractions = new ClientNpcInteractionCatalog(resources);
        var skills = new ClientSkillCatalog(resources);
        _ = skills.Gathering.Definitions; // Qualify built-in interaction resources before serving player clicks.
        var playerCombatCatalog = new ClientPlayerOrdinaryCombatCatalog(resources);
        Console.WriteLine($"Skill reference ready: professions={skills.Classes.Count}; level-one profession candidate skills and observed common registrations.");
        var tables = new ClientDataCatalog(resources);
        var catalog = new ClientItemCatalog(tables, resources);
        Console.WriteLine($"Client Data directory ready: {ClientResourceIdentity.DataDirectory(workspace)}");
        var inventory = new InventoryStore(store.DatabasePath, catalog.GetItem, new ClientEquipmentScoreCatalog(resources, catalog.GetItem));
        store.Initialize();
        await using var runtimeConfiguration = new ServerRuntimeConfiguration(store.DatabasePath);
        var gmGrantCatalog = new ClientGmItemGrantCatalog(catalog, resources);
        var gmGrants = new GmItemGrantStore(store.DatabasePath, inventory, gmGrantCatalog.Resolve);
        var questEquipmentAdapter = new ClientMainWeaponStrengtheningAdapter(resources, catalog.GetItem);
        var questEquipment = new ClientStrengtheningAttributeCatalog(resources, catalog.GetItem, new ClientMainWeaponCatalog(resources));
        var (questServices, questGrowth) = MissionComposition.Create(store.DatabasePath, resources, inventory,
            skills, questEquipment, questEquipmentAdapter, runtimeConfiguration);
        var mainWeapons = new ClientMainWeaponCatalog(resources, questEquipmentAdapter);
        var monsterRewards = new MonsterRewardServices(new(resources, catalog.GetItem, tables),
            new(store.DatabasePath, inventory, new(new ClientCharacterGrowthCatalog(resources), questEquipment, questEquipmentAdapter), runtimeConfiguration));
        var weaponResources = new PlayerWeaponResourceStore(store.DatabasePath, mainWeapons);
        var statPoints = new CharacterStatPointStore(store.DatabasePath, new(resources), resources, weaponResources);
        var adventureRoad = new AdventureRoadServices(new(store.DatabasePath, new(resources, new(resources)), weaponResources),
            new(resources));
        var weaponExpertCatalog = new ClientWeaponExpertCatalog(resources);
        var weaponExpertEffects = new ClientWeaponExpertEffectCatalog(resources);
        var weaponExpert = new WeaponExpertServices(new(store.DatabasePath, weaponExpertCatalog, weaponExpertEffects,
            weaponResources, new(resources, new(resources))), weaponExpertCatalog, weaponExpertEffects);
        var fashionCatalog = new ClientFashionAbilityCatalog(resources);
        var enchantmentCatalog = new ClientCostumeEnchantmentCatalog(resources);
        var costumes = new CostumeServices(new(store.DatabasePath, fashionCatalog, weaponResources), fashionCatalog,
            new(store.DatabasePath, enchantmentCatalog, weaponResources), enchantmentCatalog);
        var characterAppearance = new CharacterAppearanceStore(new ClientCharacterAppearanceCatalog(resources), catalog.GetItem);
        var targetSkills = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        WarmStaticReference("initial quest static preflight", () =>
        {
            var npc = questServices.Catalog.Get(3227)?.FinishNpcId ?? 0;
            var count = questServices.SupportedAtNpc(npc).Count;
            questGrowth.GetDefinition(2);
            return $"NPC={npc}, supported={count}; first XP threshold cached";
        });
        WarmStaticReference("class4 level1 starter equipment", () =>
        {
            // Detached starter instances warm only their static definitions. This
            // projection is discarded; no account inventory or profile is loaded.
            var starter = StarterInventory.ForClass(4).Select((entry, index) =>
                new InventoryItem(index + 1, 0, entry.ContainerId, entry.Slot, entry.TemplateId,
                    entry.Quantity, entry.Durability, entry.BindFlags, entry.Field58)).ToArray();
            var referenceInventory = new InventorySnapshot(
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment), new(2, 32, InventoryContainerKind.Equipment, 1)],
                starter);
            var qualified = mainWeapons.TryRebuildEquipment(CharacterInitialProfile.Create(4), referenceInventory,
                null, out _, out var reason);
            return qualified ? $"qualified static starter definitions={starter.Length}" : $"not qualified: {reason}";
        });
        WarmStaticReference("class4 ordinary range", () => $"range={mainWeapons.GetDefaultOrdinaryRange()}");
        WarmStaticReference("class4 Fury", () => targetSkills.Fury.TryGetDefinition(out var definition, out var reason)
            ? $"qualified static tiers={definition!.Tiers.Count}" : $"not qualified: {reason}");
        var npcShopCatalog = new ClientNpcShopCatalog(resources, catalog);
        var npcShopPurchases = new NpcShopPurchaseStore(store.DatabasePath, inventory, npcShopCatalog.GetStore);
        var treasureIndexExchanges = new TreasureIndexExchangeStore(store.DatabasePath, inventory,
            new ClientTreasureIndexCatalog(resources, catalog.GetItem));
        await using var strengtheningConfiguration = new StrengtheningConfiguration(runtimeConfiguration);
        var strengtheningCatalog = new ClientStrengtheningCatalog(resources, catalog.GetItem);
        var strengthening = new StrengtheningStore(store.DatabasePath, inventory,
            strengtheningCatalog.GetEquipment, strengtheningCatalog.GetMaterial, strengtheningConfiguration);
        Console.WriteLine($"Strengthening ready: {databases.Provider} policy revision={strengtheningConfiguration.Current.Revision}, hot reload every 2s; local probabilities and potential guarantee.");
        var useCatalog = new ClientItemUseCatalog(resources, new ClientFortuneBagCatalog(resources), catalog);
        var itemUse = new ItemUseStore(store.DatabasePath, inventory, useCatalog.GetByClientId, useCatalog.GetBatchByClientId,
            useCatalog.Plan, () => runtimeConfiguration.Current.Runtime);
        Console.WriteLine("Item use ready: reference-driven HP, currency, target tools and qualified ordinary equipment containers.");
        var eidolonCatalog = new ClientEidolonCatalog(resources);
        if (eidolonCatalog.GetKey(11151)?.PartnerClientId != 2)
            throw new InvalidDataException("The Impact .58 Adam key/partner reference is required.");
        var eidolons = new EidolonStore(store.DatabasePath, inventory, eidolonCatalog.GetEidolon,
            eidolonCatalog.GetKey, eidolonCatalog.GetWash);
        Console.WriteLine("Eidolon draft ready: account ownership, four-slot teams, summon leases and two-stage guardian wash; native adapter and guardian pool disabled pending evidence.");
        var rmi = RmiCatalog.Load(Path.Combine(workspace, "docs", "protocols", "rmi-semantics.18.0.1.58.json"), RmiCatalog.SupportedGameSha256);
        Console.WriteLine($"RMI annotations ready: version={rmi.Version}, marked={rmi.Entries.Count}; channel and direction are part of identity.");
        var zone = new ZoneSceneResources(resources, Console.WriteLine);
        SceneMapData? scene = null;
        await using var sceneActivityCatalog = options.ExternalListenersEnabled ? new ClientSceneActivityCatalog(resources,
            Path.Combine(workspace, "work", "runtime", "scene-activities.local.json"), clientSha256, packageIndexSha256,
            templatePath: Path.Combine(workspace, "config", "scene-activities.example.json"), log: Console.WriteLine) : null;
        SceneActivityPolicy? sceneActivities = null;
        var revivePoints = new ClientPlayerReviveCatalog(resources);
        LocalSceneRegistry? sceneRegistry = null;
        if (options.ExternalListenersEnabled)
        {
            WarmStaticReference("shared scene definition indexes", () => { zone.Scenes.PrepareSharedDefinitions(); return "AI, bounds, motion and KFM dependencies cached"; });
            scene = zone.Scenes.GetMap(2)
                ?? throw new InvalidDataException("The current starting scene for map 2 is required.");
            Console.WriteLine($"Scene reference ready: map={scene.MapClientId}, scene={scene.SceneKey}, placements={scene.Biology.Count}, patrols={scene.Patrols.Count}, issues={scene.Issues.Count}.");
            sceneActivities = sceneActivityCatalog!.GetPolicy(scene);
            sceneRegistry = zone.CreateRegistry(2, sceneActivityCatalog.GetPolicy,
                runtimePolicy: () => runtimeConfiguration.Current.Runtime.ApplyTo(new LocalScenePolicy()));
            Console.WriteLine($"Scene registry ready: canonical maps={zone.Scenes.GetMapReferences().Count}; worlds load by original map ID; entry restores the saved map; /gm map N prepares local travel.");
            Console.WriteLine($"Scene activity operations ready: source={sceneActivities?.Source}, keys={sceneActivities?.ActivityKeys.Count ?? 0}; current states are read every 2s.");
            WarmSceneShopReferences(scene, npcInteractions, npcShopCatalog, sceneActivities);
        }
        var mallPolicy = runtimeConfiguration.Current.Runtime;
        Console.WriteLine($"Mall item definitions ready: source=C_ItemMall.ini, valid={catalog.MallItems.Count}, skipped={catalog.MallIssues.Count}.");
        foreach (var issue in catalog.MallIssues) Console.WriteLine($"Mall source issue: {issue}");
        await using var mallManagement = new ItemMallManagementStore(databases.Mall);
        var mall = new ItemMallStore(store.DatabasePath, inventory, mallManagement, runtimeConfiguration);
        Console.WriteLine($"Managed mall ready: source={databases.Provider}, version={mall.Catalog.Version}, entries={mall.Catalog.Products.Count}, one-time credits={mallPolicy.MallInitialCredits}.");
        foreach (var group in mall.Catalog.Products.GroupBy(product => (product.Category, product.Page))
            .OrderBy(group => group.Key.Category).ThenBy(group => group.Key.Page))
            Console.WriteLine($"Mall category ready: category={group.Key.Category}, child={group.Key.Page}, entries={group.Count()}.");
        var server = new LocalServer(options, store, inventory, StarterInventory.ForClass, scene, mall, itemUse, rmi, skills,
            eidolonStore: eidolons, eidolonCatalog: eidolonCatalog, strengtheningStore: strengthening,
            npcInteractionCatalog: npcInteractions, npcShopPurchases: npcShopPurchases,
            treasureIndexExchanges: treasureIndexExchanges,
            playerCombatCatalog: playerCombatCatalog, mainWeaponCatalog: mainWeapons,
            weaponResources: weaponResources, targetSkills: targetSkills, sceneActivities: sceneActivities,
            questServices: questServices, monsterRewards: monsterRewards, gmItemGrants: gmGrants,
            reviveServices: new(new CharacterReviveStore(store.DatabasePath), revivePoints), sceneRegistry: sceneRegistry,
            gmModelActions: new ClientModelActionCatalog(resources), adventureRoad: adventureRoad, statPoints: statPoints, weaponExpert: weaponExpert, costumes: costumes,
            characterAppearance: characterAppearance, configuration: runtimeConfiguration,
            gmGameplay: new(new(new ClientCharacterGrowthCatalog(resources), questEquipment, questEquipmentAdapter),
                zone.Scenes, zone.MonsterSkills.GetSceneProfile), clientResources: resources);
        created(server);
        await server.RunAsync(cancellationToken);

    }

    static void WarmStaticReference(string name, Func<string> load, bool reportSuccess = true)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            var result = load();
            if (reportSuccess)
                Console.WriteLine($"Static reference warmup: {name}; {result}; elapsedMs={clock.Elapsed.TotalMilliseconds:F1}.");
        }
        catch (Exception error) when (StorageFailure.IsDatabase(error)
            || error is IOException or InvalidOperationException or OverflowException or FormatException)
        {
            // Warmup is optional. The catalog retains its original qualification
            // rules and any failure is still reported by the later runtime caller.
            Console.WriteLine($"Static reference warmup: {name}; unavailable={error.Message}; elapsedMs={clock.Elapsed.TotalMilliseconds:F1}.");
        }
    }

    static void WarmSceneShopReferences(SceneMapData scene, ClientNpcInteractionCatalog interactions, ClientNpcShopCatalog shops,
        SceneActivityPolicy? activities)
    {
        WarmStaticReference($"ordinary NPC shops scene={scene.SceneKey}", () =>
        {
            // Match the current scene compiler's birth eligibility and unique
            // placement identity. Warm services only for friendly type3 NPCs.
            var ambiguous = scene.Biology.Where(placement => placement.ClientId is not null)
                .GroupBy(placement => placement.ClientId!.Value).Where(group => group.Count() > 1)
                .Select(group => group.Key).ToHashSet();
            var openActivities = activities?.ReadOpenStates(DateTimeOffset.UtcNow);
            var npcs = scene.Biology.Where(placement => placement.ClientId is { } key && !ambiguous.Contains(key)
                && placement.BiologyClientId is > 0 and <= ushort.MaxValue
                && LocalSceneAppearance.PictureId(placement.Definition) is not null
                && ScenePlacementPolicy.Evaluate(placement).SpawnEligible
                && LocalSceneInteraction.FromDefinition(placement.Definition).Type == 3
                && (activities?.GetBinding(placement) is not { } activity || openActivities!.GetValueOrDefault(activity.ActivityKey)))
                .Select(placement => placement.Definition).DistinctBy(definition => definition.ClientId).ToArray();
            var storeIds = new HashSet<ushort>();
            foreach (var npc in npcs)
            {
                WarmStaticReference($"ordinary NPC dialogue biology={npc.ClientId}", () =>
                {
                    var dialogue = interactions.GetDialogue(npc.ClientId);
                    foreach (var option in dialogue?.Options ?? [])
                        if (option.Kind == NpcDialogueActionKind.Shop && option.StoreId != 0) storeIds.Add(option.StoreId);
                    return dialogue is null ? "no qualified ordinary dialogue" : $"options={dialogue.Options.Count}";
                }, reportSuccess: false);
            }
            var resolved = 0;
            foreach (var storeId in storeIds.Order())
            {
                WarmStaticReference($"ordinary NPC shop store={storeId}", () =>
                {
                    var store = shops.GetStore(storeId);
                    if (store?.NativeIndicesResolved == true) resolved++;
                    return store is null ? "definition unavailable" : store.NativeIndicesResolved
                        ? $"cached native goods={store.Goods.Count}"
                        : $"cached unresolved definition: {string.Join("; ", store.Issues)}";
                });
            }
            return $"eligible NPC definitions={npcs.Length}; stores={storeIds.Count}; native indices resolved={resolved}";
        });
    }
}
