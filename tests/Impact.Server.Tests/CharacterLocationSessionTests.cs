using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class CharacterLocationSessionTests
{
    internal static async Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "location-session.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("location-session");
        var character = characters.Create(account, 0, "位置重登", 4, new byte[32]);
        var locations = new CharacterLocationStore(path);
        var source = new ScenePoint(381.125f, 511.875f);
        var target = new ScenePoint(388.75f, 519.0625f);
        var finalSource = new ScenePoint(382.25f, 513.5f);
        await using (var first = await Transport.Open(path, character))
        {
            Require(await first.Enter() == new ScenePoint(466.198f, 437.207f),
                "A new character did not retain the existing no-record landing policy.");
            await first.UpdateHotbar(Convert.FromHexString("000000002DC900D0920C0006"));
            await first.UpdateHotbar(Convert.FromHexString("000001002EC900E0920C0006"));
            Require(new HotbarStore(path).Get(account, character.Id)[0][1] == 0x06000C92E000C92EUL,
                "Hotbar changes were not committed before disconnect.");
            await first.Move(source, target);
            Require(first.PlayerPosition == source, "Movement destination was substituted for confirmed source XY.");
            Require(locations.Get(account, character.Id) is null,
                "Live movement wrote a location before session exit.");
            await first.Move(source, target);
            Require(locations.Get(account, character.Id) is null,
                "Repeated stationary movement wrote a location before session exit.");
            await first.Move(finalSource, target);
            Require(locations.Get(account, character.Id) is null,
                "The final live movement wrote a location before session exit.");
        }
        var stored = locations.Get(account, character.Id);
        Require(stored is not null && stored.Position == finalSource && stored.BelongsTo(2, new("S002")),
            "Zone disposal did not flush its current scene position.");
        var secondSource = new ScenePoint(399.5f, 523.25f);
        await using (var second = await Transport.Open(path, character))
        {
            Require(await second.Enter() == finalSource && second.PlayerPosition == finalSource,
                "Reconnect preparation and scene lease did not restore the same persisted location.");
            Require(second.InitialHotbars is { Length: 268 }
                && BinaryPrimitives.ReadUInt64LittleEndian(second.InitialHotbars.AsSpan(6)) == 0x06000C92D000C92DUL
                && BinaryPrimitives.ReadUInt64LittleEndian(second.InitialHotbars.AsSpan(14)) == 0x06000C92E000C92EUL,
                "Reconnected Zone did not send its two persisted native skill references.");
            await second.UpdateHotbar(Convert.FromHexString("00000000FFFFFFFFFFFFFFFF"));
            await second.Move(secondSource, new(420, 540));
            Require(locations.Get(account, character.Id) == stored,
                "A reconnected live session changed its saved location before disconnect.");
            // A transport failure uses the same finalization path; no packet is needed to flush it.
            second.CloseClient();
        }
        Require(locations.Get(account, character.Id)?.Position == secondSource,
            "A disconnected transport left the last source-confirmed position unsaved.");
        await using (var third = await Transport.Open(path, character))
        {
            Require(await third.Enter() == secondSource && third.PlayerPosition == secondSource,
                "The location did not survive a second reconstruction of the session and stores.");
            Require(BinaryPrimitives.ReadUInt64LittleEndian(third.InitialHotbars!.AsSpan(6)) == ulong.MaxValue,
                "Cleared native shortcut returned after another reconnect.");
        }

        // A persisted private instance or another map cannot be injected into the active local world.
        var wrongScene = new CharacterLocation(3, "S003", 77, new(11, 22), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1);
        Require(locations.Save(account, character.Id, wrongScene), "Fixture could not install another scene's location.");
        await using (var mismatch = await Transport.Open(path, character))
        {
            Require(await mismatch.Enter() == new ScenePoint(466.198f, 437.207f)
                && mismatch.PlayerPosition == new ScenePoint(466.198f, 437.207f),
                "A location outside the configured scene was restored without map qualification.");
        }
        Require(locations.Get(account, character.Id) == wrongScene,
            "Logging out of a fallback scene overwrote the unavailable map's durable location.");
        var resumedSource = new ScenePoint(407.5f, 531.25f);
        await using (var resumed = await Transport.Open(path, character))
        {
            await resumed.Enter();
            await resumed.Move(resumedSource, new(440, 555));
        }
        var resumedLocation = locations.Get(account, character.Id);
        Require(resumedLocation is not null && resumedLocation.Position == resumedSource
            && resumedLocation.BelongsTo(2, new("S002")) && resumedLocation.UpdatedUtcMs > wrongScene.UpdatedUtcMs,
            "An accepted current-scene source did not replace the unavailable scene's older location.");
    }

    private sealed class Transport : IAsyncDisposable
    {
        private readonly TcpClient client;
        private readonly TcpClient accepted;
        private readonly GameConnection connection;
        private readonly Peer peer;
        private readonly ZoneSession session;
        private readonly ZoneSceneDefinition scene;
        private readonly uint actor;
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));

        private Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
            ZoneSession session, ZoneSceneDefinition scene, uint actor)
        {
            this.client = client;
            this.accepted = accepted;
            this.connection = connection;
            this.peer = peer;
            this.session = session;
            this.scene = scene;
            this.actor = actor;
        }

        internal ScenePoint PlayerPosition => scene.World.Snapshot().Actors.Single(value => value.ActorId == actor).Position;
        internal byte[]? InitialHotbars { get; private set; }

        internal Task UpdateHotbar(byte[] body) => Handle(HotbarPackets.UpdateMessage, body);

        internal static async Task<Transport> Open(string path, Character character)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept;
                var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token);
                await handshake;
                var scene = ZoneSceneRuntime.CreateSharedScene(null);
                var session = new ZoneSession(character, new(path), new InventoryStore(path, _ => null), [],
                    sharedSceneDefinition: scene, locationStore: new(path), hotbarStore: new(path));
                return new(client, accepted, connection, peer, session, scene, checked((uint)character.Id));
            }
            finally { listener.Stop(); }
        }

        internal async Task<ScenePoint> Enter()
        {
            await Handle(43672, []);
            var preparation = new PacketReader(await peer.ReadAsync(timeout.Token));
            Require(preparation.U16() == ZoneInitializationPackets.ScenePreparationMessage
                && preparation.U16() == 2, "Restored preparation selected the wrong native map.");
            preparation.U16(); preparation.Byte();
            var point = new ScenePoint(BitConverter.UInt32BitsToSingle(preparation.U32()),
                BitConverter.UInt32BitsToSingle(preparation.U32()));
            preparation.U32(); preparation.U32(); preparation.U16(); preparation.U16(); preparation.U16(); preparation.End();
            foreach (var message in ZoneInitializationPackets.RequestSequence)
            {
                await Handle(message, []);
                var packet = await peer.ReadAsync(timeout.Token);
                Require(Id(packet) == ZoneInitializationPackets.ResponseMessage(message), "Restoration changed initialization ordering.");
                if (message == HotbarPackets.InitialRequestMessage) InitialHotbars = packet;
            }
            await Handle(15433, []);
            await Drain();
            return point;
        }

        internal async Task Move(ScenePoint source, ScenePoint target)
        {
            var packet = new PacketWriter(MovementRequests.MoveMessage)
                .U32(BitConverter.SingleToUInt32Bits(source.X)).U32(BitConverter.SingleToUInt32Bits(source.Y))
                .U32(BitConverter.SingleToUInt32Bits(target.X)).U32(BitConverter.SingleToUInt32Bits(target.Y))
                .U16(0).U16(0).U16(0).U32(0).Build();
            await Handle(MovementRequests.MoveMessage, packet[2..]);
            var replies = await Drain();
            Require(replies.Count(packet => Id(packet) == MovementPackets.PositionAcknowledgementMessage) == 1,
                "The persisted movement did not emit its native source acknowledgement.");
        }

        private async Task Handle(ushort message, byte[] body) =>
            Require(await session.HandleAsync(message, new PacketReader(body), connection, timeout.Token),
                "Location session ignored a supported message.");

        private async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var result = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(timeout.Token);
                if (Id(packet) == ushort.MaxValue) return result;
                result.Add(packet);
            }
        }

        internal void CloseClient() => client.Dispose();

        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync();
            await session.DisposeAsync();
            await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
