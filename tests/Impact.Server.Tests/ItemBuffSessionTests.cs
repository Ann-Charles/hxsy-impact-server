using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class ItemBuffSessionTests
{
    private const uint ItemId = 10534;
    private const uint EffectId = 35001;
    private const ushort BarrierMessage = ushort.MaxValue;

    public static async Task Run()
    {
        await TestRemainingAndExpiry();
        await TestRefresh();
        await TestSharedRecoveryCommit();
        await TestNaturalExpiryRefresh();
        await TestRenewalCancelsOldPresentationRefresh();
    }

    private static async Task TestNaturalExpiryRefresh()
    {
        var fixture = new Fixture();
        fixture.Seed(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 8500);
        await using var transport = await Transport.Open(fixture);
        var initial = await transport.Enter();
        Require(initial.Count(packet => Id(packet) == BuffPackets.AddMessage) == 1,
            "The natural-expiry fixture did not establish a visible finite potion.");
        var expiryPackets = await transport.ReadUntilRemovalRefresh();
        Require(transport.RemovalRefreshGap >= TimeSpan.FromMilliseconds(100),
            "Last-buff presentation refresh was sent in the removal's dirty UI turn.");
        var removed = expiryPackets.Single(packet => Id(packet) == BuffPackets.RemoveMessage);
        var refreshed = expiryPackets.Single(packet => Id(packet) == 28336);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(removed.AsSpan(2)) == fixture.ActorId
            && BinaryPrimitives.ReadUInt32LittleEndian(removed.AsSpan(6)) == EffectId
            && BinaryPrimitives.ReadUInt32LittleEndian(removed.AsSpan(15)) == fixture.ActorId,
            "Expiry removed another actor/effect/source.");
        Require(refreshed.Length == 15 && BinaryPrimitives.ReadUInt32LittleEndian(refreshed.AsSpan(2)) == fixture.ActorId
            && BinaryPrimitives.ReadUInt32LittleEndian(refreshed.AsSpan(6)) == EffectId
            && refreshed[10] == removed[10] && BinaryPrimitives.ReadUInt32LittleEndian(refreshed.AsSpan(11)) == 0,
            "Expiry did not publish the native empty-window refresh with matching identity/revision.");
        Require(expiryPackets.ToList().IndexOf(removed) < expiryPackets.ToList().IndexOf(refreshed)
            && fixture.Use.Advance(fixture.Character.AccountId, fixture.Character.Id,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ActiveBuffs.Count == 0,
            "Presentation was reset before durable expiry or native removal.");
        Require((await transport.Drain()).All(packet => Id(packet) is not (28356 or 28336)),
            "An expired potion repeated its removal pair.");
        Console.WriteLine("PASS natural potion expiry: durable removal, later timer-turn UI reconciliation, same revision and no replay.");
    }

    private static async Task TestRenewalCancelsOldPresentationRefresh()
    {
        var fixture = new Fixture();
        fixture.Seed(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 8500);
        await using var transport = await Transport.Open(fixture);
        await transport.Enter();
        await transport.ReadUntilRemoval();
        var request = new PacketWriter(ItemUseRequests.NormalMessage).U16(0).U16(0).U16(0)
            .U32(0).U32(ItemId).String("").U16(0).U16(0).U16(0).Build();
        await transport.Handle(ItemUseRequests.NormalMessage, request[2..]);
        var renewed = await transport.Drain();
        Require(renewed.Any(packet => Id(packet) == 17501) && renewed.All(packet => Id(packet) != 28336),
            "Renewal did not replace the deferred old removal refresh.");
        var later = await transport.ReadFor(TimeSpan.FromMilliseconds(600));
        Require(later.All(packet => Id(packet) is not (28336 or 28356)),
            "An old presentation refresh deleted the renewed effect's native secondary index.");
    }

    private static async Task TestSharedRecoveryCommit()
    {
        var fixture = new Fixture();
        // Keep the original effect away from the wall-clock timer. Make it due only after
        // entry, then use a real Zone request to settle it through the shared transaction bridge.
        fixture.Seed(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60000);
        var definition = ZoneSceneRuntime.CreateSharedScene(null);
        await using (var transport = await Transport.Open(fixture, definition))
        {
            await transport.Enter();
            Require(definition.World.Snapshot().Actors.Single().CurrentHp == 100,
                "Zone registration changed the saved health baseline.");
            Require(definition.World.Snapshot().Actors.Single() is
            { CombatCacheRevision: 1, CombatCache.Defence: 58, CombatCache.Dodge: 49 },
                "Actual Zone registration did not attach the persisted local combat cache.");
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = fixture.DatabasePath, ForeignKeys = true }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE character_item_recoveries SET next_tick_utc_ms=0; "
                    + "UPDATE character_progress SET profile_json=json_set(profile_json,'$.DerivedField36',77,'$.DerivedField40',0);";
                command.ExecuteNonQuery();
            }
            var request = new PacketWriter(ItemUseRequests.NormalMessage).U16(0).U16(0).U16(0)
                .U32(0).U32(ItemId).String("").U16(0).U16(0).U16(0).Build();
            await transport.Handle(ItemUseRequests.NormalMessage, request[2..]);
            var packets = await transport.Drain();
            Require(definition.World.Snapshot().Actors.Single().CurrentHp == 110
                && fixture.Progress.GetOrCreate(fixture.Character).CurrentHp == 110,
                "Zone recovery did not publish its persisted HP into the shared life state.");
            Require(definition.World.Snapshot().Actors.Single() is
            { CombatCacheRevision: 2, CombatCache.Defence: 77, CombatCache.Dodge: 0 },
                "The actual SQLite recovery bridge left the player combat cache stale or lost a known zero.");
            var deltas = packets.Where(packet => Id(packet) == ActorStatePackets.PropertyDeltaMessage).ToArray();
            Require(deltas.Length == 1 && BinaryPrimitives.ReadInt32LittleEndian(deltas[0].AsSpan(8)) == 10,
                "The shared recovery bridge duplicated or changed its actual HP delta.");
        }
        Require(definition.World.Snapshot().Actors.Count == 0,
            "Closing a Zone session retained its player lease in the shared scene.");
    }

    private static async Task TestRemainingAndExpiry()
    {
        var fixture = new Fixture();
        var seeded = fixture.Seed(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 2000);
        var expiry = seeded.AppliedBuffs.Single().ExpiresUtcMs;
        uint firstDuration;
        await using (var first = await Transport.Open(fixture))
        {
            var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var packets = await first.Enter();
            var after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var buff = ReadAdd(packets.Single(packet => Id(packet) == BuffPackets.AddMessage));
            CheckRemaining(buff.Duration, expiry, before, after);
            Require(buff.Duration < 100 && buff.Source == fixture.ActorId && buff.Effect == EffectId,
                "Reconnection restored original TTL or a database row ID instead of remaining time/source.");
            firstDuration = buff.Duration;
        }
        await using (var second = await Transport.Open(fixture))
        {
            var before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var packets = await second.Enter();
            var after = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var buff = ReadAdd(packets.Single(packet => Id(packet) == BuffPackets.AddMessage));
            CheckRemaining(buff.Duration, expiry, before, after);
            Require(buff.Duration <= firstDuration && buff.Source == fixture.ActorId && buff.Revision == 1,
                "Another session restarted the effect or reused its prior session revision.");
        }
        // Move only the persisted schedule past expiry, avoiding a sleep or a wall-clock change.
        var expired = fixture.Use.Advance(fixture.Character.AccountId, fixture.Character.Id, expiry + 1);
        Require(expired.ActiveBuffs.Count == 0 && expired.RemovedEffectIds.SequenceEqual(new[] { EffectId }),
            "Settling the final recovery did not expire its persistent buff.");
        await using var third = await Transport.Open(fixture);
        var reentered = await third.Enter();
        Require(reentered.All(packet => Id(packet) != BuffPackets.AddMessage && Id(packet) != BuffPackets.RemoveMessage),
            "A fresh actor resurrected an expired buff or received deletion for an unshown effect.");
    }

    private static async Task TestRefresh()
    {
        var fixture = new Fixture();
        var seeded = fixture.Seed(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 2000);
        await using var session = await Transport.Open(fixture);
        var initial = await session.Enter();
        var old = ReadAdd(initial.Single(packet => Id(packet) == BuffPackets.AddMessage));
        var request = new PacketWriter(ItemUseRequests.NormalMessage).U16(0).U16(0).U16(0)
            .U32(0).U32(ItemId).String("").U16(0).U16(0).U16(0).Build();
        await session.Handle(ItemUseRequests.NormalMessage, request[2..]);
        var packets = await session.Drain();
        Require(packets.Count(packet => Id(packet) == BuffPackets.AddMessage) == 1
            && packets.All(packet => Id(packet) != BuffPackets.RemoveMessage),
            "Same-effect use created multiple additions or a delete/re-add cycle.");
        var refreshed = ReadAdd(packets.Single(packet => Id(packet) == BuffPackets.AddMessage));
        Require(refreshed.Effect == old.Effect && refreshed.Source == old.Source && refreshed.Revision == 2
            && refreshed.Duration > old.Duration && refreshed.Duration <= 100,
            "Refresh changed its native key or failed to renew the remaining duration.");
        var update = packets.Single(packet => Id(packet) == 17962);
        var slot = new PacketReader(update);
        Require(slot.U16() == 17962 && slot.U16() == 0 && slot.U16() == 0 && slot.U16() == 0
            && slot.U32() == ItemId && slot.U16() == 8, "Refresh did not consume exactly one current slot item.");
        var current = fixture.Use.Advance(fixture.Character.AccountId, fixture.Character.Id,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Require(current.ActiveBuffs.Count == 1 && current.ActiveBuffs[0].InstanceId == seeded.AppliedBuffs[0].InstanceId,
            "Same-effect refresh allocated another persistent buff row.");
    }

    private static void CheckRemaining(uint duration, long expiry, long before, long after)
    {
        static long Ceiling(long ms) => ms / 100 + (ms % 100 == 0 ? 0 : 1);
        Require(expiry > after && duration >= Ceiling(expiry - after) && duration <= Ceiling(expiry - before),
            "Restored duration was not derived from the surviving absolute deadline.");
    }

    private static (uint Effect, uint Duration, uint Source, byte Revision) ReadAdd(byte[] packet)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == BuffPackets.AddMessage, "Missing ordinary buff addition.");
        reader.U32();
        var effect = reader.U32();
        var duration = reader.U32();
        var revision = reader.Byte();
        Require(reader.U16() == 1 && reader.U32() == 0 && reader.U16() == 1
            && reader.U16() == ushort.MaxValue, "Restored buff lost ordinary single-stack defaults.");
        var source = reader.U32();
        Require(reader.U32() == 0 && reader.Byte() == 0, "Restored buff gained unconfirmed optional fields.");
        reader.End();
        return (effect, duration, source, revision);
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);

    private sealed class Fixture
    {
        internal readonly string DatabasePath;
        internal readonly Character Character;
        internal readonly CharacterProgressStore Progress;
        internal readonly InventoryStore Inventory;
        internal readonly ItemUseStore Use;
        internal uint ActorId => checked((uint)Character.Id);

        internal Fixture()
        {
            var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            DatabasePath = Path.Combine(directory, "buff-session.db");
            var characters = new CharacterStore(DatabasePath);
            characters.Initialize();
            var owner = characters.GetOrCreateLocalAccount("synthetic-buff-session");
            Character = characters.Create(owner, 0, "Buff会话测试", 4, new byte[32]);
            Progress = new CharacterProgressStore(DatabasePath);
            var profile = Progress.GetOrCreate(Character) with
            { CurrentHp = 100, MaxHp = 100000, DerivedField72 = 100000, DerivedField76 = 100000 };
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = DatabasePath, ForeignKeys = true }.ToString()))
            {
                connection.Open();
                CharacterProfileTestSupport.WriteJson(connection, Character.Id, JsonSerializer.Serialize(profile));
            }
            Inventory = new InventoryStore(DatabasePath, id => id == ItemId ? new(id, 99, 0, null, null, "Synthetic potion") : null);
            Inventory.EnsureInitial(owner, Character.Id, "synthetic-buff-session",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, ItemId, 10)]);
            Use = new ItemUseStore(DatabasePath, Inventory, id => id == ItemId
                ? new(id, 0, 0, 1, 0, [new(EffectId, 1, 10, 1000)]) : null);
        }

        internal ItemUseResult Seed(long now) => Use.Use(Character.AccountId, Character.Id, new(0, 0), ItemId, 1, now);
    }

    private sealed class Transport : IAsyncDisposable
    {
        private readonly TcpClient client;
        private readonly TcpClient accepted;
        private readonly GameConnection connection;
        private readonly Peer peer;
        private readonly ZoneSession session;
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));

        private Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer, ZoneSession session)
        {
            this.client = client;
            this.accepted = accepted;
            this.connection = connection;
            this.peer = peer;
            this.session = session;
        }

        internal static async Task<Transport> Open(Fixture fixture, ZoneSceneDefinition? sharedScene = null)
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
                var session = new ZoneSession(fixture.Character, fixture.Progress, fixture.Inventory, [],
                    itemUse: fixture.Use, sharedSceneDefinition: sharedScene);
                return new(client, accepted, connection, peer, session);
            }
            finally { listener.Stop(); }
        }

        internal async Task<IReadOnlyList<byte[]>> Enter()
        {
            await Handle(43672, []);
            Require(Id(await peer.ReadAsync(timeout.Token)) == ZoneInitializationPackets.ScenePreparationMessage,
                "Minimal session preparation did not respond.");
            foreach (var request in ZoneInitializationPackets.RequestSequence)
            {
                await Handle(request, []);
                Require(Id(await peer.ReadAsync(timeout.Token)) == ZoneInitializationPackets.ResponseMessage(request),
                    "Minimal session initialization violated its serial request order.");
            }
            await Handle(15433, []);
            return await Drain();
        }

        internal async Task Handle(ushort message, byte[] body) =>
            Require(await session.HandleAsync(message, new PacketReader(body), connection, timeout.Token),
                "Minimal session did not handle its supported request.");

        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            // A synthetic transport barrier avoids sleeps or negative ReadAsync timeout assertions.
            await connection.SendAsync(new PacketWriter(BarrierMessage).Build(), timeout.Token);
            var result = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(timeout.Token);
                if (Id(packet) == BarrierMessage) return result;
                result.Add(packet);
            }
        }

        internal async Task<IReadOnlyList<byte[]>> ReadUntilRemovalRefresh()
        {
            using var expiryTimeout = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            expiryTimeout.CancelAfter(TimeSpan.FromSeconds(3));
            var result = new List<byte[]>();
            long? removalAt = null;
            while (true)
            {
                var packet = await peer.ReadAsync(expiryTimeout.Token);
                result.Add(packet);
                if (Id(packet) == 28356) removalAt = Stopwatch.GetTimestamp();
                if (Id(packet) == 28336)
                {
                    RemovalRefreshGap = removalAt is { } at ? Stopwatch.GetElapsedTime(at) : TimeSpan.Zero;
                    return result;
                }
            }
        }

        internal TimeSpan RemovalRefreshGap { get; private set; }

        internal async Task ReadUntilRemoval()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(3));
            while (Id(await peer.ReadAsync(deadline.Token)) != 28356) { }
        }

        internal async Task<IReadOnlyList<byte[]>> ReadFor(TimeSpan duration)
        {
            // Let the real server timer turn run, then use the existing transport barrier.
            await Task.Delay(duration, timeout.Token);
            return await Drain();
        }

        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync();
            await session.DisposeAsync();
            await connection.DisposeAsync();
            accepted.Dispose();
            client.Dispose();
            timeout.Dispose();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
