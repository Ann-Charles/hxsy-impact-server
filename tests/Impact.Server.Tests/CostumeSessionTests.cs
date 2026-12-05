using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class CostumeSessionTests
{
    private const uint CostumeId = 900001;
    private const ushort CostumeSlot = 2;
    private const ushort BarrierMessage = ushort.MaxValue;

    internal static async Task Run()
    {
        var fixture = new Fixture();
        Require(fixture.Read().Containers.Count == 2, "Fixture unexpectedly already contains a costume group.");
        await using (var first = await Transport.Open(fixture))
        {
            ReadEquipment(await first.Enter(), fixture.Seeded, false);
            CheckStored(fixture, 0, 0);

            // Tooltip initialization must not authorize a costume move into fishing group2.
            await CheckMove(first, new(0, 0, 0), new(1, 2, CostumeSlot), false,
                (new(0, 0, 0), true), (new(1, 2, CostumeSlot), false));
            CheckStored(fixture, 0, 0);

            // Native display group7 exists only on the wire; it cannot authorize a business move.
            await CheckMove(first, new(0, 0, 0), new(1, 7, CostumeSlot), false,
                (new(0, 0, 0), true));
            CheckStored(fixture, 0, 0);

            // Matching slot numbers in different groups must not authorize costume placement.
            await CheckMove(first, new(0, 0, 0), new(1, 0, CostumeSlot), false,
                (new(0, 0, 0), true), (new(1, 0, CostumeSlot), false));
            CheckStored(fixture, 0, 0);
            await CheckMove(first, new(0, 0, 0), new(1, 0, ushort.MaxValue), false,
                (new(0, 0, 0), true));
            CheckStored(fixture, 0, 0);

            // Automatic equip resolves 0xFFFF to a real group1 slot in the ACK.
            await CheckMove(first, new(0, 0, 0), new(1, 1, ushort.MaxValue), true,
                (new(0, 0, 0), false), (new(1, 1, CostumeSlot), true));
            CheckStored(fixture, 2, CostumeSlot);
            await CheckMove(first, new(1, 1, CostumeSlot), new(0, 0, 3), true,
                (new(0, 0, 3), true), (new(1, 1, CostumeSlot), false));
            CheckStored(fixture, 0, 3);
            await CheckMove(first, new(0, 0, 3), new(1, 1, ushort.MaxValue), true,
                (new(0, 0, 3), false), (new(1, 1, CostumeSlot), true));
            CheckStored(fixture, 2, CostumeSlot);
        }

        // Reconstruct the stores and actor, so the second initialization uses persisted state.
        await using (var second = await Transport.Open(fixture))
        {
            ReadEquipment(await second.Enter(), fixture.Seeded, true);
            CheckStored(fixture, 2, CostumeSlot);
            await CheckMove(second, new(1, 1, CostumeSlot), new(1, 0, CostumeSlot), false,
                (new(1, 1, CostumeSlot), true), (new(1, 0, CostumeSlot), false));
            CheckStored(fixture, 2, CostumeSlot);
            // Native right-click unequip uses both group and slot sentinels; a partial
            // sentinel must fail and clear pending state without changing the actor inventory.
            await CheckMove(second, new(1, 1, CostumeSlot), new(0, ushort.MaxValue, 0), false,
                (new(1, 1, CostumeSlot), true));
            CheckStored(fixture, 2, CostumeSlot);
            await CheckMove(second, new(1, 1, CostumeSlot), new(0, 0, ushort.MaxValue), false,
                (new(1, 1, CostumeSlot), true));
            CheckStored(fixture, 2, CostumeSlot);
            await CheckMove(second, new(1, 1, CostumeSlot), new(0, ushort.MaxValue, ushort.MaxValue), true,
                (new(0, 0, 0), true), (new(1, 1, CostumeSlot), false));
            CheckStored(fixture, 0, 0);
        }
        await using var third = await Transport.Open(fixture);
        ReadEquipment(await third.Enter(), fixture.Seeded, false);
        CheckStored(fixture, 0, 0);
    }

    private static async Task CheckMove(Transport transport, InventoryAddress source, InventoryAddress target,
        bool success, params (InventoryAddress Address, bool Filled)[] expectedUpdates)
    {
        var request = new PacketWriter(InventoryRequests.MoveMessage)
            .U16(source.Kind).U16(source.Slot).U16(source.Group)
            .U16(target.Kind).U16(target.Slot).U16(target.Group).Build();
        await transport.Handle(InventoryRequests.MoveMessage, request[2..]);
        var packets = await transport.Drain();
        Require(packets.Count == expectedUpdates.Length + 1 && Id(packets[0]) == InventoryPackets.MoveReplyMessage,
            $"Costume move did not acknowledge before authoritative slot updates: {string.Join(',', packets.Select(p => Convert.ToHexString(p)))}");
        var ack = new PacketReader(packets[0]);
        Require(ack.U16() == InventoryPackets.MoveReplyMessage, "Missing costume move acknowledgement.");
        var resolved = target;
        if (success && target.Slot == ushort.MaxValue)
        {
            resolved = target.Kind == (ushort)InventoryContainerKind.Equipment
                ? target with { Slot = CostumeSlot }
                : expectedUpdates.Single(update => update.Address.Kind == target.Kind && update.Filled).Address;
        }
        Require(ReadMoveAddress(ack) == source && ReadMoveAddress(ack) == resolved
            && ack.Byte() == (success ? 1 : 0), "Costume ACK has a false success, wrong group or unresolved slot.");
        ack.End();
        for (var index = 0; index < expectedUpdates.Length; index++)
        {
            var update = new PacketReader(packets[index + 1]);
            Require(update.U16() == InventoryPackets.SlotUpdateMessage, "A costume mutation reused initialization state.");
            var address = new InventoryAddress(update.U16(), update.U16(), update.U16());
            Require(address == expectedUpdates[index].Address, "Costume slot update addressed the wrong group or slot.");
            if (expectedUpdates[index].Filled) ReadItem(update, transport.Seeded);
            else Require(update.U32() == 0, "Vacated or rejected empty costume slot was not empty.");
            update.End();
        }
    }

    private static InventoryAddress ReadMoveAddress(PacketReader reader)
    {
        var kind = reader.U16();
        var slot = reader.U16();
        return new(kind, reader.U16(), slot);
    }

    private static void ReadEquipment(byte[] packet, InventoryItem seeded, bool equipped)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == InventoryPackets.EquipmentStateMessage && reader.Byte() == 4,
            "Scene entry omitted a costume model dependency.");
        Require(reader.Byte() == 0 && reader.U32() == 0, "Costume overwrote ordinary equipment with the same slot number.");
        Require(reader.Byte() == 1 && reader.U32() == (equipped ? 1u << CostumeSlot : 0),
            "Persisted costume group bitmap does not match equipped state.");
        if (equipped) ReadItem(reader, seeded);
        Require(reader.Byte() == 2 && reader.U32() == 0, "Scene entry omitted the safe tooltip inspection group");
        Require(reader.Byte() == 7 && reader.U32() == 0,
            "Scene entry omitted the native empty model display group.");
        Require(reader.U16() == InitialPlayerAbilities.LocalBaseline.Count, "Costume group shifted initial ability framing.");
        foreach (var ability in InitialPlayerAbilities.LocalBaseline)
            Require(reader.U16() == ability.SkillId && reader.Byte() == ability.RawValue,
                "Costume group altered initial abilities.");
        Require(reader.U16() == 6, "Costume group shifted equipment fixed fields.");
        for (var index = 0; index < 6; index++) Require(reader.U16() == 0, "Equipment fixed field changed.");
        Require(reader.Byte() == 0 && reader.Byte() == 0, "Equipment trailing group flags changed.");
        reader.End();
    }

    private static void ReadItem(PacketReader reader, InventoryItem seeded)
    {
        Require(reader.U32() == CostumeId && reader.U16() == seeded.Durability
            && reader.U16() == seeded.Field58 && reader.String().Length == 0 && reader.Byte() == seeded.BindFlags,
            "Costume item lost its template, durability, binding flags or opaque field58 on the wire.");
        Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0x40, 0, 0, 0 })
            && reader.U32() == uint.MaxValue && reader.U16() == 1, "Costume optional instance defaults changed.");
    }

    private static void CheckStored(Fixture fixture, ushort containerId, ushort slot)
    {
        var snapshot = fixture.Read();
        Require(snapshot.Containers.SequenceEqual(new InventoryContainer[]
        {
            new(0, 30), new(1, 32, InventoryContainerKind.Equipment),
            new(2, 32, InventoryContainerKind.Equipment, 1),
            new(3, 32, InventoryContainerKind.Equipment, 2)
        }), "Costume group migration duplicated containers or changed existing wire groups.");
        Require(snapshot.Items.Count == 1 && snapshot.Items[0] == fixture.Seeded with { ContainerId = containerId, Slot = slot },
            "Costume move changed the persistent instance ID, quantity or instance metadata.");
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);

    private sealed class Fixture
    {
        internal readonly string DatabasePath;
        internal readonly Character Character;
        internal readonly InventoryItem Seeded;

        internal Fixture()
        {
            var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            DatabasePath = Path.Combine(directory, "costume-session.db");
            var characters = new CharacterStore(DatabasePath);
            characters.Initialize();
            var account = characters.GetOrCreateLocalAccount("synthetic-costume-session");
            Character = characters.Create(account, 0, "时装会话测试", 4, new byte[32]);
            var initial = OpenInventory().EnsureInitial(account, Character.Id, "synthetic-costume-session",
                [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, CostumeId, 1, 0x18, 23)]);
            Seeded = initial.Items.Single();
            Require(Seeded.InstanceId > 0, "Costume fixture has no persisted instance identity.");
        }

        // This synthetic definition tests group routing, not unconfirmed native body-type restrictions.
        internal InventoryStore OpenInventory() => new(DatabasePath, id => id == CostumeId
            ? new(id, 1, 50, CostumeSlot, null, "Synthetic costume")
            { EquipmentGroup = 1, ClassMask = 4, RequiredLevel = 1, WireUsesDurability = true } : null);

        internal InventorySnapshot Read() => OpenInventory().Get(Character.AccountId, Character.Id);
    }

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

        internal static async Task<Transport> Open(Fixture fixture)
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
                var session = new ZoneSession(fixture.Character, new(fixture.DatabasePath), fixture.OpenInventory(), []);
                return new(client, accepted, connection, peer, session, fixture.Seeded);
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
