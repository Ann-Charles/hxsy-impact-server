using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class LocalSceneRegistryTests
{
    public static Task Run()
    {
        var attempts = 0;
        var registry = new LocalSceneRegistry(2, id =>
        {
            Interlocked.Increment(ref attempts);
            return id is 2 or 3 or 4 ? new(id, "synthetic", id == 4 ? "S003" : $"S{id:000}", [], [], []) : null;
        }, _ => new(10, 20));
        var parallel = Enumerable.Range(0, 8).Select(_ => Task.Run(() => registry.Get(3))).ToArray();
        Task.WaitAll(parallel);
        Require(attempts == 1 && parallel.All(t => ReferenceEquals(t.Result, parallel[0].Result)),
            "Concurrent entry constructed duplicate map worlds.");
        var third = registry.Get(3);
        var alias = registry.Get(4);
        Require(!ReferenceEquals(third.Definition.World, alias.Definition.World)
            && third.MapClientId == 3 && alias.MapClientId == 4 && third.Map!.SceneKey == alias.Map!.SceneKey,
            "Maps sharing a scene resource collapsed their world identities.");
        var player = third.Definition.World.RegisterPlayer(1, 1, new(10, 20), 100, 100);
        Require(!alias.Definition.World.Snapshot().Actors.Any(a => a.Kind == SceneActorKind.Player),
            "Player membership leaked between maps.");
        third.Definition.World.DetachPlayer(player);
        Require(registry.Select(new(3, "S003", 0, new(15, 25), 1)) == third,
            "Saved original map ID did not select the shared world.");
        Reject(() => registry.Select(new(3, "S004", 0, new(10, 20), 1)));
        Reject(() => registry.Select(new(3, "S003", 77, new(10, 20), 1)));
        Reject(() => registry.Select(new(3, "S003", 0, new(9000, 20), 1)));
        Reject(() => registry.Get(999));
        Reject(() => registry.Get(999));
        Require(registry.Loaded.Count == 2, "A failed map left a partial world in the live timer registry.");
        VerifyCanonicalMaps();
        return Task.CompletedTask;
    }

    private static void VerifyCanonicalMaps()
    {
        const string database = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
        const string index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var catalog = new ClientSceneCatalog(database, game, index);
        var references = catalog.GetMapReferences();
        Require(references.Count == 989 && references.Select(m => m.SceneKey).Distinct().Count() == 975,
            "Canonical original map IDs/resources were not enumerated without a per-map whitelist.");
        var points = new ClientSceneEntryCatalog(new(database, game, index));
        var clock = new Clock();
        var worlds = new LocalSceneRegistry(2, catalog.GetMap,
            map => points.Resolve(map.MapClientId, map.SceneKey).Position, clock: clock);
        foreach (var id in new ushort[] { 1, 3, 4 })
        {
            var world = worlds.Get(id);
            Require(world.Map!.MapClientId == id && world.LandingPoint is { } point && LocalSceneRegistry.ValidPosition(point),
                "Another canonical map used the old fixed S002 landing point.");
            var actors = world.Definition.World.Snapshot().Actors;
            var states = world.Definition.World.ReadGeneratorStates();
            Require(actors.Count > 0, $"Map {id} did not load its usable biology placements.");
            Console.WriteLine($"PASS canonical map {id}/{world.Map.SceneKey}: placements={world.Definition.PlacementCount}, actors={actors.Count}, generators={states.Count}, landing={world.LandingPoint}");
            if (id == 1) continue; // Town entry/placements, wild combat tested on both other maps.
            var victim = actors.First(a => a.IsOffensiveTarget && a.IsAlive && states.ContainsKey(a.PlacementId)
                && LocalSceneInteraction.FromDefinition(world.Map.Biology.Single(s => s.ClientId == a.PlacementId).Definition).Type == 5);
            var initial = states[victim.PlacementId].CurrentAmount;
            var lease = world.Definition.World.RegisterPlayer(id, id, victim.Position, 100, 100);
            Require(world.Definition.World.TryDamage(lease, victim.ActorId, victim.CurrentHp, 1000).Change?.Death is not null,
                $"Map {id} ordinary biology did not own its death lifecycle.");
            clock.Advance(.5);
            var afterCleanup = world.Definition.World.ReadGeneratorStates()[victim.PlacementId];
            if (afterCleanup.NextDueAt is { } due) clock.Advance((due - world.Definition.World.Snapshot().Elapsed).TotalSeconds);
            var restored = world.Definition.World.Snapshot().Actors;
            Require(restored.Any(a => a.PlacementId == victim.PlacementId && a.ActorId != victim.ActorId && actors.All(old => old.ActorId != a.ActorId))
                && world.Definition.World.ReadGeneratorStates()[victim.PlacementId].CurrentAmount == initial,
                $"Map {id} ordinary death did not replenish its resource population with a fresh ID.");
            world.Definition.World.DetachPlayer(lease);
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(double seconds) => ticks += TimeSpan.FromSeconds(seconds).Ticks;
    }
    private static void Reject(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Invalid map identity/location was admitted."); }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
