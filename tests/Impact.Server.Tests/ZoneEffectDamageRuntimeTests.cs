using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class ZoneEffectDamageRuntimeTests
{
    public static async Task Run()
    {
        await VerifyInterleavedDamageAndRecovery();
        await VerifyTerminalAndLease();
        await VerifyUnseenAndTrimmedHistory();
    }

    private static async Task VerifyInterleavedDamageAndRecovery()
    {
        var f = new Fixture(ai: true);
        await using var owner = await Transport.Open(f.Scene, f.Owner);
        await using var other = await Transport.Open(f.Scene, f.Other);
        Require(await owner.Refresh() && await other.Refresh(), "Effect observers were rejected.");
        await owner.Drain(); await other.Drain();
        Require(f.World.TryDamage(f.Other, f.Target.Actor.ActorId, 10, 10).Accepted, "Other damage fixture failed.");
        Require(f.Effect(4).Change is { BeforeHp: 90, AfterHp: 86 }, "The first effect did not own its actual HP transition.");
        // Exercise the real shared AI Return recovery between effect commits.
        f.World.MovePlayer(f.Other, new(200, 0)); f.World.MovePlayer(f.Owner, new(200, 0));
        Require(f.Hp == 100, "The intervening real Return recovery failed.");
        f.World.MovePlayer(f.Owner, new(0, 0)); f.World.MovePlayer(f.Other, new(0, 0));
        Require(f.Effect(6).Change is { BeforeHp: 100, AfterHp: 94 }
            && f.World.TryDamage(f.Other, f.Target.Actor.ActorId, 2, 10).Accepted && f.Hp == 92,
            "The second effect/other damage fixture failed.");
        Require(await owner.Refresh() && await other.Refresh(), "Effect observers expired.");
        var packets = HealthPackets(await owner.Drain());
        Require(packets.Count == 5, "Interleaved effects duplicated or omitted a native HP transition.");
        Hp(packets[0], f.Target.Actor.ActorId, -10); Effect(packets[1], f, 4);
        Hp(packets[2], f.Target.Actor.ActorId, 14); Effect(packets[3], f, 6);
        Hp(packets[4], f.Target.Actor.ActorId, -2);
        Require(ApplyHp(100, packets) == f.Hp, "Native effect deltas and corrections disagree with final authoritative HP.");
        var otherPackets = HealthPackets(await other.Drain());
        Require(otherPackets.Count == 1, "Another source lease received own-source cached effect damage.");
        Hp(otherPackets[0], f.Target.Actor.ActorId, -8);
        Require(await owner.Refresh() && HealthPackets(await owner.Drain()).Count == 0,
            "Already published effect HP or recovery replayed.");
    }

    private static async Task VerifyTerminalAndLease()
    {
        var f = new Fixture(3);
        await using var owner = await Transport.Open(f.Scene, f.Owner);
        Require(await owner.Refresh(), "Terminal effect observer was rejected."); await owner.Drain();
        Require(f.Effect(100).Change is { BeforeHp: 3, AfterHp: 0, ActualDamage: 3 },
            "Lethal effect did not clamp actual HP.");
        var entry = f.World.Snapshot().PlayerEffectDamageEvents!.Single();
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(f.World.OwnsPlayerEffectDamageTarget(entry)
            && !f.World.OwnsPlayerEffectDamageTarget(entry with { TargetIncarnation = Guid.NewGuid() }),
            "Terminal effect identity accepted another incarnation or lost retirement.");
        Require(await owner.Refresh(), "Terminal effect observer expired.");
        var terminal = await owner.Drain();
        Require(terminal.Count == 2 && Id(terminal[0]) == MeleeAttributeResultPackets.Message
            && Id(terminal[1]) == ActorStatePackets.ControlFlagsMessage,
            "Lethal effect did not publish exactly one native HP-applying result before death animation.");
        Effect(terminal[0], f, 3);
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "Lethal effect HP or death state replayed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(await owner.Refresh(), "The delayed terminal effect observer expired.");
        var removal = await owner.Drain();
        Require(removal.Count == 1 && Id(removal[0]) == SceneEntityPackets.RemoveMessage,
            "A delayed lethal effect cleared its native animation before the existing death window.");

        var stale = new Fixture();
        await using var previous = await Transport.Open(stale.Scene, stale.Owner);
        Require(await previous.Refresh(), "Stale-source fixture failed."); await previous.Drain();
        Require(stale.Effect(4).Accepted, "Old-source effect fixture failed.");
        var replacement = stale.World.RegisterPlayer(stale.Owner.ActorId, 1, new(0, 0), 351, 351);
        Require(!await previous.Refresh() && (await previous.Drain()).Count == 0,
            "A replaced source lease published effects for its replacement.");
        await using var next = await Transport.Open(stale.Scene, replacement);
        Require(await next.Refresh(), "Replacement effect observer was rejected.");
        var birth = await next.Drain();
        Require(birth.Count == 1 && Id(birth[0]) == SceneEntityPackets.SpawnMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(birth[0].AsSpan(75)) == 96,
            "Replacement observer replayed old effect damage or lost current spawn HP.");
    }

    private static async Task VerifyUnseenAndTrimmedHistory()
    {
        var unseen = new Fixture();
        await using var first = await Transport.Open(unseen.Scene, unseen.Owner);
        Require(unseen.Effect(4).Accepted && await first.Refresh(), "Unseen effect fixture failed.");
        var birth = await first.Drain();
        Require(birth.Count == 1 && Id(birth[0]) == SceneEntityPackets.SpawnMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(birth[0].AsSpan(75)) == 96,
            "An unseen effect target received historical HP-applying presentation before spawn.");
        Require(await first.Refresh() && (await first.Drain()).Count == 0,
            "Skipped unspawned effect history replayed after birth.");

        var trimmed = new Fixture(1000000);
        await using var owner = await Transport.Open(trimmed.Scene, trimmed.Owner);
        Require(await owner.Refresh(), "Trimmed journal observer was rejected."); await owner.Drain();
        for (var i = 0; i < 2049; i++) Require(trimmed.Effect(1).Accepted, "Trimmed journal effect failed.");
        Require(trimmed.World.Snapshot().PlayerEffectDamageEvents is { Count: 2048 }
            && await owner.Refresh(), "Effect journal boundary fixture failed.");
        var synchronized = await owner.Drain();
        Require(synchronized.Count == 1, "Trimmed journal replayed an incomplete effect history.");
        Hp(synchronized[0], trimmed.Target.Actor.ActorId, -2049);
    }

    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public ZoneSceneDefinition Scene { get; }
        public SharedSceneInstance World => Scene.World;
        public ScenePlayerLease Owner { get; }
        public ScenePlayerLease Other { get; }
        public SceneBiologyCombatTarget Target { get; }
        public uint Hp => World.Snapshot().Actors.Single(a => a.ActorId == Target.Actor.ActorId).CurrentHp;
        public Fixture(uint hp = 100, bool ai = false)
        {
            var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "1"; fields[1] = "M1"; fields[10] = "5";
            var definition = new SceneBiologyDefinition(1, "Synthetic", null, "1", fields,
                TemplateMaxHp: hp, TemplateLevel: 1, TemplateCategory: 1);
            if (ai)
            {
                var runtime = new CandidateAiRuntimeDefinition(1, 0, 0, false, 0, 0, false, 100,
                    false, 0, 0, "1", 0, "C_Ai.ini", "V.3", "synthetic", []);
                definition = definition with
                {
                    TemplateFlags = 0,
                    TemplateAttackRange = 2,
                    CandidateAiMovement = new(1, 1, 2, "1", 0, "C_Ai.ini", "V.3", "synthetic", [], runtime),
                    CandidateModelBounds = new(1, ModelBoundsKind.Biology, "m1", "M1.nif", [0, 0, 0, 0, 0, 1, 0],
                        1, 0, "BoundInfo.ini", "ini", "synthetic", "synthetic", [])
                };
            }
            var map = new SceneMapData(2, "Synthetic", "S002", [SceneTestData.Placement(1, definition, 0, 0)], [], []);
            Scene = ZoneSceneRuntime.CreateSharedScene(map, Clock, new(SpawnRadius: 20, DespawnRadius: 25));
            Owner = World.RegisterPlayer(1, 1, new(0, 0), 351, 351);
            Other = World.RegisterPlayer(2, 2, new(0, 0), 351, 351);
            var id = World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
            Require(World.TryGetBiologyCombatTarget(Owner, id, out var target), "Effect target capability failed."); Target = target!;
        }
        public SceneDamageResult Effect(uint amount) => World.TryCommitPlayerEffectDamage(Owner, Target, amount, 10, new(51245, 0, 0));
    }

    private static IReadOnlyList<byte[]> HealthPackets(IReadOnlyList<byte[]> packets) =>
        packets.Where(p => Id(p) is MeleeAttributeResultPackets.Message or ActorStatePackets.PropertyDeltaMessage).ToArray();
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Hp(byte[] packet, uint target, int delta)
    {
        var r = new PacketReader(packet);
        Require(r.U16() == ActorStatePackets.PropertyDeltaMessage && r.U32() == target
            && r.U16() == 0 && unchecked((int)r.U32()) == delta, "HP baseline correction differs."); r.End();
    }
    private static void Effect(byte[] packet, Fixture f, int damage)
    {
        var r = new PacketReader(packet); Require(r.U16() == MeleeAttributeResultPackets.Message, "Effect used the wrong native RMI.");
        var result = MeleeAttributeResultPackets.Parse(r);
        Require(result.SourceActorId == f.Owner.ActorId && result.TargetActorId == f.Target.Actor.ActorId
            && result.Field40 == 51245 && result.AttributeKey == 0 && result.RawValues is [var actual]
            && actual == -damage && result.Flags == 0, "Effect native metadata or actual HP delta differs.");
    }
    private static long ApplyHp(long initial, IReadOnlyList<byte[]> packets)
    {
        foreach (var packet in packets)
        {
            var r = new PacketReader(packet); var id = r.U16();
            if (id == MeleeAttributeResultPackets.Message)
                foreach (var delta in MeleeAttributeResultPackets.Parse(r).RawValues) initial = Math.Max(0, initial + delta);
            else { r.U32(); r.U16(); initial = Math.Max(0, initial + unchecked((int)r.U32())); r.End(); }
        }
        return initial;
    }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Advance(TimeSpan value) => ticks += value.Ticks;
    }
    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        Peer peer, ZoneSceneRuntime runtime, CancellationTokenSource timeout) : IAsyncDisposable
    {
        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer, new(scene, lease), timeout);
            }
            finally { listener.Stop(); }
        }
        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(65535).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true)
            {
                var packet = await peer.ReadAsync(timeout.Token);
                if (Id(packet) == 65535) return packets; packets.Add(packet);
            }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await runtime.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
