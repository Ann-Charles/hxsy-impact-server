using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class MultiplayerProtocolLoadTests
{
    private static World CreateWorld(ClientResourceCatalog resources, int instance)
    {
        var canonical = new ClientSceneCatalog(Canonical, PlayerCombatCacheSnapshot.ClientSha256, IndexHash).GetMap(2)
            ?? throw new InvalidDataException("Canonical S002 map is missing.");
        var monster = canonical.Biology.First(b => b.BiologyClientId == 40323).Definition;
        // Explicit load controls: repeated current definitions at the spawn point,
        // long-lived target HP and no monster attacking AI. This is not a claim
        // about canonical placement density, monster balance or rendered visuals.
        monster = monster with { TemplateMaxHp = 100000000 };
        var fields = resources.GetByClientId("C_Biology.ini", 10210).Single().Fields;
        var merchant = new SceneBiologyDefinition(10210, "Canonical merchant load placement", null, "1", fields,
            TemplateMaxHp: 10, TemplateLevel: 1);
        var map = new SceneMapData(2, "Protocol load controlled placement", "S002",
            [SceneTestData.Placement(1, monster, 466.198f, 437.207f),
             SceneTestData.Placement(2, merchant, 466.198f, 437.207f)], [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map,
            policy: new LocalScenePolicy(MaximumVisibleActors: 256), instanceId: instance);
        var actors = scene.World.Snapshot().Actors;
        return new(map, scene, actors.Single(a => a.BiologyId == 10210).ActorId,
            actors.Single(a => a.BiologyId == 40323).ActorId);
    }

    private sealed record WireResult(IReadOnlyList<byte[]> Packets, string? Error);
    private sealed class Wire : IAsyncDisposable
    {
        private const ushort Completion = ushort.MaxValue;
        private readonly TcpClient client, accepted;
        private readonly GameConnection connection;
        private readonly Peer peer;
        private readonly ZoneSession session;
        private readonly CancellationTokenSource stop;
        private readonly Task serving;
        private bool disposed, broken;
        internal Role Role { get; }
        internal World World { get; }
        private Wire(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
            ZoneSession session, Role role, World world, CancellationToken token)
        {
            this.client = client; this.accepted = accepted; this.connection = connection; this.peer = peer;
            this.session = session; Role = role; World = world;
            stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            serving = Task.Run(Serve);
        }
        internal static async Task<Wire> Open(Role role, Services s, World world, CancellationToken token)
        {
            var session = await Task.Run(() => new ZoneSession(role.Character, s.Progress, s.Inventory, [], world.Map,
                sharedSceneDefinition: world.Definition, npcInteractionCatalog: s.Dialogues, npcShopPurchases: s.Purchases,
                mainWeaponCatalog: s.MainWeapon, skillCatalog: s.Skills, weaponResources: s.Weapons,
                targetSkills: s.Targeted, playerCombatCatalog: s.Ordinary, combatStore: s.Combat,
                itemUse: s.ItemUse, reviveServices: s.Revive, locationStore: s.Locations), token);
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            TcpClient? client = null, accepted = null;
            try
            {
                var accepting = listener.AcceptTcpClientAsync(token);
                client = new TcpClient { NoDelay = true };
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, token);
                accepted = await accepting; accepted.NoDelay = true;
                var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(token);
                var peer = await Peer.OpenAsync(client.GetStream(), token); await handshake;
                connection.EnableReceiveQueue();
                session.BindCommandConnection(role.Character.Id);
                return new(client, accepted, connection, peer, session, role, world, token);
            }
            catch { client?.Dispose(); accepted?.Dispose(); await session.DisposeAsync(); throw; }
            finally { listener.Stop(); }
        }
        private async Task Serve()
        {
            try
            {
                while (await connection.ReceiveAsync(stop.Token) is { } payload)
                {
                    string error = "";
                    try
                    {
                        var reader = new PacketReader(payload); var id = reader.U16();
                        if (!await session.HandleAsync(id, reader, connection, stop.Token)) error = "UnhandledMessage";
                    }
                    catch (Exception failure) when (failure is not OperationCanceledException)
                    {
                        // Deliberately never export exception messages, SQL text,
                        // options or connection strings to load-test artifacts.
                        error = SafeDiagnostic(failure);
                    }
                    // Harness completion marker is separate from native ACKs.
                    // It measures dispatch completion, not a client-rendered frame.
                    await connection.SendAsync(new PacketWriter(Completion).String(error).Build(), stop.Token);
                }
            }
            catch (Exception) when (stop.IsCancellationRequested || connection.IsClosed) { }
        }
        private static string SafeDiagnostic(Exception failure)
        {
            // Only explicit domain tokens and CLR source method identities are
            // exported. Never interpolate arbitrary exception/SQL messages.
            string[] allowed = ["attribute-health-projection-requires-own-transaction",
                "attribute-health-projection-core-unavailable", "source-equipment-snapshot-not-qualified",
                "runtime-health-persisted-state-mismatch", "runtime-health-snapshot-limit-mismatch"];
            var domain = allowed.Contains(failure.Message, StringComparer.Ordinal) ? failure.Message : "message-redacted";
            var frames = new StackTrace(failure, true).GetFrames() ?? [];
            var methods = frames.Select(frame => (Frame: frame, Method: frame.GetMethod()))
                .Where(value => value.Method?.DeclaringType?.Namespace?.StartsWith("Impact.Server", StringComparison.Ordinal) == true)
                .Take(12).Select(value => $"{value.Method!.DeclaringType!.FullName}.{value.Method.Name}:{value.Frame.GetFileLineNumber()}");
            return $"{failure.GetType().Name}; {domain}; {string.Join(" > ", methods)}";
        }
        internal async Task<WireResult> Request(byte[] payload)
        {
            if (broken) throw new IOException("A prior timed-out protocol exchange closed this peer.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await peer.SendAsync(payload, timeout.Token);
                var packets = new List<byte[]>();
                while (true)
                {
                    var packet = await peer.ReadAsync(timeout.Token, includeBuffRemovalRefresh: true, includeEconomicNotifications: true);
                    if (Id(packet) == Completion)
                    {
                        var reader = new PacketReader(packet); reader.U16(); var error = reader.String(); reader.End();
                        return new(packets, error.Length == 0 ? null : error);
                    }
                    packets.Add(packet);
                }
            }
            catch { broken = true; client.Dispose(); throw; }
        }
        internal async Task Enter()
        {
            foreach (var message in new ushort[] { 43672 }.Concat(ZoneInitializationPackets.RequestSequence).Append((ushort)15433))
            {
                var response = await Request(new PacketWriter(message).Build());
                if (response.Error is not null || response.Packets.Any(p => Id(p) == RequestFailurePackets.FailureMessage))
                    throw new InvalidDataException("Native zone initialization failed.");
            }
            _ = Actor();
        }
        internal SharedSceneActor Actor() => World.Definition.World.Snapshot().Actors.Single(a => a.ActorId == Role.Character.Id);
        public async ValueTask DisposeAsync()
        {
            if (disposed) return; disposed = true;
            await stop.CancelAsync(); client.Dispose();
            try { await serving; } catch (IOException) { } catch (SocketException) { } catch (OperationCanceledException) { }
            try { await session.DisposeAsync(); }
            finally { await connection.DisposeAsync(); accepted.Dispose(); stop.Dispose(); }
        }
    }
}
