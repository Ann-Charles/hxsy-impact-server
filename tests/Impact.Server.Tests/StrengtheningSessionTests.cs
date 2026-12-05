using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class StrengtheningSessionTests
{
    private const ushort BarrierMessage = 65535;
    internal static async Task Run()
    {
        var fixture = new StrengtheningTests.Fixture();
        await using var config = new StrengtheningConfiguration(fixture.Path, false);
        fixture.Sql("UPDATE strengthening_levels SET success_basis_points=0,potential_gain=50,potential_threshold=1000,gold_cost=100;");
        config.Reload();
        var store = fixture.Store(config, () => 9999);
        await using (var first = await Transport.Open(fixture, store))
        {
            await first.Enter();
            await first.Handle(64136, Request()[..^1]);
            var rejection = await first.Drain();
            Require(rejection.Count == 1 && Id(rejection[0]) == 64776 && fixture.MaterialQuantity() == 100,
                "Malformed native request consumed material or left processing pending.");
            await first.Handle(64136, Request(2));
            rejection = await first.Drain();
            Require(rejection.Count == 1 && Id(rejection[0]) == 64776 && fixture.MaterialQuantity() == 100,
                "Unsupported CTFS was treated as an inventory kind.");
            await first.Handle(64136, Request());
            CheckReplies(await first.Drain(), 0, 50, 9999900);
            fixture.Sql("UPDATE strengthening_levels SET success_basis_points=10000,multiplier_basis_points=12000;");
            config.Reload();
            await first.Handle(64136, Request());
            CheckReplies(await first.Drain(), 1, 0, 9999800);
            Require(fixture.MaterialQuantity() == 98, "Session did not consume exactly the actual attempts.");
        }
        var saved = fixture.Inventory.Get(fixture.Account, fixture.Character.Id);
        var equipment = saved.Items.Single(item => item.TemplateId == 900001);
        var encoded = InventoryPackets.SlotUpdate(new(1, 0, 2), equipment, FixtureDefinition);
        await using var second = await Transport.Open(fixture, store);
        var initialized = await second.Enter();
        Require(initialized.AsSpan().IndexOf(encoded.AsSpan(8)) >= 0 && equipment.StrengthLevel == 1 &&
            equipment.StrengthPotential == 0 && equipment.StrengthMultiplier == 1.2f,
            "Native reconnect initialization lost the committed strengthening instance.");
        Require(store.EnsureInitialGold(fixture.Account, fixture.Character.Id).ExtendedProperties[(ushort)1] == 9999800,
            "Reconnect reset the spent gold balance.");
    }
    private static ItemDefinition? FixtureDefinition(uint id) => StrengtheningTests.Fixture.Define(id);
    private static byte[] Request(uint ctfs = 6) => new PacketWriter(64136).U16(7).U32(ctfs)
        .U16(0).U16(2).U16(0).U16(0).U16(2).U16(65535).U16(65535).U16(65535).U16(65535).U16(1).U16(0).Build()[2..];
    private static void CheckReplies(IReadOnlyList<byte[]> packets, uint status, ushort potential, ulong balance)
    {
        Require(packets.Count == 4 && Id(packets[0]) == 17962 && Id(packets[1]) == 17962 &&
            Id(packets[2]) == 30580 && Id(packets[3]) == 28001,
            "Native strengthening result preceded inventory/gold state or reused initialization packets.");
        var gold = new PacketReader(packets[2]);
        Require(gold.U16() == 30580 && gold.U16() == 1 &&
            ((ulong)gold.U32() | (ulong)gold.U32() << 32) == balance, "Gold absolute property reply differs.");
        gold.End();
        var result = new PacketReader(packets[3]);
        Require(result.U16() == 28001 && result.U16() == 7 && result.U32() == status && result.U16() == 1 &&
            result.U16() == status && result.U16() == 0 && result.U16() == 0 && result.U16() == potential && result.U16() == potential,
            "Failure/success count or potential reply differs.");
        result.End();
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private sealed class Transport : IAsyncDisposable
    {
        private readonly TcpClient client;
        private readonly TcpClient accepted;
        private readonly GameConnection connection;
        private readonly Peer peer;
        private readonly ZoneSession session;
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
        internal InventoryItem Seeded { get; }

        private Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
            ZoneSession session, InventoryItem seeded)
        {
            this.client = client;
            this.accepted = accepted;
            this.connection = connection;
            this.peer = peer;
            this.session = session;
            Seeded = seeded;
        }

        internal static async Task<Transport> Open(StrengtheningTests.Fixture fixture, StrengtheningStore store)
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
                var session = new ZoneSession(fixture.Character, new(fixture.Path), fixture.Inventory, [], strengthening: store);
                return new(client, accepted, connection, peer, session, fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.Single(item => item.TemplateId == 900001));
            }
            finally { listener.Stop(); }
        }

        internal async Task<byte[]> Enter()
        {
            await Handle(43672, []);
            Require(Id(await peer.ReadAsync(timeout.Token)) == ZoneInitializationPackets.ScenePreparationMessage,
                "Costume session preparation did not respond.");
            byte[]? equipment = null;
            foreach (var request in ZoneInitializationPackets.RequestSequence)
            {
                await Handle(request, []);
                var response = await peer.ReadAsync(timeout.Token);
                Require(Id(response) == ZoneInitializationPackets.ResponseMessage(request),
                    "Costume session initialization violated its serial request order.");
                if (Id(response) == InventoryPackets.EquipmentStateMessage) equipment = response;
            }
            await Handle(15433, []);
            await Drain();
            return equipment ?? throw new InvalidOperationException("Costume initialization omitted S4480.");
        }

        internal async Task Handle(ushort message, byte[] body) =>
            Require(await session.HandleAsync(message, new PacketReader(body), connection, timeout.Token),
                "Costume session did not handle a supported request.");

        internal async Task<IReadOnlyList<byte[]>> Drain()
        {
            // A synthetic barrier checks the exact response sequence without timed negative reads.
            await connection.SendAsync(new PacketWriter(BarrierMessage).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(timeout.Token);
                if (Id(packet) == BarrierMessage) return packets;
                packets.Add(packet);
            }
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
