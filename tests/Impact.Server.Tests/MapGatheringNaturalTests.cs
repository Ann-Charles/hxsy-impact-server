using System.Reflection;
using System.Buffers.Binary;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

internal static class MapGatheringNaturalTests
{
    internal static async Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var data = new ClientDataCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256);
        var items = new ClientItemCatalog(data, resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var catalogs = new MapGameplayCatalogs(resources, data);
        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(2)!;
        var skills = new ClientGatherSkillCatalog(resources).Definitions;
        var sources = map.Biology.Where(value => LocalSceneInteraction.IsGatherable(value.Definition)).ToArray();
        var inventory = new InventoryStore("work/tmp/map-gather-natural-20261016/absent.db", items.GetItem);
        var quests = NativeQuestStore.CreateCurrent(inventory.DatabasePath, resources, inventory, equipment);
        var bag = new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], []);
        var profile = equipment.Rebuild(CharacterInitialProfile.Create(4), bag).Profile;
        var framesMethod = typeof(GameQuestBusiness).Assembly.GetType("Impact.Game.GameMapBridge")!
            .GetMethod("QuestFrames", BindingFlags.Static | BindingFlags.NonPublic)!;
        var cases = 0; var taskCases = 0;
        Require(sources.Length > 0 && skills.Count > 0, "Canonical collection family disappeared.");
        foreach (var source in sources)
            foreach (var skill in skills)
            {
                var clock = new Clock();
                var local = map with { Biology = [source] };
                var worlds = new LocalSceneRegistry(2, _ => local, _ => new ScenePoint(source.X, source.Y), clock: clock);
                var scene = worlds.Get(2); var world = scene.Definition.World;
                var initialActors = world.Snapshot().Actors.Where(value => value.Kind == SceneActorKind.Biology).ToArray();
                var target = initialActors.First();
                var beforeRebirth = initialActors.Select(value => value.ActorId).ToHashSet();
                var game = Identity(ServiceKind.Game); var mapHost = Identity(ServiceKind.Map);
                await using var runtime = new MapRuntime(mapHost, game, worlds, resources.GameSha256,
                    resources.PackageIndexSha256, new NoAssetCosts());
                runtime.ConfigureGameplay(catalogs);
                var seed = new MapActorSeed(new(new(161, 191), game, 1, "gather-natural"),
                    new(Identity(ServiceKind.Gateway), 1, Guid.NewGuid(), ClientEndpoint.Zone), 2, 0, 191, 0,
                    profile, new(0, 0, 0, 0), bag, [], [], new Dictionary<ushort, ushort>(), target.Position,
                    profile.CurrentHp, resources.GameSha256, resources.PackageIndexSha256);
                // Use real Map scene construction/qualification, not a standalone
                // world that omits the five-service death admission gate.
                var admission = runtime.PrepareActor(Guid.NewGuid(), seed);
                ScenePlayerLease? lease = null;
                try
                {
                    lease = world.RegisterPlayer(seed.ActorId, 191, target.Position, profile.CurrentHp, profile.MaxHp,
                        preparedLeaseToken: admission.Actor.LeaseToken, preparedIncarnation: admission.Actor.Incarnation);
                    Require(world.TryBeginGather(lease.Value, target.ActorId, skill, 1.5f, out _, out var refusal),
                        $"Gather refused {source.ClientKey}/{skill.SkillId}: {refusal}");
                    clock.Set(skill.PreparationTenths / 10d - .001); world.AdvanceScheduledFrame();
                    Require(world.AdvanceGather(lease.Value, out _, out _) is null
                        && runtime.ReadNaturalEvents(admission.Actor.Scene, 0).Count == 0,
                        "Collection committed before its cast deadline.");
                    clock.Set(skill.PreparationTenths / 10d); world.AdvanceScheduledFrame();
                    Require(world.AdvanceGather(lease.Value, out _, out var reason) == true,
                        $"Actual Map source blocked canonical collection {source.ClientKey}/{skill.SkillId}: {reason}");
                    var events = runtime.ReadNaturalEvents(admission.Actor.Scene, 0);
                    Require(events.Count == 1 && events[0].TaskOnly && events[0].FixedDrops.Count == 0
                        && events[0].RewardOwner == seed.Owner && events[0].OwnerSequence == 1
                        && events[0].Death.KillerLease == lease && !world.IsGathering(lease.Value)
                        && world.ReadBiologyDeaths().Count == 1,
                        "Collection lost its exact owner, task-only event or one-shot death.");
                    Require(world.AdvanceGather(lease.Value, out _, out _) is null
                        && runtime.ReadNaturalEvents(admission.Actor.Scene, 0).Single().SourceId == events[0].SourceId,
                        "Repeated collection created another natural source.");
                    // Exact current task is a fixture for the generic task-death
                    // consumer; the production classification contains no IDs.
                    if (source.BiologyClientId == 40334)
                    {
                        VerifyTask(events[0]); taskCases++;
                    }
                    runtime.ConfirmNaturalEvent(admission.Actor.Scene, events[0].SourceId, events[0].Sequence);
                    Require(runtime.ReadNaturalEvents(admission.Actor.Scene, 0).Count == 0,
                        "Acknowledged collection source remained retained.");
                    // Death notification releases the generator on its own
                    // scheduled cleanup frame; rebirth starts at that dispatch.
                    clock.Set(skill.PreparationTenths / 10d + 1); world.AdvanceScheduledFrame();
                    clock.Set(skill.PreparationTenths / 10d + source.SpawnDefinition!.RebornSeconds!.Value + 5);
                    world.AdvanceScheduledFrame();
                    Require(world.Snapshot().Actors.Any(value => value.Kind == SceneActorKind.Biology
                        && value.IsAlive && !beforeRebirth.Contains(value.ActorId)),
                        $"Collection did not replenish {source.ClientKey}/{skill.SkillId}; reborn={source.SpawnDefinition.RebornSeconds}; "
                        + System.Text.Json.JsonSerializer.Serialize(world.ReadGeneratorStates()) + "; deaths="
                        + System.Text.Json.JsonSerializer.Serialize(world.ReadBiologyDeaths()));
                    cases++;
                }
                finally
                {
                    foreach (var pending in runtime.ReadNaturalEvents(admission.Actor.Scene, 0))
                        runtime.ConfirmNaturalEvent(admission.Actor.Scene, pending.SourceId, pending.Sequence);
                    if (lease is { } player) world.DetachPlayer(player);
                    runtime.AbortPreparedActor(admission);
                }
            }
        Require(taskCases > 0, "Canonical mushroom task fixture was not exercised.");
        Console.WriteLine($"VERIFIED actual Map collection gate: {sources.Length} placements x {skills.Count} cast variants = {cases}; deadline, exact task-only owner, no ordinary drops, one death, ACK, generator replenishment; {taskCases} canonical task deliveries/Ready/item notifications/replays.");

        void VerifyTask(MapNaturalDeath death)
        {
            long nextItem = 1;
            var before = bag with { Items = [new(1, 191, 0, 0, 30298, 2, Field58: 1)] };
            var state = new CharacterAssetSnapshot(before, profile, 1, 0, 0)
            { Quests = CharacterQuestAssetState.Empty with { Progress = new Dictionary<uint, QuestProgress>
                { [3238] = new(3238, QuestStatus.Active, 1) } } };
            CharacterAssetMutationContext Context() => new(state, () => ++nextItem,
                () => throw new InvalidOperationException("Unexpected overflow."), _ => false, _ => false);
            var result = quests.PlanOwnedDeathsMemory(Context(), 161, 191, player: death.Death.KillerLease!.Value.ActorId,
                records: [death.Death], scene: new(death.Scene.MapKey, death.Scene.InstanceId), now: 1000, deathDraw: _ => () => 0);
            Require(result.Inventory.Items.Single(value => value.TemplateId == 30299).Quantity == 1
                && result.Quests!.Progress[3238].Status == QuestStatus.Ready && result.Profile == profile,
                "Task-only gathering failed to auto-deliver, refresh Ready or preserve ordinary XP.");
            var frames = (byte[][])framesMethod.Invoke(null, [result.Result])!;
            Require(frames.Any(frame => QuestNaturalInventoryTests.Goal(frame, 3238, 2, 40334, 1)),
                "Collection omitted its server task-goal update.");
            var address = result.Inventory.Items.Single(value => value.TemplateId == 30299);
            Require(InventoryStatePublisher.Prepare(before, result.Inventory, inventory.GetDefinition).Any(frame =>
                BinaryPrimitives.ReadUInt16LittleEndian(frame) == InventoryPackets.QuantityUpdateMessage
                && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(4)) == address.Slot
                && BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(6)) == 1),
                "Collection omitted the separate item-bound trace notification.");
            state = state with { Inventory = result.Inventory, Quests = result.Quests! };
            var replay = quests.PlanOwnedDeathsMemory(Context(), 161, 191, death.Death.KillerLease!.Value.ActorId,
                [death.Death], new(death.Scene.MapKey, death.Scene.InstanceId), 1001, _ => () => 0);
            Require(!replay.Changed && replay.Inventory == result.Inventory,
                "Replayed collection duplicated its item or task change.");
        }
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }
    private sealed class NoAssetCosts : IMapGameAssets
    {
        public Task<MapAssetCostResult> CommitCostAsync(MapAssetCostRequest request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("Collection source qualification must not mutate Game assets.");
    }
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
