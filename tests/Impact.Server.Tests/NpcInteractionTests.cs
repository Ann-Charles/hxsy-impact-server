using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class NpcInteractionTests
{
    private const string GameHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string IndexHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";

    public static async Task Run()
    {
        Protocol();
        TargetGuards();
        var directory = Path.Combine("work", "tmp", "tests", "npc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = "010219"; fields[1] = "N001001"; fields[10] = "3"; fields[48] = "5163###";
        fields[49] = "#:Service 5172 3 1 #:::::#:::::#";
        fields[50] = "#:Talk 1040 1041 0#:::::#:::::##:";
        fields[51] = "#:Talk 1040 1041 #:If_InventoryItem 42 1 1::::#:GiveBuff 99 1::::#";
        fields[52] = "#:Service 5172 3 999 #:::::#:::::#";
        var store = Enumerable.Repeat("", 123).ToArray(); store[0] = "0001";
        var sources = new[]
        {
            Source("C_Biology.ini", 71, [fields], 1),
            Source("C_Store.ini", 123, [store], 2),
            Source("C_Dialogue.ini", 2, [new[] { "5163", "Greeting" }, new[] { "5172", "Shop" },
                new[] { "1040", "Option" }, new[] { "1041", "Reply" }], 3)
        };
        var path = Path.Combine(directory, "reference.db");
        var dataset = new ClientResourceDataset("synthetic-npc", new string('a', 64), new string('b', 64), "{}", sources, []);
        ClientResourceImporter.Publish(path, dataset);
        var hash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var catalog = new ClientNpcInteractionCatalog(resources);
        var dialogue = catalog.GetDialogue(10219)!;
        Require(dialogue is { BiologyId: 10219, GreetingDialogueId: 5163 } && dialogue.Options.Count == 2
            && dialogue.Options[0] is { MenuDialogueId: 5172, Kind: NpcDialogueActionKind.Shop, StoreId: 1 }
            && dialogue.Options[1] is { MenuDialogueId: 1040, Kind: NpcDialogueActionKind.Talk, NextDialogueId: 1041 }
            && dialogue.Issues.Count == 2 && catalog.GetDialogue(1) is null,
            "Original NPC/store IDs, option order, script conditions or missing-store guard changed.");
        Require(hash == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "NPC catalog modified the static reference.");
        CanonicalCatalog();
        await Session(directory, fields, catalog);
    }

    private static void Protocol()
    {
        Require(NpcInteractionPackets.ReadActor(new PacketReader([0, 0, 0, 192])) == 0xC0000000
            && NpcInteractionPackets.ReadSelection(new PacketReader([255, 255])) == ushort.MaxValue,
            "NPC actor signed routing or u16 selection width changed.");
        Expect(() => NpcInteractionPackets.ReadActor(new PacketReader([1, 2, 3])));
        Expect(() => NpcInteractionPackets.ReadSelection(new PacketReader([0, 0, 1])));
        Expect(() => NpcInteractionPackets.ReadUnsupportedBuy(new PacketReader([0, 0, 0, 0])));
        var reader = new PacketReader(NpcInteractionPackets.Dialogue(10219, 5163,
            [new(5172, NpcDialogueActionKind.Shop, StoreId: 1, ShopType: "item_shop")]));
        Require(reader.U16() == 19722 && reader.U32() == 5163 && reader.U16() == 1
            && reader.U32() == 5172 && reader.String() == "" && reader.U16() == 0
            && reader.Byte() == 0 && reader.U32() == 10219, "Native dialogue field order changed."); reader.End();
        var shop = new PacketReader(NpcInteractionPackets.EnterShop(10219,
            new(5172, NpcDialogueActionKind.Shop, StoreId: 514, ShopType: "equipment_shop")));
        Require(shop.U16() == 65429 && shop.U32() == 10219 && shop.U16() == 514 && shop.U16() == 0
            && shop.String() == "equipment_shop", "Shop packet used runtime actor ID or wrong field widths."); shop.End();
        var close = new PacketReader(NpcInteractionPackets.CloseDialogue());
        Require(close.U16() == 19722 && close.U32() == uint.MaxValue && close.U16() == 0
            && close.Byte() == 1 && close.U32() == 0, "Native close sentinel changed."); close.End();
    }

    private static void TargetGuards()
    {
        var player = new SharedSceneActor(1, SceneActorKind.Player, 0, 0, new(10, 10), 1, 1, 1, false);
        var npc = new SharedSceneActor(0xC0000000, SceneActorKind.Biology, 11, 10219, new(20, 20), 1, 1, 1, false);
        SharedSceneObservation Observe(SharedSceneActor target, SharedSceneActor? observer = null) =>
            new(new(TimeSpan.Zero, 1, [target, observer ?? player]), observer ?? player);
        Require(NpcInteractionState.ValidateTarget(Observe(npc), npc.ActorId, true, 10219) == npc,
            "V15 candidate square boundary was rejected.");
        Require(NpcInteractionState.ValidateTarget(Observe(npc), npc.ActorId, false) is null
            && NpcInteractionState.ValidateTarget(Observe(npc), 10219, true) is null
            && NpcInteractionState.ValidateTarget(Observe(npc), npc.ActorId, true, 10220) is null
            && NpcInteractionState.ValidateTarget(Observe(npc with { CurrentHp = 0 }), npc.ActorId, true) is null
            && NpcInteractionState.ValidateTarget(Observe(npc with { Kind = SceneActorKind.Player }), npc.ActorId, true) is null
            && NpcInteractionState.ValidateTarget(Observe(npc with { IsOffensiveTarget = true }), npc.ActorId, true) is null
            && NpcInteractionState.ValidateTarget(Observe(npc with { Position = new(20.01f, 20) }), npc.ActorId, true) is null
            && NpcInteractionState.ValidateTarget(Observe(npc, player with { CurrentHp = 0 }), npc.ActorId, true) is null,
            "Visibility, entity kind, identity, life or range authorization was bypassed.");
    }

    private static void CanonicalCatalog()
    {
        var path = Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) { Console.WriteLine("SKIP canonical NPC reference: local sample absent."); return; }
        var catalog = new ClientNpcInteractionCatalog(new(path, GameHash, IndexHash));
        Require(catalog.GetDialogue(10219) is { GreetingDialogueId: 5163, Options.Count: 0 }
            && catalog.GetDialogue(10209)?.Options.Single() is { StoreId: 1, ShopType: "item_shop" }
            && catalog.GetDialogue(10210)?.Options.Single() is { StoreId: 514, ShopType: "equipment_shop" }
            && catalog.GetDialogue(10211)!.Options.Select(option => option.StoreId).SequenceEqual(new ushort[] { 3, 7 })
            && catalog.GetDialogue(10213) is { Options.Count: 0, Issues.Count: 1 }
            && catalog.GetDialogue(40323) is null,
            "Current S002 dialogues/stores were hardcoded, conditional scripts flattened, or monsters became NPCs.");
    }

    private static async Task Session(string directory, string[] fields, ClientNpcInteractionCatalog catalog)
    {
        var characters = new CharacterStore(Path.Combine(directory, "business.db")); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("npc-session");
        var character = characters.Create(account, 0, "NPC交互测试", 4, new byte[32]);
        var progress = new CharacterProgressStore(characters.DatabasePath);
        var inventory = new InventoryStore(characters.DatabasePath, _ => null);
        var biology = new SceneBiologyDefinition(10219, "NPC", null, "1", fields, TemplateMaxHp: 10, TemplateLevel: 1);
        var map = new SceneMapData(2, "Synthetic", "S002",
            [SceneTestData.Placement(11, biology, 466.198f, 437.207f)], [], []);
        var world = ZoneSceneRuntime.CreateSharedScene(map);
        await using var transport = await Transport.Open(character, progress, inventory, world, catalog);
        await transport.Enter();
        var actorId = world.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        async Task Request(ushort id, byte[] payload) => await transport.Handle(id, payload[2..]);
        await Request(27827, new PacketWriter(27827).U32(actorId).Build());
        var greeting = (await transport.Drain()).Single(packet => Id(packet) == 19722);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(greeting.AsSpan(2)) == 5163
            && BinaryPrimitives.ReadUInt16LittleEndian(greeting.AsSpan(6)) == 2, "Native greeting/menu was not sent.");
        var beforeAttacks = world.World.Snapshot();
        foreach (var mode in new byte[] { 0, 1, 2, 255 })
        {
            await Request(CombatRequests.OrdinaryAttackMessage, new PacketWriter(CombatRequests.OrdinaryAttackMessage)
                .U32(mode == 2 ? 0 : actorId).Byte(mode).Build());
            var replies = await transport.Drain();
            if (mode == 2)
            {
                Require(replies.Count == 0, "Ordinary cancellation received a false failure acknowledgement.");
                continue;
            }
            var rejected = replies.Single();
            Require(Id(rejected) == RequestFailurePackets.FailureMessage && rejected.Length == 10
                && BinaryPrimitives.ReadUInt32LittleEndian(rejected.AsSpan(2)) == CombatRequests.OrdinaryAttackMessage,
                "Unsupported ordinary modes did not produce the documented generic failure framing.");
        }
        var afterAttacks = world.World.Snapshot();
        Require(afterAttacks.Actors.SequenceEqual(beforeAttacks.Actors)
            && afterAttacks.LastCombatSequence == beforeAttacks.LastCombatSequence
            && inventory.Get(account, character.Id).Items.Count == 0,
            "Ordinary refusal changed player/NPC health, cache, movement, combat journal or inventory.");
        await Request(58997, new PacketWriter(58997).U16(0).Build());
        var opened = await transport.Drain();
        Require(opened.Any(packet => Id(packet) == 65429), "Server-held shop selection did not survive ordinary refusal or open the native store.");
        await Request(58997, new PacketWriter(58997).U16(0).Build());
        Require((await transport.Drain()).All(packet => Id(packet) != 65429), "Replayed selection reused a consumed menu.");
        await Request(27827, new PacketWriter(27827).U32(actorId).Build()); await transport.Drain();
        await Request(58997, new PacketWriter(58997).U16(ushort.MaxValue).Build()); await transport.Drain();
        await Request(58997, new PacketWriter(58997).U16(0).Build());
        Require((await transport.Drain()).All(packet => Id(packet) != 65429), "Cancel retained a reusable shop menu.");
        await Request(27827, new PacketWriter(27827).U32(actorId).Build()); await transport.Drain();
        await Request(58997, new PacketWriter(58997).U16(1).Build());
        Require((await transport.Drain()).Any(packet => Id(packet) == 19722
            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 1041), "Plain dialog option did not advance.");
        await Request(27827, new PacketWriter(27827).U32(actorId).Build()); await transport.Drain();
        await Request(58997, new PacketWriter(58997).U16(100).Build());
        Require((await transport.Drain()).All(packet => Id(packet) != 65429), "Forged option index opened a shop.");
        await Request(27827, new PacketWriter(27827).U32(actorId).Build()); await transport.Drain();
        var move = new PacketWriter(MovementRequests.MoveMessage);
        foreach (var coordinate in new[] { 600f, 600f, 600f, 600f }) move.U32(BitConverter.SingleToUInt32Bits(coordinate));
        await Request(MovementRequests.MoveMessage, move.U16(0).U16(0).U16(0).U32(0).Build()); await transport.Drain();
        await Request(58997, new PacketWriter(58997).U16(0).Build());
        Require((await transport.Drain()).All(packet => Id(packet) != 65429), "Remote selection bypassed range revalidation.");
        await Request(56923, new PacketWriter(56923).U16(ushort.MaxValue).U16(ushort.MaxValue).Byte(255).Build());
        Require((await transport.Drain()).Any(packet => Id(packet) == 1978)
            && inventory.Get(account, character.Id).Items.Count == 0, "Unsupported purchase mutated owned inventory.");
        await using var late = await Transport.Open(character, progress, inventory, world, catalog);
        await late.Enter();
        await late.Handle(27827, new PacketWriter(27827).U32(actorId).Build()[2..]); await late.Drain();
        world.World.RegisterPlayer(checked((uint)character.Id), character.Id, new(466.198f, 437.207f), 10, 10);
        await late.Handle(58997, new PacketWriter(58997).U16(0).Build()[2..]);
        Require((await late.Drain()).All(packet => Id(packet) != 65429), "Menu selection survived lease replacement.");
        await late.Handle(27827, new PacketWriter(27827).U32(actorId).Build()[2..]);
        Require((await late.Drain()).All(packet => Id(packet) != 65429
            && (Id(packet) != 19722 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == uint.MaxValue)),
            "Stale session lease opened an NPC dialogue.");
    }

    private static ClientResourceSource Source(string name, int columns, string[][] records, int hash)
    {
        var payload = Encoding.UTF8.GetBytes("V.1|" + columns + "|" + string.Join('|', records.SelectMany(row => row)) + "|");
        return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(payload),
            "utf-8-sig", null, payload, ClientResourceDatasetLoader.Parse(name, "data", payload));
    }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
        ZoneSession session) : IAsyncDisposable
    {
        private readonly CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
        public static async Task<Transport> Open(Character character, CharacterProgressStore progress,
            InventoryStore inventory, ZoneSceneDefinition scene, ClientNpcInteractionCatalog catalog)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer, new ZoneSession(character, progress, inventory, [],
                    sharedSceneDefinition: scene, npcInteractionCatalog: catalog));
            }
            finally { listener.Stop(); }
        }
        public async Task Handle(ushort id, byte[] body) => Require(await session.HandleAsync(id,
            new(body), connection, timeout.Token), "NPC fixture request was not handled.");
        public async Task Enter()
        {
            await Handle(43672, []); await peer.ReadAsync(timeout.Token);
            foreach (var id in ZoneInitializationPackets.RequestSequence) { await Handle(id, []); await peer.ReadAsync(timeout.Token); }
            await Handle(15433, []); await Drain();
        }
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(ushort.MaxValue).Build(), timeout.Token);
            var result = new List<byte[]>();
            while (true) { var packet = await peer.ReadAsync(timeout.Token); if (Id(packet) == ushort.MaxValue) return result; result.Add(packet); }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await session.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Malformed NPC body accepted."); }
}
