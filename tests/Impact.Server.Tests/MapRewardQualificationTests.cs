using System.Reflection;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static class MapRewardQualificationTests
{
    internal static async Task CanonicalMapEntryAndDeathIsolation()
    {
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        var resources = new ClientResourceCatalog(database, ClientPlayerAttributeCatalog.CurrentGameSha256,
            ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var data = new ClientDataCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var maps = new ClientSceneCatalog(database, resources.GameSha256, resources.PackageIndexSha256);
        var entries = new ClientSceneEntryCatalog(resources);
        var worlds = new LocalSceneRegistry(1, maps.GetMap,
            map => entries.Resolve(map.MapClientId, map.SceneKey).Position);
        var catalogs = new MapGameplayCatalogs(resources, data);
        var canonical = worlds.Get(3);
        var definitions = new Dictionary<uint, MonsterRewardDefinition>();
        var gaps = new Dictionary<uint, string>();
        foreach (var biology in canonical.Map!.Biology.Select(value => value.Definition).DistinctBy(value => value.ClientId)
            .Where(value => LocalSceneInteraction.FromDefinition(value).Type == 5))
            if (catalogs.Rewards.TryGet(biology.ClientId, out var definition, out var reason))
                definitions.Add(biology.ClientId, definition);
            else gaps.Add(biology.ClientId, reason!);
        var map3QualifiedCount = definitions.Count;
        Require(gaps.Count > 0,
            $"Current map3 no longer exercises complete reward qualification gaps: qualified={definitions.Count}.");
        var unsupported = gaps.First();
        // A map may contain only currently unqualified reward sources. Select a
        // complete neighbour-map source for the independent-death fixture rather
        // than requiring map3 itself to contain a qualified success example.
        if (definitions.Count == 0)
            foreach (var biology in maps.GetMap(2)!.Biology.Select(value => value.Definition).DistinctBy(value => value.ClientId)
                .Where(value => LocalSceneInteraction.FromDefinition(value).Type == 5))
                if (catalogs.Rewards.TryGet(biology.ClientId, out var definition, out _))
                { definitions.Add(biology.ClientId, definition); break; }
        Require(definitions.Count > 0, "Current canonical maps provide no complete source for independent reward isolation.");
        var qualified = definitions.First();
        Require(!catalogs.Rewards.TryGet(unsupported.Key, out var refused, out var diagnostic) && refused is null
            && diagnostic == unsupported.Value && diagnostic.Contains($"biology={unsupported.Key}", StringComparison.Ordinal),
            "Reward gap lost its stable canonical source diagnostic.");
        try { _ = catalogs.Rewards.Get(unsupported.Key); throw new InvalidOperationException("Strict Get fabricated an incomplete reward."); }
        catch (InvalidDataException error) { Require(error.Message == diagnostic, "Strict Get changed the qualified refusal."); }

        var equipment = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var itemCatalog = new ClientItemCatalog(data, resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, itemCatalog.GetItem, new(resources));
        var profile = attributes.Rebuild(CharacterInitialProfile.Create(4), equipment).Profile;
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map); var gateway = Identity(ServiceKind.Gateway);
        await using (var runtime = new MapRuntime(map, game, worlds, resources.GameSha256,
            resources.PackageIndexSha256, new NoAssetCosts()))
        {
            runtime.ConfigureGameplay(catalogs);
            var root = Guid.NewGuid();
            var seed = new MapActorSeed(new(new(1, 1), game, 1, "reward-qualification"),
                new(gateway, 1, Guid.NewGuid(), ClientEndpoint.Zone), 3, 0, 1, 0, profile, new(0, 0, 0, 0),
                equipment, [], [], new Dictionary<ushort, ushort>(), canonical.LandingPoint!.Value,
                profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256);
            var admission = runtime.PrepareActor(root, seed);
            try
            {
                Require(runtime.PrepareActor(root, seed) == admission && runtime.PendingActorCount == 1
                    && runtime.SceneFaults.Count == 0, "An unrelated unsupported reward blocked or faulted canonical map3 admission/replay.");
            }
            finally { runtime.AbortPreparedActor(admission); }
        }

        // Real Map reward admission on a small deterministic world. Biology IDs
        // and complete recipes above come from current map3, never a success list.
        var sceneIdentity = new SceneInstanceIdentity(canonical.Map.SceneKey, 0, 1, map);
        var sourceType = typeof(MapRuntime).Assembly.GetType("Impact.Map.Runtime.MapNaturalEventSource", throwOnError: true)!;
        var source = (ISceneDeathRewardAdmission)Activator.CreateInstance(sourceType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [sceneIdentity, definitions, gaps], null)!;
        var world = new SharedSceneInstance(new(canonical.Map.SceneKey),
            [new(1, unsupported.Key, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10),
             new(2, qualified.Key, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10)]);
        world.SetDeathRewardAdmission(source);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var bad = world.Snapshot().Actors.Single(value => value.BiologyId == unsupported.Key);
        var good = world.Snapshot().Actors.Single(value => value.BiologyId == qualified.Key);
        var rejectedBatch = source.TryReserve(world.Key,
            [Death(good, 1), Death(bad, 2)], TimeSpan.Zero, 0);
        Require(rejectedBatch is null && ReadEvents().Count == 0,
            "A mixed complete/incomplete reward cut partially admitted an earlier source.");
        var before = world.Snapshot();
        Require(world.TryDamage(player, bad.ActorId, 10, 1).Error == SceneDamageError.RewardBackpressure
            && world.TryDamage(player, bad.ActorId, 10, 1).Error == SceneDamageError.RewardBackpressure,
            "Unsupported complete reward was silently converted into a committed death/partial XP.");
        var unchanged = world.Snapshot();
        Require(unchanged.Actors.Single(value => value.ActorId == bad.ActorId).CurrentHp == 10
            && unchanged.Version == before.Version && world.ReadBiologyDeaths().Count == 0
            && ReadEvents().Count == 0, "Failed reward qualification mutated HP, death or accepted natural rewards.");
        var failures = (IReadOnlyList<string>)sourceType.GetMethod("DrainQualificationRejections",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, null)!;
        Require(failures.Count == 1 && failures[0].Contains(diagnostic!, StringComparison.Ordinal),
            "Causal reward refusal omitted the source gap or produced unbounded repeated diagnostics.");
        Require(world.TryDamage(player, good.ActorId, 10, 1).Change is { AfterHp: 0, Death: not null },
            "A's unsupported reward blocked an independent complete monster reward.");
        var accepted = ReadEvents();
        Require(accepted.Count == 1 && accepted[0].Death.FinalActor.BiologyId == qualified.Key
            && accepted[0].Death.FinalActor.CurrentHp == 0 && world.ReadBiologyDeaths().Count == 1,
            "Qualified death did not retain exactly one complete original natural source.");
        Console.WriteLine($"VERIFIED canonical map3: qualified={map3QualifiedCount}, unqualified={gaps.Count}; entry/replay succeeds, unsupported complete reward rejects before death, independent canonical qualified death accepted once.");
        Console.WriteLine("Canonical refused source: " + diagnostic);

        IReadOnlyList<MapNaturalDeath> ReadEvents() => (IReadOnlyList<MapNaturalDeath>)sourceType.GetMethod("Read",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, [0L])!;
        static SceneBiologyDeathRecord Death(SharedSceneActor actor, long sequence) => new(new(sequence, actor.ActorId, 1),
            Guid.NewGuid(), actor with { CurrentHp = 0 }, TimeSpan.Zero, SceneBiologyDeathPhase.CorpseRetention);
    }

    private sealed class NoAssetCosts : IMapGameAssets
    {
        public Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Reward qualification must not request any asset mutation.");
    }
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Require(bool accepted, string message) { if (!accepted) throw new InvalidOperationException(message); }
}
