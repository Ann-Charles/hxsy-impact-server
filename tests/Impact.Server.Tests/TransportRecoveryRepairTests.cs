using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class TransportRecoveryRepairTests
{
    internal static void Run()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("recovery-policy"),
            [new(1, 1, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 1000)], clock);
        var player = world.RegisterPlayer(1, 1, new(0, 0), 100, 1000);
        var dead = world.RegisterPlayer(2, 2, new(0, 0), 0, 1000);
        uint Hp() => world.Snapshot().Actors.Single(a => a.ActorId == player.ActorId).CurrentHp;
        clock.Advance(TimeSpan.FromMilliseconds(9999));
        Require(Hp() == 100, "Recovery occurred before ten seconds.");
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(Hp() == 120 && Hp() == 120, "Standing pulse or duplicate observation changed the 2% result.");
        clock.Advance(TimeSpan.FromSeconds(1)); Require(Hp() == 140, "Standing recovery is not once per second.");
        Require(world.TrySetPlayerSitting(player, true, out _), "Out-of-combat sit failed.");
        clock.Advance(TimeSpan.FromSeconds(1)); Require(Hp() == 190, "Sitting recovery is not 5%.");
        Require(world.TrySetPlayerSitting(player, false, out _), "Stand failed.");
        var target = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
        Require(world.TryDamage(player, target.ActorId, 1, 2).Accepted, "Combat reset source failed.");
        clock.Advance(TimeSpan.FromMilliseconds(4999)); Require(Hp() == 190, "Combat did not suspend recovery.");
        clock.Advance(TimeSpan.FromMilliseconds(1)); Require(Hp() == 190, "Recovery started at combat exit.");
        clock.Advance(TimeSpan.FromMilliseconds(9999)); Require(Hp() == 190, "Post-combat delay ended early.");
        clock.Advance(TimeSpan.FromMilliseconds(1)); Require(Hp() == 210, "Post-combat ten-second pulse missing.");
        clock.Advance(TimeSpan.FromSeconds(30)); Require(Hp() == 230, "Delayed tick burst-healed elapsed time.");
        for (var i = 0; i < 50; i++) { clock.Advance(TimeSpan.FromSeconds(1)); _ = Hp(); }
        Require(Hp() == 1000 && world.Snapshot().Actors.Single(a => a.ActorId == dead.ActorId).CurrentHp == 0,
            "Recovery exceeded maximum or revived a dead player.");

        var resources = ClientResourceIdentity.OpenData(Directory.GetCurrentDirectory());
        var scripts = new ClientQuestSceneEventCatalog(resources);
        foreach (var (gatewayId, report, script) in new (uint, uint, uint)[] { (3, 103, 169), (4, 104, 170) })
        {
            var gateway = scripts.Gateways.Get(17).Gateways.Single(g => g.Id == gatewayId);
            Require(gateway.EventId == script && gateway.MatchesNativeReport(report) && !gateway.MatchesNativeReport(script),
                "Client report ID was confused with the authoritative transport event.");
            var graph = scripts.GetForMap(17, script);
            Require(graph.Graph is not null && graph.Graph.Events[script].Branches.SelectMany(b => b.Actions)
                .OfType<ScenePlayerTransport>().Any(t => t.MapId == 17), "Canonical snowfield transport graph is unavailable: " + graph.Diagnostic);
        }
        var catalog = new ClientItemUseCatalog(resources);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
        var inventory = new InventoryStore("work/tmp/unused-window-items.db", items.GetItem);
        var uses = new ItemUseStore(inventory.DatabasePath, inventory, catalog.GetByClientId, plans: catalog.Plan);
        foreach (var id in new uint[] { 40047, 40048, 40247 })
        {
            Require(uses.NativeWindowItem(id) == 6, "Canonical transport card did not resolve from its macro family.");
            var bag = new InventorySnapshot([new(0, 30)], [new(1, 1, 0, 0, id, 2)]);
            var profile = CharacterInitialProfile.Create(16384) with { Level = 99 };
            var state = new CharacterAssetSnapshot(bag, profile, 1, 0, 0);
            var context = new CharacterAssetMutationContext(state, () => throw new InvalidOperationException(),
                () => throw new InvalidOperationException(), _ => false, _ => false);
            var planned = uses.PlanNativeWindowMemory(context, 1, new(0, 0), id, 1000,
                new(profile.CurrentHp, profile.MaxHp, profile.MaxHp, profile.Level));
            Require(planned.Result == 6 && planned.Inventory.Items.Single().Quantity == 1 && bag.Items.Single().Quantity == 2,
                "Card proposal did not consume exactly one or mutated its source.");
        }
        Console.WriteLine("PASS standing/sitting recovery, combat delay, death, cap, no catch-up burst; snowfield report/event mapping and three transport-card definitions.");
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan time) => ticks += time.Ticks;
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
