using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static partial class ZoneAutomaticCombatRuntimeTests
{
    private const ushort BarrierMessage = ushort.MaxValue;

    public static async Task Run()
    {
        await VerifyOwnedTargetAndOrderedPresentation();
        await VerifyFirstAppearanceAndNewView();
        await VerifyPersistenceFailureAndRetry();
        await VerifyMonsterPreparationTransport();
        await VerifyMonsterWorldEffectsTransport();
    }

    private static async Task VerifyMonsterWorldEffectsTransport()
    {
        var jump = new Fixture(monsterSkills: true, rootEffect: 58076);
        await using (var owner = await Transport.Open(jump.Scene, jump.Target))
        {
            _ = await owner.Refresh(); _ = await owner.Drain(); jump.Engage();
            _ = await owner.Refresh(); _ = await owner.Drain();
            Require(jump.Scene.World.DispatchMonsterSkills().Started == 1, "TCP jump did not start.");
            _ = await owner.Refresh(); var packets = await owner.Drain();
            var moves = packets.Where(p => Id(p) == SceneEntityPackets.MoveMessage).ToArray();
            Require(moves.Length == 1 && BinaryPrimitives.ReadUInt16LittleEndian(moves[0].AsSpan(10)) == 108,
                "TCP jump was preempted by ordinary Stop or used normal movement.");
            _ = await owner.Refresh(); Require((await owner.Drain()).Count == 0, "TCP jump cursor replayed.");
        }
        var burst = new Fixture(monsterSkills: true, rootEffect: 58078, collision: SceneCollisionTests.Wall(40));
        await using var target = await Transport.Open(burst.Scene, burst.Target);
        await using var observer = await Transport.Open(burst.Scene, burst.Other);
        _ = await target.Refresh(); _ = await observer.Refresh(); _ = await target.Drain(); _ = await observer.Drain();
        burst.Engage(); _ = burst.Scene.World.DispatchMonsterSkills();
        _ = await target.Refresh(); _ = await observer.Refresh(); _ = await target.Drain(); _ = await observer.Drain();
        burst.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var dispatch = burst.Scene.World.DispatchMonsterSkills();
        Require(dispatch.CommittedCuts == 1, "TCP burst did not commit: " + string.Join(';', dispatch.Faults.Select(f => f.Reason)));
        _ = await target.Refresh(); _ = await observer.Refresh();
        var cut = (await target.Drain()).ToList();
        var hp = cut.FindIndex(p => Id(p) == ActorStatePackets.PropertyDeltaMessage);
        var floating = cut.FindIndex(p => Id(p) == 47983);
        var knock = cut.FindIndex(p => Id(p) == SceneEntityPackets.MoveMessage
            && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(10)) == 105);
        Require(hp >= 0 && floating > hp && knock > floating
            && cut.All(p => Id(p) != SceneEntityPackets.MoveMessage
                || BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(10)) != 101),
            "TCP burst lost HP/float/knock order or snapped the player to its destination first.");
        Require(BinaryPrimitives.ReadUInt16LittleEndian(cut[knock].AsSpan(6)) == 319
            && burst.Scene.World.Snapshot().Actors.Single(a => a.ActorId == burst.Target.ActorId).Position == new ScenePoint(19.9375f, 10),
            "TCP forced destination disagrees with the authoritative wall stop.");
        Require((await observer.Drain()).All(p => Id(p) != 47983 && (Id(p) != SceneEntityPackets.MoveMessage
            || BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) != burst.Target.ActorId)),
            "World effects named an unregistered other-player actor.");
        _ = await target.Refresh(); Require((await target.Drain()).Count == 0, "TCP root movement replayed.");
    }

    private static async Task VerifyMonsterPreparationTransport()
    {
        var fixture = new Fixture(monsterSkills: true);
        await using var owner = await Transport.Open(fixture.Scene, fixture.Target);
        await using var observer = await Transport.Open(fixture.Scene, fixture.Other);
        _ = await owner.Refresh(); _ = await observer.Refresh();
        _ = await owner.Drain(); _ = await observer.Drain();
        fixture.Engage();
        _ = await owner.Refresh(); _ = await observer.Refresh();
        _ = await owner.Drain(); _ = await observer.Drain();
        Require(fixture.Scene.World.DispatchMonsterSkills().Started == 1, "TCP monster did not prepare.");
        _ = await owner.Refresh(); _ = await observer.Refresh();
        var warning = await owner.Drain();
        Require(warning.Count == 1 && Id(warning[0]) == MonsterSkillEventPackets.PreparationMessage
            && BinaryPrimitives.ReadUInt32LittleEndian(warning[0].AsSpan(4)) == fixture.Monster
            && BinaryPrimitives.ReadUInt32LittleEndian(warning[0].AsSpan(8)) == fixture.Target.ActorId,
            "Warning did not traverse the owned native TCP outlet.");
        Require((await observer.Drain()).All(p => Id(p) != MonsterSkillEventPackets.PreparationMessage),
            "Warning named an unregistered other-player target.");
        _ = await owner.Refresh(); Require((await owner.Drain()).Count == 0, "Warning cursor replayed.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(fixture.Scene.World.DispatchMonsterSkills().CommittedCuts == 0, "Preparation damaged the player.");
        _ = await owner.Refresh();
        var action = await owner.Drain();
        Require(action.Count == 1 && Id(action[0]) == MonsterSkillEventPackets.ActionMessage,
            "Prepared action did not follow its warning over TCP.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.Scene.World.DispatchMonsterSkills().CommittedCuts == 1, "TCP monster did not hit.");
        _ = await owner.Refresh();
        var cut = await owner.Drain();
        Require(cut.Count == 2 && Id(cut[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(cut[1]) == 8941, "Prepared hit lost common HP-before-result ordering.");
    }

    private static async Task VerifyOwnedTargetAndOrderedPresentation()
    {
        var fixture = new Fixture();
        await using var owner = await Transport.Open(fixture.Scene, fixture.Target);
        await using var observer = await Transport.Open(fixture.Scene, fixture.Other);
        Require(await owner.Refresh() && await observer.Refresh(), "Initial automatic-combat view failed.");
        await owner.Drain();
        await observer.Drain();
        fixture.Engage(); // Internal committed damage creates actual passive threat; no client attack packet is implied.
        await owner.Refresh();
        await observer.Refresh();
        await owner.Drain();
        await observer.Drain();
        var started = fixture.Scene.World.DispatchOrdinaryCombat();
        Require(started.Started == 1 && started.CommittedCuts == 0 && fixture.PersistenceCalls == 0,
            "A start duplicated per-view attacks or persisted HP before its hit deadline.");
        await owner.Refresh();
        await observer.Refresh();
        var ownStart = await owner.Drain();
        Require(ownStart.Count == 1 && Id(ownStart[0]) == OrdinaryMeleePackets.Message
            && Action(ownStart[0]) == 1020 && Target(ownStart[0]) == fixture.Target.ActorId,
            "An eligible explicit action was not sent to its owned target view.");
        Require((await observer.Drain()).All(packet => Id(packet) != OrdinaryMeleePackets.Message),
            "A view with no other-player appearance received an unknown target S219.");

        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var cut = fixture.Scene.World.DispatchOrdinaryCombat();
        Require(cut.CommittedCuts == 1 && fixture.PersistenceCalls == 1, "The first due cut was not committed exactly once.");
        var eventCut = fixture.Scene.World.Snapshot().CombatEvents!.Last();
        await owner.Refresh();
        await observer.Refresh();
        var packets = await owner.Drain();
        Require(packets.Count == 3 && Id(packets[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(packets[1]) == OrdinaryMeleePackets.Message && Action(packets[1]) == ushort.MaxValue
            && Id(packets[2]) == ChannelTextPackets.Message && packets[2][2] == (byte)PlayerNotificationCategory.DamageReceived,
            "Committed own HP must precede its direct result without a second HP producer.");
        Hp(packets[0], fixture.Target.ActorId, -checked((int)eventCut.HealthChange!.ActualDamage));
        Require((await observer.Drain()).All(packet => Id(packet) != OrdinaryMeleePackets.Message),
            "A cut bypassed the own-target lease filter.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0
            && fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 0 && fixture.PersistenceCalls == 1,
            "An unchanged Refresh or repeated dispatch replayed HP or a result.");

        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 1 && fixture.PersistenceCalls == 2,
            "The ordered second hit disappeared or was applied by a connection view.");
        await owner.Refresh();
        var second = await owner.Drain();
        Require(second.Count == 3 && Id(second[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(second[1]) == OrdinaryMeleePackets.Message && Id(second[2]) == ChannelTextPackets.Message,
            "The second cut lost HP/result/notification ordering.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0, "The consumed journal cursor replayed a second cut.");
    }

    private static async Task VerifyFirstAppearanceAndNewView()
    {
        var fixture = new Fixture();
        // Open before the start, but do not register the source actor in this view yet.
        await using var initial = await Transport.Open(fixture.Scene, fixture.Target);
        fixture.Engage();
        Require(fixture.Scene.World.DispatchOrdinaryCombat().Started == 1, "First-appearance fixture did not start.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 1, "First-appearance fixture did not commit.");
        Require(await initial.Refresh(), "Initial target view failed after a committed cut.");
        var packets = await initial.Drain();
        Require(packets.Any(packet => Id(packet) == SceneEntityPackets.SpawnMessage)
            && packets.All(packet => Id(packet) != OrdinaryMeleePackets.Message),
            "A source's first appearance replayed its historical start/cut against the current spawn state.");
        Require(await initial.Refresh() && (await initial.Drain()).Count == 0,
            "A skipped first-appearance event was replayed on the next refresh.");
        await using var newView = await Transport.Open(fixture.Scene, fixture.Target);
        Require(await newView.Refresh() && (await newView.Drain()).All(packet => Id(packet) != OrdinaryMeleePackets.Message),
            "A new connection view inherited the old view's historical journal boundary.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.Scene.World.DispatchOrdinaryCombat().CommittedCuts == 1, "Future cut fixture did not commit.");
        foreach (var view in new[] { initial, newView })
        {
            Require(await view.Refresh(), "A live target view failed for a future cut.");
            var future = await view.Drain();
            Require(future.Count == 3 && Id(future[0]) == ActorStatePackets.PropertyDeltaMessage
                && Id(future[1]) == OrdinaryMeleePackets.Message && Action(future[1]) == ushort.MaxValue
                && Id(future[2]) == ChannelTextPackets.Message && future[2][2] == 16,
                "Known-source future cuts failed independent per-view HP/result ordering.");
        }
    }

    private static async Task VerifyPersistenceFailureAndRetry()
    {
        var fixture = new Fixture { Busy = true };
        await using var owner = await Transport.Open(fixture.Scene, fixture.Target);
        await owner.Refresh();
        await owner.Drain();
        fixture.Engage();
        await owner.Refresh();
        await owner.Drain();
        fixture.Scene.World.DispatchOrdinaryCombat();
        await owner.Refresh();
        await owner.Drain();
        var before = fixture.Scene.World.Snapshot();
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var failed = fixture.Scene.World.DispatchOrdinaryCombat();
        Require(failed.CommittedCuts == 0 && failed.Faults is [{ Retryable: true }]
            && fixture.Scene.World.Snapshot().LastCombatSequence == before.LastCombatSequence,
            "A busy transaction consumed a cut or appended a result event.");
        Require(await owner.Refresh() && (await owner.Drain()).Count == 0,
            "An uncommitted cut produced HP or S219.");
        fixture.Busy = false;
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var retried = fixture.Scene.World.DispatchOrdinaryCombat();
        Require(retried.Started == 0 && retried.CommittedCuts == 1 && fixture.PersistenceCalls == 2,
            "Retry rerolled/restarted the attack rather than committing its original pending cut.");
        await owner.Refresh();
        var committed = await owner.Drain();
        Require(committed.Count == 3 && Id(committed[0]) == ActorStatePackets.PropertyDeltaMessage
            && Id(committed[1]) == OrdinaryMeleePackets.Message && Id(committed[2]) == ChannelTextPackets.Message,
            "A successful retry lost committed HP/result/notification ordering.");
    }

    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public ZoneSceneDefinition Scene { get; }
        public ScenePlayerLease Target { get; }
        public ScenePlayerLease Other { get; }
        public uint Monster { get; }
        public int PersistenceCalls { get; private set; }
        public bool Busy { get; set; }
        private CharacterInitialProfile profile = new(4, 1, 1000, 1000, 0, 0, 0, 0, 0, 0, 0,
            new Dictionary<ushort, ulong>(), PlayerCombatCacheSnapshot.SupportedProfileProvenance)
        { DerivedField36 = 0, DerivedField40 = 0 };

        public Fixture(uint initialHp = 1000, bool monsterSkills = false, uint? rootEffect = null, SceneCollisionMap? collision = null)
        {
            profile = profile with { CurrentHp = initialHp };
            SceneMonsterSkillProfile? SkillProfile(SceneBiologyDefinition biology)
            {
                var definition = new CurrentTargetedSkillDefinition(500, 0, 1020, 0, 30, 0, 4, 0, 0, 1,
                    new(0, 100, 30, 0, 0, 0, 0, 0, 0), "spell", "formula", Enumerable.Repeat("", 87).ToArray());
                SceneMonsterSkillEffectSource? effects = null;
                if (rootEffect is { } effectId)
                {
                    var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
                        ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
                    var source = new CurrentSkillEffectCatalog(resources);
                    effects = new(source.GetRuntimeKey(SharedSceneInstance.OrdinarySpellRuntimePolicy), source.Programs.Get);
                    definition = definition with { MaximumRange = 30, EffectIds = [effectId],
                        RootEffects = new(100, 80, "Canonical world effect TCP fixture") };
                }
                var action = new SceneMonsterSkillAction(definition, [TimeSpan.FromMilliseconds(200)], [1],
                    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), [])
                    { Preparation = rootEffect is null ? TimeSpan.FromSeconds(2) : TimeSpan.Zero, EffectKeys = [true] };
                return new(biology.ClientId, 1, [new(100, 100, 500, 0, [])],
                    new Dictionary<ushort, SceneMonsterSkillAction> { [500] = action }, new(1, 1, 20, 0, 130, 0, 0), 1, []) { Effects = effects };
            }
            Scene = ZoneSceneRuntime.CreateSharedScene(Map() with { Collision = collision ?? SceneCollisionTests.OpenMap() }, Clock,
                rootEffect is null ? new(SpawnRadius: 10, DespawnRadius: 15) : new(SpawnRadius: 100, DespawnRadius: 150),
                combatRandom: monsterSkills ? new AutomaticCombatTestData.Draws() : null,
                monsterSkills: monsterSkills ? SkillProfile : null);
            Require(Scene.World.CandidateAutomaticCombatPlacementCount == 1, "Synthetic current model/action profile was not qualified.");
            Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var cache), "Owned target cache fixture was rejected.");
            Target = Scene.World.RegisterPlayer(1, 1, rootEffect is null ? new(10, 10) : new(15, 10), profile.CurrentHp, profile.MaxHp, 1, cache,
                ScenePlayerCombatAuthority.LocalLevelOneClass4((id, before, max, after, expectedCache) =>
                {
                    PersistenceCalls++;
                    Require(id == 1 && max == profile.MaxHp && before == profile.CurrentHp,
                        "The authority callback lost character ownership or its shared HP baseline.");
                    Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var actualCache) && actualCache == expectedCache,
                        "The cut's authority snapshot differs from the committed profile's cache.");
                    if (Busy) throw new SqliteException("Synthetic pre-commit busy", 5);
                    profile = profile with { CurrentHp = after };
                    return new ScenePersistedHealth<bool>(true, after, max, profile);
                }));
            Other = Scene.World.RegisterPlayer(2, 2, new(10, 10), 1000, 1000);
            Monster = Scene.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        }

        public void Engage() => Require(Scene.World.TryDamage(Target, Monster, 1, 10).Accepted,
            "Internal committed damage did not create the real passive target threat.");
    }

    private static SceneMapData Map()
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = "40323"; fields[1] = "M025020"; fields[10] = "5";
        var resource = new ClientKfmResource(1, "biology/m025020.kfm", "synthetic-resource", "synthetic-hash",
            "synthetic-container", "synthetic-container-hash", 0, 1, 1, "", "",
            new("2.2.0.0b", "M025020.nif", "m025020", 38, 12));
        var model = new BiologyMotionDefinition(25020, "m25020", "M025020.kfm", "m025020", 0, [],
            "BiologyList.ini", "ini", 1, "synthetic-hash", "synthetic-resource", resource);
        var registry = new ModelActionDefinition(resource, "Bip01", [new(1020, "Attack.kf", 0, 100, 40)], 140);
        var timeline = new MotionTimelineDefinition("m025020", 1020, 3, "attack", "1020", 0, [],
            [new(.2f, "hit", "hit1", 1, []), new(.4f, "hit", "hit2", 2, []), new(.6f, "end", "end", 3, [])],
            "Motion.ini", "ini", 1, "synthetic-hash", "synthetic-resource");
        var runtime = new CandidateAiRuntimeDefinition(1, 0, 0, false, 0, 10, false, 45, false, 0, 0,
            "1", 0, "C_Ai.ini", "V.3", "synthetic-hash", []);
        var movement = new CandidateAiMovementDefinition(1, 1, 2, "1", 0, "C_Ai.ini", "V.3", "synthetic-hash", [], runtime);
        var bounds = new CandidateModelBoundsDefinition(25020, ModelBoundsKind.Biology, "m25020", "M025020.nif",
            [0, 0, 0, 0, 0, .5f, 0], .5f, 0, "BoundInfo.ini", "ini", "synthetic-hash", "synthetic-resource", []);
        var combat = new CandidateBiologyCombatDefinition(40323, 20, false, 100, false, 0, false,
            "40323", 0, "C_Biology.ini", "V.11", "synthetic-hash", "synthetic-resource", [],
            0, false, 0, false, 100, false, 75, false, 0, false);
        var definition = new SceneBiologyDefinition(40323, "Synthetic", null, "1", fields,
            TemplateMaxHp: 1000, TemplateLevel: 1, CandidateAiMovement: movement, TemplateAttackRange: 2,
            TemplateCategory: 1, TemplateFlags: 0, CandidateModelBounds: bounds, CandidateCombat: combat,
            MotionModel: model, ModelMeleeTimelines: [timeline], ModelActions: registry);
        return new(2, "Synthetic", "S002", [SceneTestData.Placement(1, definition, 10, 10)], [], []) { Collision = SceneCollisionTests.OpenMap() };
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static ushort Action(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
    private static uint Target(byte[] packet) => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6));
    private static void Hp(byte[] packet, uint actor, int delta)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == ActorStatePackets.PropertyDeltaMessage && reader.U32() == actor
            && reader.U16() == ActorStatePackets.CurrentHpProperty && unchecked((int)reader.U32()) == delta,
            "Owned HP synchronization differs from its committed actual loss.");
        reader.End();
    }

    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        public void Advance(TimeSpan elapsed) => Interlocked.Add(ref ticks, elapsed.Ticks);
    }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection,
        EncryptedPeer peer, ZoneSceneRuntime runtime, CancellationTokenSource timeout) : IAsyncDisposable
    {
        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept;
                var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await EncryptedPeer.Open(client.GetStream(), timeout.Token);
                await handshake;
                return new(client, accepted, connection, peer, new(scene, lease), timeout);
            }
            finally { listener.Stop(); }
        }

        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(BarrierMessage).Build(), timeout.Token);
            var packets = new List<byte[]>();
            while (true)
            {
                var packet = await peer.Read(timeout.Token);
                if (Id(packet) == BarrierMessage) return packets;
                packets.Add(packet);
            }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync();
            await runtime.DisposeAsync();
            await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }

    private sealed class EncryptedPeer(Stream stream, byte[] key)
    {
        private readonly Rc4 receiving = new(key);
        public static async Task<EncryptedPeer> Open(Stream stream, CancellationToken token)
        {
            var header = new byte[8];
            await stream.ReadExactlyAsync(header, token);
            var modulus = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header)];
            var exponent = new byte[BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4))];
            await stream.ReadExactlyAsync(modulus, token); await stream.ReadExactlyAsync(exponent, token);
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
            byte[] key = [1, 2, 3, 4, 5];
            await stream.WriteAsync(rsa.Encrypt(key, RSAEncryptionPadding.Pkcs1), token);
            return new(stream, key);
        }
        public async Task<byte[]> Read(CancellationToken token)
        {
            var header = new byte[2]; await stream.ReadExactlyAsync(header, token);
            var payload = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header)];
            await stream.ReadExactlyAsync(payload, token); receiving.Transform(payload); return payload;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
