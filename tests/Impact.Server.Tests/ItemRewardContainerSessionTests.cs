using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class ItemRewardContainerSessionTests
{
    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("item-container-session-tests");
        var resources = new ClientResourceCatalog(ItemRewardContainerTests.Canonical, ItemRewardContainerTests.Game, ItemRewardContainerTests.Index);
        var items = new ClientItemCatalog(new(ItemRewardContainerTests.Canonical, ItemRewardContainerTests.Game, ItemRewardContainerTests.Index), resources);
        var catalog = new ClientItemUseCatalog(resources, itemCatalog: items);
        using var f = new ItemRewardContainerTests.Fixture(directory.Path, items, catalog.Plan, 21599, 1, 1);
        InventoryItem? weapon = null;
        await using (var transport = await Transport.Open(f))
        {
            await transport.Enter();
            var before = JsonSerializer.Serialize(f.Snapshot());
            foreach (var request in new[]
            {
                Batch(21599, "1234,0"), Batch(21599, "11206,1"), Batch(21599, "11206,0", context: 1),
                Batch(21599, "11206,0", quantity: 2),
                new PacketWriter(21783).U16(0).U16(0).U16(0).U32(0).U32(21599).String("11206,0").U16(1).U16(0).U16(0).Build()
            })
            {
                await transport.Request(request); var rejected = await transport.Drain();
                Require(rejected.Count == 1 && rejected[0].SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, 0), f.Snapshot().Items.Single(), items.GetItem))
                    && JsonSerializer.Serialize(f.Snapshot()) == before, "Invalid selection/context changed inventory or published a success state.");
            }
            await transport.Request(Batch(21599, "11206,0")); var packets = await transport.Drain();
            weapon = f.Snapshot().Items.Single();
            Require(weapon.TemplateId == 11206 && weapon.QualityCode == 4 && weapon.AttributeQuality is not null
                && packets.Count == 1 && packets[0].SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, 0), weapon, items.GetItem)),
                "Native C5016 selection was denied or generated quality did not reach the common S17962 exit.");
            await transport.Request(Batch(21599, "11206,0"));
            Require((await transport.Drain()).Single().SequenceEqual(packets[0]) && f.Snapshot().Items.Single() == weapon,
                "Stale box request consumed its replacement weapon or granted again.");
        }
        await using (var transport = await Transport.Open(f))
        {
            var packets = await transport.Enter();
            var persisted = f.Snapshot();
            Require(persisted.Items.Single() == weapon && packets.Single(p => Id(p) == InventoryPackets.FinalStateMessage)
                .SequenceEqual(InventoryPackets.FinalState(persisted, items.GetItem)), "Reconnect lost generated equipment state.");
        }
        // Normal native request uses the same qualified random family. The
        // operational source supplies the result, never a client-selected ID.
        using var random = new ItemRewardContainerTests.Fixture(directory.Path, items, catalog.Plan, 61053, 1, 1);
        await using (var transport = await Transport.Open(random))
        {
            await transport.Enter();
            await transport.Request(new PacketWriter(21783).U16(0).U16(0).U16(0).U32(0).U32(61053).String("").U16(0).U16(0).U16(0).Build());
            var packets = await transport.Drain(); var gold = random.Snapshot().Items.Single();
            Require(catalog.Plan(61053, ItemUseRequestKind.Normal).RewardContainer!.Rewards.Any(r => r.ItemId == gold.TemplateId)
                && gold.QualityCode == 6 && gold.AttributeQuality is not null && packets.Count == 1
                && packets[0].SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, 0), gold, items.GetItem)),
                "Native random weapon opening bypassed canonical contents or common quality fields.");
        }
        foreach (var id in new uint[] { 16489, 21598, 16491, 16493 })
        {
            using var equipment = new ItemRewardContainerTests.Fixture(directory.Path, items, catalog.Plan, id, 1, 1);
            await using var transport = await Transport.Open(equipment);
            await transport.Enter();
            await transport.Request(new PacketWriter(21783).U16(0).U16(0).U16(0).U32(0).U32(id).String("").U16(0).U16(0).U16(0).Build());
            var packets = await transport.Drain(); var snapshot = equipment.Snapshot();
            // Native strict upper_bound permits the final empty endpoint.
            Require(snapshot.Items.All(i => i.TemplateId != id)
                && snapshot.Items.All(i => catalog.Plan(id, ItemUseRequestKind.Normal).RewardContainer!.Rewards
                    .Any(r => r.ItemId == i.TemplateId && r.Equipment!.Policy.QualityCode == i.QualityCode))
                && packets.Count == 1 && packets[0].SequenceEqual(InventoryPackets.SlotUpdate(new(0, 0, 0), snapshot.Items.SingleOrDefault(), items.GetItem)),
                $"Native static equipment box {id} was denied or skipped the common inventory exit.");
        }
        directory.Complete();
    }
    private static byte[] Batch(uint template, string parameter, uint context = 0, uint quantity = 1) =>
        new PacketWriter(5016).U16(0).U16(0).U16(0).U32(context).U32(template).U32(quantity).String(parameter).Build();
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSession session) : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
        internal static async Task<Transport> Open(ItemRewardContainerTests.Fixture f)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var accepting = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accepting; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                var scene = ZoneSceneRuntime.CreateSharedScene(new SceneMapData(2, "Box fixture", "S002", [], [], []), policy: new(TickMilliseconds: 10000));
                return new(client, accepted, connection, peer, new(f.Character, f.Progress, f.Inventory, [], itemUse: f.Store, sharedSceneDefinition: scene));
            }
            finally { listener.Stop(); }
        }
        internal async Task Request(byte[] packet)
        {
            await peer.SendAsync(packet, timeout.Token);
            var received = await connection.ReceiveAsync(timeout.Token) ?? throw new IOException("Box request stream closed.");
            var reader = new PacketReader(received); var id = reader.U16();
            Require(await session.HandleAsync(id, reader, connection, timeout.Token), "Box native request was unhandled.");
        }
        internal async Task<IReadOnlyList<byte[]>> Enter()
        {
            var packets = new List<byte[]>();
            await Request(new PacketWriter(43672).Build()); packets.Add(await peer.ReadAsync(timeout.Token));
            foreach (var id in ZoneInitializationPackets.RequestSequence)
            { await Request(new PacketWriter(id).Build()); packets.Add(await peer.ReadAsync(timeout.Token)); }
            await Request(new PacketWriter(15433).Build()); packets.AddRange(await Drain()); return packets;
        }
        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token); if (Id(packet) == ushort.MaxValue) return packets; packets.Add(packet); }
        }
        public async ValueTask DisposeAsync()
        { await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync(); accepted.Dispose(); client.Dispose(); timeout.Dispose(); }
    }
}
