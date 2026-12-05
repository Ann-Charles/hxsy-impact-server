using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class RuntimeConfigurationTests
{
    public static async Task Run()
    {
        using var directory = new SqliteTestDirectory("runtime-config-tests");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        await using var configuration = new ServerRuntimeConfiguration(path);
        await using var strength = new StrengtheningConfiguration(configuration);
        Sql(path, "UPDATE server_runtime_settings SET policy_json=json_remove(policy_json,'$.HealthCheckpointMilliseconds','$.HealthCheckpointBatchSize');");
        Require(ServerRuntimeConfiguration.Read(path).Runtime.HealthCheckpointMilliseconds == 0,
            "Existing policy JSON without HP settings enabled periodic online saves.");
        configuration.Reload();
        var initial = configuration.Current;
        Require(initial.Runtime == new ServerRuntimePolicy(), "Migration did not preserve previous operating defaults.");
        using (var db = Open(path)) using (var tx = db.BeginTransaction(deferred: true))
        {
            var frozen = configuration.Capture(tx);
            // This transaction is still only an in-memory policy capture, not a separate database read.
            var next = configuration.Update(new(initial.Revision, initial.Runtime with
            { DropLifetimeMilliseconds = 30000, MallUnitPrice = 75, MonsterExperienceBasisPoints = 20000 }, "fixture"));
            Require(next.Revision > initial.Revision && configuration.Capture(tx) == frozen && frozen.Runtime.DropLifetimeMilliseconds == 120000,
                "Reload changed the policy of an existing business transaction.");
        }
        Expect<InvalidDataException>(() => configuration.Update(new(initial.Revision, initial.Runtime, "stale editor")));
        Expect<InvalidDataException>(() => configuration.Update(new(configuration.Current.Revision, configuration.Current.Runtime with { DespawnRadius = 1 }, "bad range")));
        var previous = configuration.Current;
        Sql(path, "UPDATE server_runtime_settings SET policy_json='{}';");
        Expect<JsonException>(() => configuration.Reload());
        Require(configuration.Current == previous, "Malformed settings replaced the previous valid snapshot.");
        Sql(path, "UPDATE server_runtime_settings SET policy_json=$json;", JsonSerializer.Serialize(previous.Runtime));
        configuration.Reload();
        Sql(path, "UPDATE strengthening_settings SET maximum_batch=17;");
        var deadline = DateTime.UtcNow.AddSeconds(6);
        while (strength.Current.MaximumBatch != 17 && DateTime.UtcNow < deadline) await Task.Delay(100);
        Require(strength.Current.MaximumBatch == 17 && configuration.Current.Strengthening == strength.Current,
            "The unified poller did not publish strengthening changes.");
        characters.Initialize();
        Require(ServerRuntimeConfiguration.Read(path).Runtime.MallUnitPrice == 75, "Restart migration overwrote saved settings.");
        Require(ServerRuntimePolicy.ScaleExperience(3, 15000) == 4 && ServerRuntimePolicy.ScaleExperience(46, 20000) == 92
            && ServerRuntimePolicy.ScaleExperience(46, 0) == 0, "Experience fixed-point rounding/source disabling differs.");
        Expect<InvalidDataException>(() => ServerRuntimePolicy.ScaleExperience(ulong.MaxValue, 1000000));
        await VerifyApi(path, configuration);
        VerifyView(configuration);
        VerifyLegacyImport(directory.Path);
        directory.Complete();
    }

    private static async Task VerifyApi(string path, ServerRuntimeConfiguration configuration)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        using var cancellation = new CancellationTokenSource();
        var running = new LocalAuthenticationHost(new(new(path)), port, configuration: configuration).RunAsync(cancellation.Token);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try { using var health = await http.GetAsync("/health"); if (health.IsSuccessStatusCode) break; }
                catch (HttpRequestException) when (attempt < 30) { }
                if (attempt >= 30) throw new InvalidOperationException("Configuration API did not start.");
                await Task.Delay(50);
            }
            var before = configuration.Current;
            var edit = new ServerConfigurationEdit(before.Revision, before.Runtime with
            { QuestExperienceBasisPoints = 15000, HealthCheckpointMilliseconds = 300000, HealthCheckpointBatchSize = 512 }, "API fixture");
            using var refused = await http.PostAsJsonAsync("/api/gm/configuration", edit);
            Require(refused.StatusCode == HttpStatusCode.Forbidden && configuration.Current == before, "Config write lacked the local GM guard.");
            http.DefaultRequestHeaders.Add("X-Impact-Local-Gm", "1");
            using var response = await http.PostAsJsonAsync("/api/gm/configuration", edit);
            Require(response.IsSuccessStatusCode, "Valid GM configuration edit was refused.");
            var saved = await response.Content.ReadFromJsonAsync<ServerConfigurationSnapshot>();
            Require(saved!.Runtime.QuestExperienceBasisPoints == 15000 && saved.Revision > before.Revision
                && saved.Runtime.HealthCheckpointMilliseconds == 300000 && saved.Runtime.HealthCheckpointBatchSize == 512,
                "GM save did not load the committed health checkpoint/experience snapshot.");
            using var stale = await http.PostAsJsonAsync("/api/gm/configuration", edit);
            Require(stale.StatusCode == HttpStatusCode.Conflict, "Stale browser edit overwrote a newer configuration.");
            using var disabled = await http.PostAsJsonAsync("/api/gm/configuration",
                new ServerConfigurationEdit(saved.Revision, saved.Runtime with { HealthCheckpointMilliseconds = 0 }, "Disable online HP saves"));
            var disabledSnapshot = await disabled.Content.ReadFromJsonAsync<ServerConfigurationSnapshot>();
            Require(disabled.IsSuccessStatusCode && disabledSnapshot!.Runtime.HealthCheckpointMilliseconds == 0
                && configuration.Current.Runtime.HealthCheckpointMilliseconds == 0,
                "GM zero interval did not disable online periodic HP saves.");
            using var partial = await http.PostAsJsonAsync("/api/gm/configuration", new { expectedRevision = saved.Revision, runtime = new { mallUnitPrice = 1 }, reason = "partial" });
            Require(partial.StatusCode == HttpStatusCode.BadRequest, "Partial runtime policy silently acquired fallback defaults.");
            using var reload = await http.PostAsJsonAsync("/api/gm/configuration/reload", new { });
            Require(reload.IsSuccessStatusCode, "Unified manual reload endpoint failed.");
            using var read = await http.GetAsync("/api/gm/configuration");
            Require(read.IsSuccessStatusCode, "Current configuration cannot be read by the GM tool.");
        }
        finally { cancellation.Cancel(); await running; }
    }

    private static void VerifyView(ServerRuntimeConfiguration configuration)
    {
        var initial = configuration.Current;
        var definition = ZoneSceneRuntime.CreateSharedScene(null, runtimePolicy: () => configuration.Current.Runtime.ApplyTo(new()));
        var view = new LocalSceneState(1);
        var actors = new[] {
            new SharedSceneActor(0xC0000000, SceneActorKind.Biology, 1, 1, new(10,0), 1,100,100,false),
            new SharedSceneActor(0xC0000001, SceneActorKind.Biology, 2, 1, new(50,0), 1,100,100,false)
        };
        Require(view.Advance(new(TimeSpan.Zero, 1, actors), new(0, 0), runtimePolicy: definition.RuntimePolicy).Spawned.Count == 2, "Initial view differs.");
        var world = definition.World;
        configuration.Update(new(initial.Revision, initial.Runtime with { MaximumVisibleActors = 1, TickMilliseconds = 100, AutomaticCombatTickMilliseconds = 50 }, "live view"));
        var changed = view.Advance(new(TimeSpan.FromSeconds(1), 2, actors), new(0, 0), runtimePolicy: definition.RuntimePolicy);
        Require(changed.Removed.SequenceEqual(new uint[] { 0xC0000001 }) && view.VisibleActors.Count == 1
            && definition.RuntimePolicy.TickMilliseconds == 100 && definition.RuntimePolicy.AutomaticCombatTickMilliseconds == 50
            && ReferenceEquals(definition.World, world), "Hot reload did not reduce an existing view or rebuilt the world.");
        var next = configuration.Current;
        configuration.Update(new(next.Revision, next.Runtime with { SpawnRadius = 5, DespawnRadius = 6 }, "reduce radius"));
        Require(view.Advance(new(TimeSpan.FromSeconds(2), 3, actors), new(0, 0), runtimePolicy: definition.RuntimePolicy).Removed.Count == 1,
            "Reloaded radius did not remove actors from an existing view.");
    }

    private static void VerifyLegacyImport(string directory)
    {
        var path = Path.Combine(directory, "legacy.db"); new CharacterStore(path).Initialize();
        var json = Path.Combine(directory, "mall.local.json"); File.WriteAllText(json, "{\"UnitPrice\":81,\"RecommendedCount\":4}");
        ServerRuntimeConfiguration.ImportLegacyMall(path, json);
        Require(ServerRuntimeConfiguration.Read(path).Runtime is { MallUnitPrice: 81, MallNewArrivalCount: 4 }, "Former JSON policy was not migrated.");
        File.WriteAllText(json, "invalid");
        ServerRuntimeConfiguration.ImportLegacyMall(path, json);
        Require(ServerRuntimeConfiguration.Read(path).Runtime.MallUnitPrice == 81, "Imported JSON remained an active parallel source.");
        var editedPath = Path.Combine(directory, "edited-before-import.db");
        new CharacterStore(editedPath).Initialize();
        Sql(editedPath, "UPDATE server_runtime_settings SET policy_json=$json;", JsonSerializer.Serialize(new ServerRuntimePolicy(MallUnitPrice: 90)));
        ServerRuntimeConfiguration.ImportLegacyMall(editedPath, json);
        Require(ServerRuntimeConfiguration.Read(editedPath).Runtime.MallUnitPrice == 90,
            "First startup read the former JSON or overwrote an existing direct database edit.");
    }

    private static SqliteConnection Open(string path) { var db = new SqliteConnection($"Data Source={path}"); db.Open(); return db; }
    private static void Sql(string path, string sql, string? json = null)
    { using var db = Open(path); using var command = db.CreateCommand(); command.CommandText = sql; if (json is not null) command.Parameters.AddWithValue("$json", json); command.ExecuteNonQuery(); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
