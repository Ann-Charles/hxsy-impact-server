using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Npgsql;

// Explicit integration group against the selected five-service development fleet.
// No compatibility server is constructed and no test-only wire opcode is added.
internal static partial class FiveServiceLiveProtocolTests
{
    private static readonly string Evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_LIVE_EVIDENCE_DIRECTORY")
        ?? Path.Combine(Directory.GetCurrentDirectory(), "work/tmp/five-service-concentrated-tests-20261015"));
    private sealed record Sample(int Players, string Phase, long Character, string Operation, double Milliseconds);
    private static readonly ConcurrentQueue<Sample> samples = new();
    private static readonly HttpClient http = new(new HttpClientHandler { UseProxy = false }) { BaseAddress = new("http://127.0.0.1:6545"), Timeout = TimeSpan.FromSeconds(60) };
    internal static async Task Run()
    {
        var count = int.TryParse(Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_LIVE_PLAYERS"), out var configured) ? configured : 10;
        Require(count is >= 2 and <= 100, "Live protocol player count must be 2..100.");
        var shopOnly = Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_LIVE_SHOP_ONLY") == "1";
        var stopFleet = !shopOnly && Environment.GetEnvironmentVariable("HXSY_FIVE_SERVICE_LIVE_SHUTDOWN") == "1";
        Directory.CreateDirectory(Evidence);
        var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("five-service-live");
        var roles = new List<Role>(); var clean = false;
        Console.WriteLine($"Five-service native preparation: prefix={fixture.Prefix}; players={count}; selected development database.");
        try
        {
            var resources = Resources();
            var liveShop = QualifyLiveShop(resources);
            var eventMap = QualifiedMap(resources);
            var sourceIds = shopOnly ? Array.Empty<Guid>()
                : Enumerable.Range(0, CharacterQuestAssetState.MaximumPendingSceneSources).Select(_ => Guid.NewGuid()).ToArray();
            var due = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeMilliseconds();
            var prepared = new Role[count];
            await Parallel.ForEachAsync(Enumerable.Range(0, count), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (i, _) =>
            {
                var account = fixture.AccountName("native" + i);
                var password = "Concentrated" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
                using var registered = await http.PostAsJsonAsync("/api/accounts/register", new { account, password });
                Require(registered.IsSuccessStatusCode, "Native test registration failed: HTTP " + (int)registered.StatusCode);
                var accountId = new CharacterStore(fixture.Target).GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin(account));
                fixture.RecordAccount(accountId, account);
                var character = fixture.CreateCharacter(accountId, 0, "native" + i);
                PrepareLiveShopRole(fixture.Target, character, liveShop);
                var quests = CharacterQuestAssetState.Empty;
                if (i == 0)
                    quests = quests with { PendingSceneEvents = sourceIds.Select((id, sequence) => new CharacterSceneEventPending(id,
                        eventMap.Map, eventMap.Event, sequence + 1, due)).ToArray() };
                using (var db = BusinessDatabase.Open(fixture.Target))
                using (var tx = db.BeginTransaction())
                {
                    BusinessDatabase.RequireOwner(db, tx, accountId, character.Id);
                    CharacterQuestAssetStore.Save(db, tx, character.Id, CharacterQuestAssetState.Empty, quests.Freeze()); tx.Commit();
                }
                prepared[i] = new(character, account, password);
            });
            roles.AddRange(prepared);
            Console.WriteLine($"Five-service native matrix: prefix={fixture.Prefix}, players={count}, fullSources={sourceIds.Length}, futureMap={eventMap.Map}, event={eventMap.Event}, shutdown={stopFleet}, shopOnly={shopOnly}; no credentials logged.");
            using var loginSlots = new SemaphoreSlim(8);
            await Task.WhenAll(roles.Select(async role => { await loginSlots.WaitAsync(); try { await role.Connect(); } finally { loginSlots.Release(); } }));
            var a = roles[0];
            if (!shopOnly)
            {
            var baselineStarted = Stopwatch.GetTimestamp();
            await MeasureRoles(roles, "baseline", 4);
            var baselineElapsed = Stopwatch.GetElapsedTime(baselineStarted).TotalMilliseconds;
            Console.WriteLine($"Native baseline complete: players={count}; elapsedMs={baselineElapsed:F1}.");
            await using (var locked = new NpgsqlConnection(fixture.Options.Build(fixture.Schema).ConnectionString))
            {
                await locked.OpenAsync(); await using var tx = await locked.BeginTransactionAsync();
                await using var command = new NpgsqlCommand("SELECT character_id FROM character_asset_state WHERE character_id=@id FOR UPDATE", locked, tx);
                command.Parameters.AddWithValue("@id", a.Character.Id);
                Require(await command.ExecuteScalarAsync() is not null, "Live A owner state was not installed.");
                await a.Gm("gm exp 1");
                // Normal gameplay acceptance must precede this deliberately blocked save.
                var closedAt = Stopwatch.GetTimestamp(); a.DisconnectZone();
                var retirement = a.WaitSelection();
                var bWork = MeasureRoles(roles.Skip(1).ToArray(), "A-save-row-locked", 4);
                // Compare the same rounds against this fleet's measured
                // baseline; a fixed 15s window cannot diagnose A/B coupling
                // when the 100-role baseline itself takes longer than 15s.
                await bWork.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(15000, baselineElapsed * 2)));
                Require(!retirement.IsCompleted, "A final retirement incorrectly completed before the blocked durable owner write.");
                Console.WriteLine($"B roles completed while A save remained locked: players={count - 1}, elapsedMs={Stopwatch.GetElapsedTime(closedAt).TotalMilliseconds:F1}.");
                await tx.RollbackAsync(); await retirement.WaitAsync(TimeSpan.FromSeconds(45));
            }
            await WaitReleased(fixture.Target, a.Character);
            Require(ReadQuests(fixture.Target, a.Character).PendingSceneEvents.Select(v => v.SourceId).ToHashSet().SetEquals(sourceIds),
                "Full future source prefix changed during actual five-service disconnect retirement.");
            await a.EnterZone();
            await a.Gm("gm hp 17");
            await MeasureRoles(roles, "after-disconnect-reentry", 2);
            if (stopFleet)
            {
                await Manager("down", "all", count + "-fleet-stop");
                foreach (var role in roles) await role.Close();
                foreach (var role in roles) await WaitReleased(fixture.Target, role.Character);
                Require(ReadQuests(fixture.Target, a.Character).PendingSceneEvents.Select(v => v.SourceId).ToHashSet().SetEquals(sourceIds),
                    "Fleet final save lost full queued sources.");
                Require(new CharacterProgressStore(fixture.Target).GetOrCreate(a.Character).CurrentHp == 17,
                    "Fleet final save lost the Map HP snapshot.");
                Console.WriteLine("Fleet final source prefix, actual owner release and HP17 persistence verified.");
                await Manager("up", "all", count + "-fleet-start");
                await Task.WhenAll(roles.Select(async role => { await loginSlots.WaitAsync(); try { await role.Connect(); } finally { loginSlots.Release(); } }));
                await MeasureRoles(roles, "after-fleet-restart", 2);
            }
            }
            await MeasureLiveShopBursts(fixture, roles, liveShop);
            await a.Transfer(eventMap.Map);
            await a.Transfer(2);
            // Leaving the actual source map explicitly cancels its unexecuted roots;
            // the fixed receipt must not turn them into successfully executed actions.
            await a.ReturnToSelection(); await WaitReleased(fixture.Target, a.Character);
            var after = ReadQuests(fixture.Target, a.Character);
            Require(after.PendingSceneEvents.All(v => !sourceIds.Contains(v.SourceId)), "Old scene sources survived their real cross-map retirement.");
            if (sourceIds.Length > 0)
            using (var db = BusinessDatabase.Open(fixture.Target, readOnly: true))
            using (var command = db.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(sum(queued_source_count),0) FROM character_scene_event_retirements WHERE character_id=@id AND map_id=@map";
                command.Parameters.AddWithValue("@id", a.Character.Id); command.Parameters.AddWithValue("@map", (long)eventMap.Map);
                Require(Convert.ToInt64(command.ExecuteScalar()) >= sourceIds.Length, "No actual retirement summary covers the cancelled full prefix.");
            }
            // Performance phases above retain the original load pattern.
            // Final independent retirements can drain through a bounded lane
            // instead of spending one complete round trip per role serially.
            await Parallel.ForEachAsync(roles, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (role, _) =>
            {
                await role.Close(); await WaitReleased(fixture.Target, role.Character);
                Require(new CharacterProgressStore(fixture.Target).GetOrCreate(role.Character).Experience == role.Experience,
                    "Final role save lost or duplicated an actually acknowledged experience operation: " + role.Character.Id);
                VerifyLiveShopSaved(fixture.Target, role, liveShop);
            });
            clean = true;
        }
        finally
        {
            foreach (var role in roles) await role.Close();
            if (!clean && roles.All(role => !role.AdmissionAttempted))
            {
                try { foreach (var role in roles) await WaitReleased(fixture.Target, role.Character); clean = true; }
                catch (TimeoutException) { /* Preserve any actually unresolved owner. */ }
            }
            var report = samples.ToArray();
            await WriteLiveShopEvidence(fixture.Prefix);
            await File.WriteAllTextAsync(Path.Combine(Evidence, $"live-{count}-{fixture.Prefix}-samples.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            foreach (var group in report.GroupBy(s => (s.Phase, s.Operation)))
            {
                var ordered = group.Select(s => s.Milliseconds).Order().ToArray();
                Console.WriteLine($"Native latency {count}/{group.Key.Phase}/{group.Key.Operation}: n={ordered.Length}, p50={ordered[(ordered.Length - 1) / 2]:F1}ms, p95={ordered[(int)Math.Ceiling(ordered.Length * .95) - 1]:F1}ms, max={ordered[^1]:F1}ms.");
            }
            if (clean) await fixture.DisposeAsync();
            else Console.Error.WriteLine($"Live fixture retained for exact owner recovery: prefix={fixture.Prefix}; no active lease was cleared by test cleanup.");
        }
    }
    private static ClientResourceCatalog Resources() => new(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
        ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
    private static (ushort Map, uint Event) QualifiedMap(ClientResourceCatalog resources)
    {
        var catalog = new ClientQuestSceneEventCatalog(resources); var entry = new ClientSceneEntryCatalog(resources);
        foreach (ushort map in new ushort[] { 3, 4, 5, 1, 6 })
        {
            var scene = resources.GetSceneForMap(map); if (scene is null) continue;
            try { _ = entry.Resolve(map, scene); } catch (InvalidDataException) { continue; }
            foreach (var row in resources.GetSceneSection(scene, "event"))
                if (uint.TryParse(row.ClientKey, out var id) && catalog.GetForMap(map, id).Graph is not null) return (map, id);
        }
        throw new InvalidDataException("No canonical alternate map/event/entry is qualified for the live matrix.");
    }
    private static CharacterQuestAssetState ReadQuests(BusinessDatabaseTarget target, Character c)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var tx = db.BeginTransaction(readOnly: true);
        var result = CharacterQuestAssetStore.Load(db, tx, c.AccountId, c.Id); tx.Commit(); return result;
    }
    // Protocol fan-out is deliberately wider than the test process's own PG
    // observer budget. Bound each real read, not the server's EOF admission.
    private static readonly SemaphoreSlim releaseObservationSlots = new(8, 8);
    private static async Task WaitReleased(BusinessDatabaseTarget target, Character c)
    {
        var end = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(end) < TimeSpan.FromSeconds(45))
        {
            await releaseObservationSlots.WaitAsync();
            try
            {
                if (HasConfirmedArchiveRelease(target, c)) return;
            }
            finally { releaseObservationSlots.Release(); }
            await Task.Delay(100);
        }
        throw new TimeoutException("Live role final Archive owner release confirmation remained unresolved: " + c.Id);
    }
    internal static bool HasConfirmedArchiveRelease(BusinessDatabaseTarget target, Character c)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        // Owner NULL is visible before Game observes/Confirms the durable
        // Released result. Preserve the fixture through that real terminal
        // observation; a missing character is never evidence of its release.
        // This verifies Archive closure only. Final Map/route retirement is
        // checked separately through the fleet's actual unresolved count.
        command.CommandText = """
            SELECT EXISTS(
                SELECT 1 FROM characters c
                LEFT JOIN character_asset_state s ON s.character_id=c.id
                WHERE c.id=@id AND c.account_id=@account
                  AND (s.character_id IS NULL OR s.owner_token IS NULL AND (
                    s.owner_epoch=0 OR EXISTS(
                        SELECT 1 FROM archive_business_operations o
                        WHERE o.operation_kind='cold/ReleaseOwner' AND o.confirmed_utc_ms IS NOT NULL
                          AND o.result_json->>'status'='Confirmed'
                          AND o.request_json->>'accountId'=@accountText
                          AND o.request_json->>'characterId'=@characterText
                          AND (o.request_json->'arguments'->'owner'->>'ownerEpoch')::bigint=s.owner_epoch))))
            """;
        command.Parameters.AddWithValue("@id", c.Id); command.Parameters.AddWithValue("@account", c.AccountId);
        command.Parameters.AddWithValue("@accountText", c.AccountId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@characterText", c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return command.ExecuteScalar() is { } value && Convert.ToBoolean(value);
    }
    private static async Task MeasureRoles(IReadOnlyList<Role> roles, string phase, int rounds)
    {
        var started = Stopwatch.GetTimestamp();
        Console.WriteLine($"Native phase begin: phase={phase}; utc={DateTimeOffset.UtcNow:O}; players={roles.Count}; rounds={rounds}.");
        try
        {
            await Task.WhenAll(roles.Select(async role =>
            {
                for (var round = 0; round < rounds; round++)
                {
                    var timer = Stopwatch.GetTimestamp(); await role.Move();
                    samples.Enqueue(new(roles.Count, phase, role.Character.Id, "movement", Stopwatch.GetElapsedTime(timer).TotalMilliseconds));
                    timer = Stopwatch.GetTimestamp(); await role.Gm("gm exp 1");
                    samples.Enqueue(new(roles.Count, phase, role.Character.Id, "asset-exp", Stopwatch.GetElapsedTime(timer).TotalMilliseconds));
                }
            }));
        }
        finally { Console.WriteLine($"Native phase end: phase={phase}; utc={DateTimeOffset.UtcNow:O}; elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1}."); }
    }
    private static async Task Manager(string action, string target, string label)
    {
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Directory.GetCurrentDirectory(), RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add(Path.Combine(Directory.GetCurrentDirectory(), "work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll"));
        foreach (var value in new[] { action, target, "--workspace", Directory.GetCurrentDirectory() }) info.ArgumentList.Add(value);
        using var process = Process.Start(info) ?? throw new IOException("Could not start the fleet manager.");
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        var timer = Stopwatch.GetTimestamp();
        while (!process.HasExited)
        { if (Stopwatch.GetElapsedTime(timer) > TimeSpan.FromSeconds(180)) throw new TimeoutException("Fleet manager observation timed out; original processes retained."); await Task.Delay(50); }
        // Started hosts can inherit the OS pipe even after their Console is
        // redirected into private logs; EOF is not the manager's completion.
        await Task.WhenAny(Task.WhenAll(output, error), Task.Delay(200));
        if (output.IsCompletedSuccessfully) await File.WriteAllTextAsync(Path.Combine(Evidence, label + ".out.log"), output.Result);
        if (error.IsCompletedSuccessfully) await File.WriteAllTextAsync(Path.Combine(Evidence, label + ".err.log"), error.Result);
        Require(process.ExitCode == 0, "Actual fleet " + action + " failed; original lifecycle evidence retained.");
        Console.WriteLine($"Actual five-service {action} completed: elapsedMs={Stopwatch.GetElapsedTime(timer).TotalMilliseconds:F1}.");
    }
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);
    private static void Require(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
    private sealed partial class Role(Character character, string account, string password)
    {
        internal Character Character { get; } = character;
        internal ulong Experience { get; private set; }
        internal bool AdmissionAttempted { get; private set; }
        private Native? login, world, zone; private float x, y; private ushort map;
        internal ushort NativeMap => map;
        private CancellationTokenSource? worldRefreshStop;
        private Task? worldRefresh;
        internal async Task Connect(bool initializeGm = true, bool admissionOnly = false)
        {
            using var response = await http.PostAsJsonAsync("/api/accounts/login", new { account, password });
            Require(response.IsSuccessStatusCode, "Native launcher authentication failed: HTTP " + (int)response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var token = document.RootElement.GetProperty("token").GetString()!;
            login = await Native.Open(6546); await login.Read(p => Id(p) == 3);
            await login.Send(new PacketWriter(8).String(account).String(token).String("").String("").String("0").String("18.0.1.58").Build());
            await login.Read(p => Id(p) == 5); await login.Send(new PacketWriter(2).U16(1).String("").String("").Build());
            var ticket = (await login.Read(p => Id(p) == 6)).AsSpan(2).ToArray();
            world = await Native.Open(6547); var enter = new PacketWriter(17100).Raw(ticket);
            for (var i = 0; i < 5; i++) enter.String(""); await world.Send(enter.Build());
            await world.Read(IsListComplete);
            await login.DisposeAsync(); login = null;
            worldRefreshStop = new(); var currentWorld = world;
            worldRefresh = RefreshWorld(currentWorld, worldRefreshStop.Token);
            await EnterZone(initializeGm, admissionOnly);
        }
        private static async Task RefreshWorld(Native current, CancellationToken cancellation)
        {
            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
                while (await timer.WaitForNextTickAsync(cancellation))
                    // Reuse the supported idempotent World capability request;
                    // do not relax the real three-minute idle policy for tests.
                    await current.Send(new PacketWriter(GlobalPropertyPackets.PropertiesRequest).Build());
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException) { }
        }
        internal async Task EnterZone(bool initializeGm = true, bool admissionOnly = false)
        {
            StopNativeProbeCooldownObservation();
            Require(world is not null, "World route unavailable for native selection.");
            await world!.Send(new PacketWriter(5749).U32(checked((uint)Character.Id)).String("").Byte(0).Build());
            var ticket = (await world.Read(p => Id(p) == 56472)).AsSpan(2).ToArray();
            if (zone is not null) await zone.DisposeAsync();
            zone = await Native.Open(6548); AdmissionAttempted = true;
            StartNativeProbeCooldownObservation(zone);
            onZoneOpened?.Invoke(zone);
            await zone.Send(new PacketWriter(56142).Raw(ticket).Build());
            await zone.Read(p => Id(p) == 12767);
            Console.WriteLine($"Native role {Character.Id}: Zone admission acknowledged.");
            if(admissionOnly) return; // Real entry proof; no initialization/Ready or gameplay input.
            await zone.Send(new PacketWriter(43672).Build());
            var preparation = await zone.Read(p => Id(p) == ZoneInitializationPackets.ScenePreparationMessage);
            map = BinaryPrimitives.ReadUInt16LittleEndian(preparation.AsSpan(2));
            x = BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(preparation.AsSpan(7)));
            y = BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(preparation.AsSpan(11)));
            foreach (var request in ZoneInitializationPackets.RequestSequence)
            {
                await zone.Send(new PacketWriter(request).Build());
                var response = await zone.Read(p => Id(p) == ZoneInitializationPackets.ResponseMessage(request));
                if (request == 44875) ObserveLiveShopInitialization(response);
            }
            await world.Send(new PacketWriter(22971).Build());
            await zone.Send(new PacketWriter(15433).Build()); await zone.Read(p => Id(p) == 55735);
            if (initializeGm) await Gm("gm god on");
            Console.WriteLine($"Native role {Character.Id}: ready on map {map}.");
        }
        internal async Task Move()
        {
            await zone!.Send(new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(x)).U32(BitConverter.SingleToUInt32Bits(y))
                .U32(BitConverter.SingleToUInt32Bits(x)).U32(BitConverter.SingleToUInt32Bits(y)).U16(0).U16(0).U16(0).U32(0).Build());
            await zone.Read(p => Id(p) == MovementPackets.PositionAcknowledgementMessage && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id);
        }
        internal async Task Gm(string text, Action<long, byte[]>? beforeSend = null)
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var experienceCommand = words is ["gm", "exp", _];
            var expertExperienceCommand = words is ["gm", "expert-exp", _];
            var expectedExperience = experienceCommand ? checked(Experience + 1) : 0;
            var request = new PacketWriter(GmChatPackets.RequestMessage).String(text).Build();
            beforeSend?.Invoke(Stopwatch.GetTimestamp(), request.ToArray());
            await zone!.Send(request);
            // Modern Game asset GM commands publish the ordinary committed
            // progress frames; only live-scene commands send a GM chat receipt.
            if (experienceCommand)
            {
                await zone.Read(p => Id(p) == CharacterExperiencePackets.ExperienceMessage && p.Length == 16
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                    && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == CharacterExperiencePackets.ExperienceProperty
                    && BinaryPrimitives.ReadUInt64LittleEndian(p.AsSpan(8)) == expectedExperience);
                Experience = expectedExperience;
                return;
            }
            var result = await zone.Read(p => Id(p) == GmChatPackets.ReplyMessage
                && (Encoding.UTF8.GetString(p).Contains("[GM]", StringComparison.Ordinal)
                    || expertExperienceCommand && Encoding.UTF8.GetString(p).Contains("[服务器]", StringComparison.Ordinal))
                && !Encoding.UTF8.GetString(p).Contains("[GM] 场景目标ID：", StringComparison.Ordinal));
            Require(Encoding.UTF8.GetString(result).Contains(expertExperienceCommand ? "专精经验已接受：" : "成功：", StringComparison.Ordinal),
                "Native GM command was rejected: " + text.Split(' ')[1] + "; actualReply=" + Encoding.UTF8.GetString(result));
        }
        internal void DisconnectZone()
        {
            StopNativeProbeCooldownObservation();
            zone?.Disconnect();
        }
        internal async Task WaitSelection()
        { await world!.Read(p => Id(p) == SessionExitPackets.WorldTransitionMessage); await world.Read(IsListComplete); }
        internal async Task ReturnToSelection()
        {
            zone!.ExpectGracefulClose();
            await zone!.Send(new PacketWriter(SessionExitRequests.RequestMessage).U32(checked((uint)Character.Id)).Byte(1).U32(uint.MaxValue).Build());
            await zone.Read(p => Id(p) == SessionExitPackets.CountdownMessage);
            // The actual Map checks ten elapsed scene seconds on C80. Unlike
            // the in-process fixture, this native client cannot advance a clock.
            await Task.Delay(TimeSpan.FromMilliseconds(10250));
            await zone.Send(new PacketWriter(SessionExitRequests.ConfirmMessage).U16(0).Build()); await WaitSelection();
            StopNativeProbeCooldownObservation();
            await zone.DisposeAsync(); zone = null;
        }
        internal async Task Transfer(ushort destination)
        {
            await zone!.Send(new PacketWriter(GmChatPackets.RequestMessage).String("gm map " + destination).Build());
            await WaitSelection(); await EnterZone();
            Require(map == destination, "Native transfer entered a different map than its fixed target.");
        }
        private static bool IsListComplete(byte[] p) => Id(p) == CharacterPackets.ListMessage && p.Length > 3 && p[2] == 2;
        internal async Task Close()
        {
            StopNativeProbeCooldownObservation();
            StopLiveCombatObservation();
            worldRefreshStop?.Cancel();
            if (worldRefresh is not null) await worldRefresh;
            worldRefreshStop?.Dispose(); worldRefreshStop = null; worldRefresh = null;
            if (zone is not null) await zone.DisposeAsync(); zone = null;
            if (world is not null) await world.DisposeAsync(); world = null;
            if (login is not null) await login.DisposeAsync(); login = null;
        }
    }
    private sealed partial class Native : IAsyncDisposable
    {
        private readonly TcpClient client;
        private readonly Rc4 sending, receiving;
        private readonly CancellationTokenSource lifetime = new();
        private readonly SemaphoreSlim sendGate = new(1, 1);
        private readonly Channel<byte[]> packets = Channel.CreateUnbounded<byte[]>();
        private readonly Task reader;
        private int gracefulCloseExpected;
        internal void ExpectGracefulClose() => Volatile.Write(ref gracefulCloseExpected, 1);
        private Native(TcpClient client, byte[] key)
        { this.client = client; sending = new(key); receiving = new(key); reader = ReadLoop(); }
        internal static async Task<Native> Open(int port)
        {
            var socket = new TcpClient { NoDelay = true }; using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await socket.ConnectAsync(IPAddress.Loopback, port, deadline.Token); var stream = socket.GetStream();
                var header = new byte[8]; await stream.ReadExactlyAsync(header, deadline.Token);
                var modulus = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header)]; var exponent = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4))];
                await stream.ReadExactlyAsync(modulus, deadline.Token); await stream.ReadExactlyAsync(exponent, deadline.Token);
                using var rsa = RSA.Create(); rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
                var key = RandomNumberGenerator.GetBytes(5); await stream.WriteAsync(rsa.Encrypt(key, RSAEncryptionPadding.Pkcs1), deadline.Token);
                return new(socket, key);
            }
            catch { socket.Dispose(); throw; }
        }
        internal async Task Send(byte[] payload)
        {
            await sendGate.WaitAsync(lifetime.Token);
            try
            {
            var frame = new byte[payload.Length + 2]; BinaryPrimitives.WriteUInt16LittleEndian(frame, checked((ushort)payload.Length));
            payload.CopyTo(frame, 2); sending.Transform(frame.AsSpan(2)); await client.GetStream().WriteAsync(frame, lifetime.Token);
            JourneySent?.Invoke(payload);
            }
            finally { sendGate.Release(); }
        }
        private async Task ReadLoop()
        {
            try
            {
                while (!lifetime.IsCancellationRequested)
                {
                    var size = new byte[2]; await client.GetStream().ReadExactlyAsync(size, lifetime.Token);
                    var value = new byte[BinaryPrimitives.ReadUInt16LittleEndian(size)]; await client.GetStream().ReadExactlyAsync(value, lifetime.Token);
                    receiving.Transform(value); var id = Id(value);
                    PublishObservedPacket(value);
                    ObserveLiveShopActor(value);
                    // Drain AOI/periodic publication continuously; retain only
                    // native protocol replies observed by this integration client.
                    if (id is 3 or 5 or 6 or 60647 or 63789 or 56472 or 12767 or 28745 or 55735 or 65238 or 23855 or 23181 or 41293 or 1978
                        || id == CharacterExperiencePackets.ExperienceMessage
                        || IsLiveShopPacket(id)
                        || ZoneInitializationPackets.RequestSequence.Any(request => ZoneInitializationPackets.ResponseMessage(request) == id))
                        await packets.Writer.WriteAsync(value, lifetime.Token);
                }
            }
            catch (Exception error)
            {
                packets.Writer.TryComplete(error);
                CompleteObservedPackets(error is EndOfStreamException && Volatile.Read(ref gracefulCloseExpected) != 0 ? null : error);
            }
            finally { packets.Writer.TryComplete(); CompleteObservedPackets(null); }
        }
        internal async Task<byte[]> Read(Func<byte[], bool> accept)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await foreach (var packet in packets.Reader.ReadAllAsync(deadline.Token))
            {
                if (Id(packet) == RequestFailurePackets.FailureMessage)
                {
                    if (acknowledgedFailures.TryRemove(packet, out _)) continue;
                    throw new InvalidDataException("Native request rejected: " + BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)));
                }
                if (accept(packet)) return packet;
            }
            throw new EndOfStreamException("Native route closed before its expected receipt.");
        }
        internal void Disconnect() { CompleteObservedPackets(null); lifetime.Cancel(); client.Dispose(); }
        public async ValueTask DisposeAsync() { Disconnect(); await reader; }
    }
}
