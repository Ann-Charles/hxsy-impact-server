using System.Text.Json.Nodes;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static class SceneActivityTests
{
    private const string GameHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string IndexHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";

    public static Task Run()
    {
        ScheduledWorld();
        CanonicalOperationState();
        return Task.CompletedTask;
    }

    private static void ScheduledWorld()
    {
        var clock = new Clock();
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = "10210"; fields[1] = "N001001"; fields[10] = "3";
        var npc = new SceneBiologyDefinition(10210, "ordinary shop", null, "1", fields, 100, 1);
        var normal = SceneTestData.Placement(1, npc, 10, 10);
        var seasonal = SceneTestData.Placement(2, npc, 11, 10);
        var inactive = SceneTestData.Placement(3, npc, 12, 10);
        var inactiveFields = inactive.RawFields.ToArray(); inactiveFields[13] = "0";
        inactive = inactive with { RawFields = inactiveFields, SpawnDefinition = SceneSpawnDefinition.FromSource(inactiveFields, 8) };
        var map = new SceneMapData(2, "synthetic", "S002", [normal, seasonal, inactive], [], []);
        var schedules = new Dictionary<string, SceneActivitySchedule>();
        var activity = new SceneActivityPolicy([new("event", 2, 10210), new("event", 3, 10210)], () => schedules, "synthetic operator");
        var scene = ZoneSceneRuntime.CreateSharedScene(map, clock, activities: activity);
        var world = scene.World;
        var player = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var ordinaryId = Biology(world).Single().ActorId;
        Require(Biology(world).Single().PlacementId == 1 && world.ReadGeneratorStates().Count == 0,
            "An unknown activity state created seasonal actors or affected the ordinary NPC.");
        Require(scene.ActivityManagedPlacementCount == 1 && scene.InactiveActivityPlacementCount == 1,
            "An operation activity bypassed the archived initial0 gate.");

        schedules["event"] = new(true, clock.GetUtcNow().AddSeconds(10), clock.GetUtcNow().AddSeconds(20));
        clock.Set(9.999);
        Require(Biology(world).Length == 1, "A scheduled activity opened early.");
        clock.Set(10);
        var first = Biology(world).Single(actor => actor.PlacementId == 2);
        Require(world.TryCreateNpcShopContext(player, first.ActorId, 10210, true,
            new NpcDialogueOption(1, NpcDialogueActionKind.Shop, StoreId: 1), out var shop),
            "An open activity NPC could not create its authoritative shop context.");
        var view = new LocalSceneState(player.ActorId);
        Require(view.Advance(world.Snapshot(), new(10, 10)).Spawned.Count == 2,
            "Opening did not enter the shared AOI alongside the ordinary NPC.");
        Require(Biology(world).Length == 2 && Biology(world).Any(actor => actor.ActorId == ordinaryId),
            "Activity opening replaced an ordinary NPC or created an initially inactive stage.");
        clock.Set(20);
        var observation = world.TrySnapshot(player, out var atClose) ? atClose : throw new InvalidOperationException("Player lease vanished.");
        Require(Biology(world).Single().ActorId == ordinaryId
            && view.Advance(observation.Scene, new(10, 10)).Removed.SequenceEqual([first.ActorId])
            && NpcInteractionState.ValidateTarget(observation, first.ActorId, true, 10210) is null
            && world.ReadBiologyDeaths().Count == 0,
            "Closing retained the old NPC interaction, removed ordinary actors or manufactured a death/reward event.");
        RejectShop(world, shop!);
        schedules["event"] = new(true);
        var second = Biology(world).Single(actor => actor.PlacementId == 2);
        Require(second.ActorId != first.ActorId && second.ActorId > first.ActorId
            && world.TryDamage(player, first.ActorId, 1, 100).Error == SceneDamageError.UnknownTarget,
            "Reopening reused the old actor identity or accepted a stale target.");
        RejectShop(world, shop!);
        schedules.Clear();
        Require(Biology(world).Length == 1, "Missing operation state retained an open activity.");
    }

    private static void CanonicalOperationState()
    {
        var database = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(database)) { Console.WriteLine("SKIP canonical activity reference: local sample absent."); return; }
        var directory = Path.Combine("work", "tmp", "tests", "activities-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "activities.json");
        var clock = new Clock();
        var resources = new ClientResourceCatalog(database, GameHash, IndexHash);
        var catalog = new ClientSceneActivityCatalog(resources, path, GameHash, IndexHash,
            templatePath: Path.Combine("config", "scene-activities.example.json"), timeProvider: clock, startPolling: false);
        var map = new ClientSceneCatalog(database, GameHash, IndexHash).GetMap(2)!;
        var policy = catalog.GetPolicy(map)!;
        var scene = ZoneSceneRuntime.CreateSharedScene(map, clock, activities: policy);
        Require(!Biology(scene.World).Any(actor => actor.PlacementId is >= 347 and <= 354)
            && Biology(scene.World).Any(actor => actor.BiologyId == 10210)
            && Biology(scene.World).Count(actor => actor.PlacementId is >= 435 and <= 442) == 10
            && Biology(scene.World).Count(actor => actor.PlacementId == 436) == 3,
            "Closed Christmas included its unnamed member, removed the ordinary weapon shop, or guessed an unrelated unassigned activity.");
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        var christmas = json["maps"]![0]!["activities"]!.AsArray().Single(node => node!["key"]!.GetValue<string>() == "christmas")!;
        christmas["enabled"] = true;
        File.WriteAllText(path, json.ToJsonString());
        clock.Set(2);
        catalog.Reload();
        Require(Biology(scene.World).Count(actor => actor.PlacementId is >= 347 and <= 354) == 8,
            "An explicit operation opening omitted the mother/tree/thieves or failed its live refresh.");
        var old = Biology(scene.World).Where(actor => actor.PlacementId is >= 347 and <= 354).Select(actor => actor.ActorId).ToHashSet();
        File.WriteAllText(path, "{");
        clock.Set(4);
        catalog.Reload();
        Require(!Biology(scene.World).Any(actor => old.Contains(actor.ActorId)),
            "Malformed live state retained previously open seasonal actors.");
        File.WriteAllText(path, json.ToJsonString());
        clock.Set(6);
        catalog.Reload();
        Require(Biology(scene.World).Count(actor => actor.PlacementId is >= 347 and <= 354) == 8
            && !Biology(scene.World).Any(actor => old.Contains(actor.ActorId)),
            "A corrected operation state could not reopen with fresh identities.");
        clock.Set(11);
        Require(Biology(scene.World).Count(actor => actor.PlacementId is >= 347 and <= 354)==8,
            "A published activity assignment expired merely because no operator edit occurred.");
        catalog.Reload();
        Require(Biology(scene.World).Count(actor => actor.PlacementId is >= 347 and <= 354) == 8,
            "An explicit fresh snapshot did not restore the valid activity.");
        var good = json.ToJsonString();
        var missingHash = JsonNode.Parse(good)!;
        missingHash["maps"]![0]!.AsObject().Remove("sceneSourceSha256");
        var nullPlacement = JsonNode.Parse(good)!;
        nullPlacement["maps"]![0]!["activities"]![0]!["placements"]![0] = null;
        foreach (var malformed in new[]
        {
            missingHash.ToJsonString(),
            nullPlacement.ToJsonString(),
            good.Replace("\"sceneSourceSha256\":\"7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40\"", "\"sceneSourceSha256\":null", StringComparison.Ordinal),
            "{\"gameSha256\":\"" + GameHash + "\",\"packageIndexSha256\":\"" + IndexHash + "\",\"policySource\":\"operator\",\"maps\":[null]}",
            "{\"gameSha256\":\"" + GameHash + "\",\"packageIndexSha256\":\"" + IndexHash + "\",\"policySource\":\"operator\",\"maps\":[{\"mapClientId\":2,\"sceneKey\":\"S002\",\"sceneSourceSha256\":\"" + new string('a', 64) + "\",\"activities\":[null]}]}"
        })
        {
            File.WriteAllText(path, malformed);
            clock.Set(clock.GetTimestamp() / (double)TimeSpan.TicksPerSecond + 2);
            catalog.Reload();
            Require(!Biology(scene.World).Any(actor => actor.PlacementId is >= 347 and <= 354),
                "Missing source hash/null operation elements escaped validation instead of closing the activity.");
            File.WriteAllText(path, good);
            clock.Set(clock.GetTimestamp() / (double)TimeSpan.TicksPerSecond + 2);
            catalog.Reload();
            Require(Biology(scene.World).Count(actor => actor.PlacementId is >= 347 and <= 354) == 8,
                "An invalid nested operation entry permanently poisoned a corrected state.");
        }
        christmas["placements"]![0]!["biologyClientId"] = 1;
        File.WriteAllText(path, json.ToJsonString());
        clock.Set(clock.GetTimestamp() / (double)TimeSpan.TicksPerSecond + 2);
        catalog.Reload();
        Require(!Biology(scene.World).Any(actor => actor.PlacementId is >= 347 and <= 354),
            "Hot membership edits silently rebound archived placement references.");
        try { new ClientSceneActivityCatalog(resources, path, new string('a', 64), IndexHash); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Stale dataset identities were accepted.");
    }

    private static SharedSceneActor[] Biology(SharedSceneInstance world) =>
        world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();

    private static void RejectShop(SharedSceneInstance world, NpcShopContext context)
    {
        var executed = false;
        try { world.CommitNpcShopPurchase(context, true, () => { executed = true; return 1; }); }
        catch (NpcShopPurchaseException error) when (error.Error == NpcShopPurchaseError.InvalidContext)
        {
            Require(!executed, "Closing an activity still executed an old shop debit/credit transaction.");
            return;
        }
        throw new InvalidOperationException("A closed/reopened activity retained the previous shop context.");
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 10, 9, 0, 0, 0, TimeSpan.Zero).AddTicks(ticks);
        public void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
