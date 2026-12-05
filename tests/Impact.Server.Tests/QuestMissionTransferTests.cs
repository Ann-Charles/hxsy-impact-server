using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Service.Contracts;

internal static class QuestMissionTransferTests
{
    public static async Task Run()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var scenes = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var events = new ClientQuestSceneEventCatalog(resources);
        var map = scenes.GetMap(622)!;
        var clock = new Clock();
        var worlds = new LocalSceneRegistry(2, scenes.GetMap, m => new ClientSceneEntryCatalog(resources).Resolve(m.MapClientId,m.SceneKey).Position,
            clock: clock);
        await using var runtime = new MapRuntime(Identity(ServiceKind.Map), Identity(ServiceKind.Game), worlds,
            resources.GameSha256, resources.PackageIndexSha256, new NoAssetCosts());
        runtime.ConfigureGameplay(new(resources, new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256)));
        var original = new MapGameTransferIntent(Guid.NewGuid(), 622, 21, 0, 191, true);
        var destination = runtime.PrepareTransferDestination(original);
        var world = worlds.Get(622,191).Definition.World;
        var states = world.ReadGeneratorStates();
        var entries = events.QualifyMissionEntry(622, destination.Position, states);
        Console.WriteLine($"Landing={destination.Position}; immediate={string.Join(',',entries.Select(e=>e.EventId))}; controllers={string.Join(',',states.Keys)}");
        var entry = events.Gateways.Get(622).Gateways.Single(g=>g.EventId==1);
        Require(entries.All(g=>g.Contains(destination.Position))
            && events.QualifyMissionEntry(622,entry.Center,states).Any(g=>g.EventId==1)
            && states.ContainsKey(1) && states.ContainsKey(3) && states.ContainsKey(5),
            "The actual modern transfer still lacks its landing graph's exact generator controllers.");
        Require(states.ContainsKey(9) && states.ContainsKey(13), "Mapped presentation-only metadata still suppresses population.");
        Require(events.GetForMap(622,303).Graph is not null && events.GetForMap(622,251).Graph is not null,
            "Public presentation/condition capabilities were not shared by sibling gateways.");
        Reject(() => events.QualifyMissionEntry(622, entry.Center, states.Where(p => p.Key != 1).ToDictionary()), "placements=1");
        Reject(() => runtime.PrepareTransferDestination(original with { AreaId=uint.MaxValue }), "normal-area");
        var repeat = runtime.PrepareTransferDestination(original);
        Require(repeat == destination && ReferenceEquals(world,worlds.Get(622,191).Definition.World)
            && !ReferenceEquals(world,worlds.Get(622,192).Definition.World), "Transfer qualification changed landing/instance identity or mixed private worlds.");
        var plans = CandidateSceneGeneratorLifecycle.QualifyPopulation(map);
        Require(CandidateSceneGeneratorLifecycle.Qualify(map).ContainsKey(1),
            "Canonical boss lifecycle still has a falsely inferred motion/event dependency.");
        Require(plans[1].Hooks[10].RootEventId==201 && plans[1].Hooks[27].RootEventId==205
            && plans[3].IdleMotion==203, "Supported roots did not replace retained gaps.");
        Require(world.TryResumeGenerator(1), "The admitted boss generator cannot be activated by the real entry event.");
        var boss = world.Snapshot().Actors.Single(a => a.PlacementId==1);
        Require(boss.IsAlive && world.ReadGeneratorStates()[1].CurrentAmount==1,
            "Entry retained an empty generator shell instead of producing its canonical actor.");
        Require(world.TryResumeGenerator(1) && world.Snapshot().Actors.Count(a => a.PlacementId==1)==1,
            "Repeated entry activation duplicated the existing boss incarnation.");
        Require(plans[6].IdleMotion == 1001 && !plans[6].DeferredHooks.ContainsKey(28),
            "Canonical idle motion was borrowed as an NPC interaction event.");
        Console.WriteLine($"Modern mission transfer: map622/area21 landing, controllers={states.Count}; actual actor birth/idempotence, private instance separation and missing-owner refusal PASS.");
    }
    private static void Reject(Action action,string reason)
    {
        try { action(); } catch (InvalidDataException error) when(error.Message.Contains(reason,StringComparison.Ordinal)) {return;}
        throw new InvalidOperationException("Expected qualification refusal: "+reason);
    }
    private static ServiceInstanceIdentity Identity(ServiceKind kind)=>new(kind,Guid.NewGuid(),Guid.NewGuid());
    private static void Require(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}
    private sealed class NoAssetCosts:IMapGameAssets
    {
        public Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request,CancellationToken cancellationToken)
            =>throw new InvalidOperationException("Transfer admission must not mutate Game assets.");
    }
    private sealed class Clock:TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency=>TimeSpan.TicksPerSecond;
        public override long GetTimestamp()=>ticks;
        public override DateTimeOffset GetUtcNow()=>DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan by)=>ticks+=by.Ticks;
    }
}
