using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static partial class MapRuntimeProductionRetirementTests
{
    // The actual Map admission runs InitializeActorGameplay. A scene fixture
    // that registers its own class would conceal the production omission.
    internal static async Task ProfessionInitialization(ClientResourceCatalog resources)
    {
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var maps = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var worlds = new LocalSceneRegistry(1, maps.GetMap,
            map => entries.Resolve(map.MapClientId, map.SceneKey).Position, clock: new Clock());
        var catalogs = new MapGameplayCatalogs(resources, data);
        var items = new ClientItemCatalog(data, resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var equipment = new InventorySnapshot([new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], []);
        var game = Identity(ServiceKind.Game); var mapAuthority = Identity(ServiceKind.Map);
        var gateway = Identity(ServiceKind.Gateway);
        var runtime = new MapRuntime(mapAuthority, game, worlds, resources.GameSha256,
            resources.PackageIndexSha256, new NoAssetCosts());
        runtime.ConfigureGameplay(catalogs);
        var common = new CommonFixture(game, mapAuthority, new(mapAuthority, runtime), runtime);
        try
        {
            uint id = 100;
            foreach (var mask in new uint[] { 1, 4, 2048, 131072 })
            {
                id++;
                var profile = attributes.Rebuild(CharacterInitialProfile.Create(mask), equipment).Profile;
                var projection = MapAssetProjection.CreateView(profile, equipment, 0,
                    new Dictionary<ushort, ushort>(), 1);
                var scene = worlds.Get(1);
                var point = scene.LandingPoint ?? throw new InvalidDataException("Profession Map landing unavailable.");
                var seed = new MapActorSeed(new(new(1, id), game, 1, "profession-admission-" + id),
                    new(gateway, id, Guid.NewGuid(), ClientEndpoint.Zone), 1, 0, id, 0,
                    projection.Profile, new(0, 0, 0, 0), projection.EquipmentView, projection.AttributeSources,
                    projection.EquipmentEvents, projection.RegisteredSkills!, point, profile.CurrentHp,
                    resources.GameSha256, resources.PackageIndexSha256)
                    { SceneEventProductionAllowance = projection.SceneEventProductionAllowance };
                var root = Guid.NewGuid();
                var admission = runtime.PrepareActor(root, seed);
                var view = new MapAssetView(seed.Profile, seed.EquipmentView, seed.AttributeSources, seed.EquipmentEvents, 1)
                    { SceneEventProductionAllowance = seed.SceneEventProductionAllowance, RegisteredSkills = seed.RegisteredSkills,
                        SceneChange = new() { Capabilities = new() { SceneEvents = seed.SceneEvents } } };
                await common.Complete(admission, root, 1, MapCommonKind.Admission, view, null);
                var lease = new ScenePlayerLease(admission.Actor.ActorId, admission.Actor.LeaseToken);
                Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(scene.Definition.World, lease, catalogs.TargetSkills,
                    out var effects, out _) && effects!.ProfessionResource(new(lease.ActorId, lease.Token))?.ClassMask == mask,
                    "Actual Map initialization omitted the ordinary profession identity: " + mask);
                var retirement = await runtime.RetireActorAsync(admission.Actor, 0, 0, CancellationToken.None);
                await common.Complete(admission, Guid.NewGuid(), 2, MapCommonKind.Retirement, null, retirement);
                runtime.ConfirmRetirement(admission.Actor);
            }
            Require(runtime.SceneFaults.Count == 0, "Profession admission faulted actual Map dispatch.");
            Console.WriteLine("Actual Map admission: dual blade, axe, scythe and whip ordinary profession identities passed.");
        }
        finally
        {
            foreach (var active in runtime.CurrentAdmissions)
            {
                await runtime.RetireActorAsync(active.Actor, 0, 0, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2));
                runtime.ConfirmRetirement(active.Actor);
            }
            await runtime.DisposeAsync();
        }
    }
}
