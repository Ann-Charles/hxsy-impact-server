using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SceneMovementControlTests
{
    private const string ClientHash = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    private const string ResourceHash = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
    private static ClientCombatEffectProgramCatalog Programs() => new(
        new(new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db", ClientHash, ResourceHash)),
        new(new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db", ClientHash, ResourceHash)));

    public static async Task Run()
    {
        var programs = Programs();
        VerifyPlayerAndIncarnation(programs);
        VerifyPatrolModes(programs);
        VerifyOverlappingControls(programs);
        VerifyAiReasons();
        await VerifyNativeTransport(programs);
        await VerifyBiologyTransport(programs);
        await VerifyNativeBuffLifecycle(programs);
        await VerifyNativeScreenMessages(programs);
    }

    private static async Task VerifyNativeScreenMessages(ClientCombatEffectProgramCatalog programs)
    {
        var scene = ZoneSceneRuntime.CreateSharedScene(null);
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var observer = scene.World.RegisterPlayer(2, 2, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var selected = new uint[] { 45444, 36251 }.ToDictionary(id => id, id =>
        {
            var actual = programs.Get(id).Program!;
            Require(actual.Once.OfType<CandidateEffectScreenMessageCommand>().Count() == 0
                && actual.MacroDiagnostics.Any(d => d.MacroKind == 1074
                    && d.MappingStatus == EffectCommandMappingStatus.AwaitingCurrentEvidence),
                "Conflicting1074 must not compile as a screen-message macro.");
            // Transport fixtures explicitly provide typed messages. They prove
            // the publisher, not an unverified1074/1077 macro mapping.
            return new CandidateCombatEffectProgram(actual.Definition, [], [],
                [new CandidateEffectScreenMessageCommand(1, 1, $"screen fixture {id}", 30)], [])
                { DirectGaps = [] };
        });
        var runtime = new CandidateCombatEffectRuntime(id => new(selected[id], null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty);
        Require(scene.World.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([])), "Screen runtime scene binding failed.");
        await using var wire = await Transport.Open(scene, lease);
        await using var neighbor = await Transport.Open(scene, observer);
        await wire.Refresh(); await wire.Drain(); await neighbor.Refresh(); await neighbor.Drain();
        foreach (var (id, program) in selected)
        {
            var before = scene.World.Snapshot();
            var proposal = runtime.PrepareBatch([new(id, owner, owner, 1, 1, -1)], before.Elapsed);
            try
            {
                scene.World.TryCommitCombatEffectState(proposal, [], () => throw new InvalidDataException("presentation rollback fixture"));
                throw new InvalidOperationException("A failed persistence callback was ignored.");
            }
            catch (InvalidDataException) { }
            Require(scene.World.Snapshot().LastWorldEffectSequence == before.LastWorldEffectSequence,
                "Screen message escaped before its transaction committed.");
            proposal = runtime.PrepareBatch([new(id, owner, owner, 1, 1, -1)], before.Elapsed);
            Require(scene.World.TryCommitCombatEffectState(proposal), "Typed screen command did not commit.");
            await wire.Refresh(); await neighbor.Refresh();
            var message = (await wire.Drain()).Single(p => Id(p) == 25526);
            var expected = program.Once.OfType<CandidateEffectScreenMessageCommand>().Single();
            var length = BinaryPrimitives.ReadUInt16LittleEndian(message.AsSpan(4));
            Require(BinaryPrimitives.ReadUInt16LittleEndian(message.AsSpan(2)) == 12
                && System.Text.Encoding.UTF8.GetString(message.AsSpan(6, length)) == expected.Text
                && BinaryPrimitives.ReadUInt16LittleEndian(message.AsSpan(6 + length)) == expected.Duration
                && BinaryPrimitives.ReadUInt32LittleEndian(message.AsSpan(8 + length)) == 0
                && message.Length == 12 + length
                && (await neighbor.Drain()).All(p => Id(p) != 25526)
                && scene.World.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).Position == new ScenePoint(10, 10),
                "Screen message changed movement, wire fields or leaked to another player.");
        }
    }

    private static async Task VerifyNativeBuffLifecycle(ClientCombatEffectProgramCatalog programs)
    {
        var clock = new Clock(); var publicationClock = new Clock();
        var scene = ZoneSceneRuntime.CreateSharedScene(null, clock);
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = Runtime(programs, owner);
        void Apply(int duration, int stack = 1)
        {
            var proposal = runtime.PrepareBatch([new(ControlEffectId, owner, owner, 1, stack, duration)], scene.World.Snapshot().Elapsed);
            var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(proposal.Result, _ => owner.ActorId,
                "canonical .58 control effect, explicit own-player native source fixture");
            Require(scene.World.TryCommitCombatEffectState(proposal, bindings), "Qualified buff graph failed to commit.");
        }
        await using var wire = await Transport.Open(scene, lease, publicationClock);
        await wire.Refresh(); await wire.Drain();
        Apply(50); await wire.Refresh();
        var first = (await wire.Drain()).Single(packet => Id(packet) == 17501);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(10)) == 50,
            "Combat projection lost its scene deadline.");
        clock.Set(2); Apply(100); await wire.Refresh();
        var refresh = (await wire.Drain()).Single(packet => Id(packet) == 17501);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(refresh.AsSpan(10)) == 100,
            "A committed refresh did not replace the displayed duration.");
        clock.Set(12); await wire.Refresh();
        var removed = (await wire.Drain()).Single(packet => Id(packet) == 28356);
        publicationClock.Set(.249); await wire.Refresh();
        Require((await wire.Drain()).All(packet => Id(packet) != 28336), "Combat cleanup ran before its deferred UI turn.");
        publicationClock.Set(.250); await wire.Refresh();
        var cleanup = (await wire.Drain()).Single(packet => Id(packet) == 28336);
        Require(cleanup[10] == removed[10] && BinaryPrimitives.ReadUInt32LittleEndian(cleanup.AsSpan(6)) == ControlEffectId,
            "Combat cleanup lost the original removal identity/revision.");
        Apply(50); await wire.Refresh(); await wire.Drain();
        Apply(50, -1); await wire.Refresh();
        Require((await wire.Drain()).Count(packet => Id(packet) == 28356) == 1, "Explicit dispel missed the shared exit.");
        Apply(50); await wire.Refresh(); await wire.Drain();
        publicationClock.Set(.5); await wire.Refresh();
        Require((await wire.Drain()).All(packet => Id(packet) != 28336), "Combat renewal retained stale cleanup.");
        clock.Set(13);
        await using var reconnect = await Transport.Open(scene, lease, publicationClock);
        await reconnect.Refresh();
        var restored = (await reconnect.Drain()).Single(packet => Id(packet) == 17501);
        Require(BinaryPrimitives.ReadUInt32LittleEndian(restored.AsSpan(10)) == 40,
            "Combat observer re-entry restarted the effect's five-second lifetime.");
        Console.WriteLine("PASS canonical combat buff TCP add/refresh, natural expiry, deferred UI, dispel, renewal and remaining-time re-entry.");
    }

    private static void VerifyPlayerAndIncarnation(ClientCombatEffectProgramCatalog programs)
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("S002"), [], clock);
        var lease = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = Runtime(programs, owner);
        Require(world.MovePlayer(lease, new(11, 10)), "Initial source observation refused.");
        Commit(world, runtime, owner, TimeSpan.Zero, 50);
        var blocked = world.ObservePlayerMovement(lease, new(12, 10));
        Require(blocked is { Accepted: false, Player.MovementStopSequence: 1 }
            && blocked.Player.Position == new ScenePoint(11, 10), "NoMove accepted a later source or missed immediate cancellation.");
        clock.Set(2);
        Commit(world, runtime, owner, TimeSpan.FromSeconds(2), 100);
        Require(world.Snapshot().Actors.Single().MovementStopSequence == 1,
            "A saturated same-level refresh manufactured another Start cancellation.");
        Commit(world, runtime, owner, TimeSpan.FromSeconds(2), 100, level: 2);
        Require(world.Snapshot().Actors.Single().MovementStopSequence == 2,
            "Repeat Start did not clear movement again while already controlled.");
        clock.Set(5);
        ObserveAtDeadline(world, runtime, TimeSpan.FromSeconds(5));
        Require(!world.MovePlayer(lease, new(12, 10)), "Original deadline restored a refreshed effect.");
        clock.Set(12);
        ObserveAtDeadline(world, runtime, TimeSpan.FromSeconds(12));
        Require(world.MovePlayer(lease, new(12, 10)), "Complete final zero count did not restore observation.");

        // A detached proposal cannot transfer controls to a replacement login.
        var stale = runtime.PrepareBatch([new(ControlEffectId, owner, owner, 1, 1, 50)], TimeSpan.FromSeconds(12));
        var replacement = world.RegisterPlayer(1, 1, new(20, 20), 100, 100);
        Require(!world.TryCommitCombatEffectState(stale) && !world.MovePlayer(lease, new(30, 30))
            && world.MovePlayer(replacement, new(21, 20)), "Old control owner affected a replacement incarnation.");
    }

    private static void VerifyPatrolModes(ClientCombatEffectProgramCatalog programs)
    {
        foreach (var mode in Enumerable.Range(0, 7))
        {
            var clock = new Clock();
            var world = new SharedSceneInstance(new("S002"), [Placement(mode)], clock);
            var actor = Biology(world);
            var owner = new CombatEffectEntity(actor.ActorId, world.Snapshot().PatrolStates!.Single().Incarnation);
            var runtime = Runtime(programs, owner);
            clock.Set(1); var before = Biology(world); var patrol = world.Snapshot().PatrolStates!.Single().State;
            Commit(world, runtime, owner, TimeSpan.FromSeconds(1), 50);
            Require(Biology(world).PatrolMotion is { IsMoving: false } && Biology(world).MovementStopSequence == 1,
                $"mode{mode}: Start did not actually stop.");
            clock.Set(3);
            Require(Biology(world).Position == before.Position && world.Snapshot().PatrolStates!.Single().State == patrol,
                $"mode{mode}: movement, source cursor or completion advanced while blocked.");
            clock.Set(6); ObserveAtDeadline(world, runtime, TimeSpan.FromSeconds(6));
            Require(Biology(world).Position == before.Position && Biology(world).PatrolMotion?.Goal == before.PatrolMotion?.Goal
                && Biology(world).PatrolMotion?.SourceSlot == before.PatrolMotion?.SourceSlot,
                $"mode{mode}: expiry replayed blocked time or selected a different segment.");
            clock.Set(7);
            Require(Biology(world).Position.X == before.Position.X + 1 && Biology(world).Position.Y == before.Position.Y,
                $"mode{mode}: restored segment did not advance with its original speed.");
        }
    }

    private static void VerifyAiReasons()
    {
        var profile = new SceneOrdinaryAiProfile(1, 2, 2, 1, 100, SceneOrdinaryAiGuardDefault.Unknown,
            SceneOrdinaryAiReturnPolicy.GroupNoneBirth, new(false, false, false, false, false));
        var ai = new SceneOrdinaryAiController(Placement(3) with { AiProfile = profile }, profile, new());
        var target = new SceneOrdinaryAiTarget(1, Guid.NewGuid(), new(30, 10), 1);
        ai.Engage(TimeSpan.Zero, target); ai.Advance(TimeSpan.FromSeconds(1), true, target);
        var frozen = ai.Position; var identity = ai.State.TargetIdentity;
        ai.SetMovementBlocked(TimeSpan.FromSeconds(1), true);
        ai.Advance(TimeSpan.FromSeconds(3), true, target);
        Require(ai.Position == frozen && !ai.Motion.IsMoving && ai.State.TargetIdentity == identity,
            "Hunt control lost its enemy or integrated movement.");
        ai.Advance(TimeSpan.FromSeconds(3), true, null);
        Require(ai.State.Phase == SceneOrdinaryAiPhase.Return && ai.State.ReturnCompletions == 0,
            "Blocked Return treated cancelled motion as an arrival.");
        ai.SetMovementBlocked(TimeSpan.FromSeconds(4), false);
        ai.Advance(TimeSpan.FromSeconds(5), true, null);
        Require(ai.State.Phase == SceneOrdinaryAiPhase.Roam && ai.State.ReturnCompletions == 1,
            "Return did not resume and complete from its preserved goal.");

        var holdProfile = profile with { GuardRadius = 0, GuardDefault = SceneOrdinaryAiGuardDefault.Unknown };
        var hold = new SceneOrdinaryAiController(Placement(3), holdProfile, new());
        hold.Engage(TimeSpan.Zero, target);
        hold.SetMovementBlocked(TimeSpan.Zero, true); hold.SetMovementBlocked(TimeSpan.FromSeconds(3), false);
        hold.Advance(TimeSpan.FromSeconds(4), true, target);
        Require(hold.State.Phase == SceneOrdinaryAiPhase.Hold && !hold.Motion.IsMoving,
            "Control expiry erased an independent unknown-guard hold.");
        var noMelee = new SceneOrdinaryAiController(Placement(3), profile with
            { CandidateFlags = profile.CandidateFlags with { NoMeleeAttack = true } }, new());
        noMelee.Engage(TimeSpan.Zero, target);
        noMelee.SetMovementBlocked(TimeSpan.Zero, true); noMelee.SetMovementBlocked(TimeSpan.FromSeconds(3), false);
        noMelee.Advance(TimeSpan.FromSeconds(4), true, target);
        Require(!noMelee.Motion.IsMoving && noMelee.State.Reason == SceneOrdinaryAiReason.NoMeleeAttack,
            "Control expiry erased the independent no-melee stop.");
        noMelee.Advance(TimeSpan.FromSeconds(5), false, target);
        noMelee.SetMovementBlocked(TimeSpan.FromSeconds(5), true); noMelee.SetMovementBlocked(TimeSpan.FromSeconds(6), false);
        Require(noMelee.State.Phase == SceneOrdinaryAiPhase.Dead && !noMelee.Motion.IsMoving,
            "Control expiry resumed a dead AI.");
    }

    private static void VerifyOverlappingControls(ClientCombatEffectProgramCatalog programs)
    {
        var clock = new Clock(); var world = new SharedSceneInstance(new("S002"), [], clock);
        var player = world.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(player.ActorId, player.Token); var runtime = Runtime(programs, owner);
        Require(world.TryCommitCombatEffectState(runtime.PrepareBatch([
            new(ControlEffectId, owner, owner, 1, 1, 50), new(37423, owner, owner, 1, 1, 100)], TimeSpan.Zero)),
            "Overlapping canonical controls refused.");
        Require(world.TryReadCombatControls(owner, out var controls) && controls!.TryGet(CandidateEffectControl.NoMove, out var count)
            && count == 2, "Separate control owners did not retain two contributions.");
        clock.Set(5); ObserveAtDeadline(world, runtime, TimeSpan.FromSeconds(5));
        Require(!world.MovePlayer(player, new(11, 10)), "First expiry restored the second active control.");
        clock.Set(10); ObserveAtDeadline(world, runtime, TimeSpan.FromSeconds(10));
        Require(world.MovePlayer(player, new(11, 10)), "Last independent control did not release movement.");
    }

    private static async Task VerifyBiologyTransport(ClientCombatEffectProgramCatalog programs)
    {
        var clock = new Clock();
        var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "40325"; fields[1] = "M025020"; fields[10] = "5";
        var definition = new SceneBiologyDefinition(40325, "Movement fixture", null, "1", fields,
            CandidateAiMovement: new(1, 1, 1, "1", 1, "C_Ai.ini", "V1", "synthetic", []));
        var route = Enumerable.Repeat("0", 115).ToArray(); route[0] = "1";
        route[1] = "40"; route[2] = "10"; route[8] = "30"; route[9] = "10"; route[113] = "3";
        var patrol = new ScenePatrolDefinition("1", 1, 0, route, null);
        var map = new SceneMapData(2, "Movement fixture", "S002", [SceneTestData.Placement(1, definition, 10, 10, patrol)], [patrol], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map, clock);
        var player = scene.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var actor = Biology(scene.World);
        var owner = new CombatEffectEntity(actor.ActorId, scene.World.Snapshot().PatrolStates!.Single().Incarnation);
        var runtime = Runtime(programs, owner);
        await using var wire = await Transport.Open(scene, player);
        await wire.Refresh(); Require((await wire.Drain()).Count == 2, "Moving biology fixture failed initial spawn/goal.");
        clock.Set(1); scene.World.Snapshot(); Commit(scene.World, runtime, owner, TimeSpan.FromSeconds(1), 50);
        await wire.Refresh();
        Require((await wire.Drain()) is [var stop] && IsStop(stop, actor.ActorId), "Biology Start missed native Stop.");
        clock.Set(3); await wire.Refresh(); Require((await wire.Drain()).Count == 0, "Blocked biology continued issuing goals.");
        clock.Set(6); ObserveAtDeadline(scene.World, runtime, TimeSpan.FromSeconds(6)); await wire.Refresh();
        Require((await wire.Drain()) is [var move] && Id(move) == SceneEntityPackets.MoveMessage && !IsStop(move, actor.ActorId),
            "Biology expiry failed to publish the restored original goal.");
        Commit(scene.World, runtime, owner, TimeSpan.FromSeconds(6), 1);
        clock.Set(7); await wire.Refresh();
        Require((await wire.Drain()) is [var shortStop, var restored]
            && IsStop(shortStop, actor.ActorId) && Id(restored) == SceneEntityPackets.MoveMessage && !IsStop(restored, actor.ActorId),
            "A control shorter than the observer tick lost its cancellation or stranded the restored client goal.");
        await wire.Refresh(); Require((await wire.Drain()).Count == 0, "A short control replayed its cancellation/restore.");
    }

    private static async Task VerifyNativeTransport(ClientCombatEffectProgramCatalog programs)
    {
        var clock = new Clock(); var policy = new LocalScenePolicy();
        // The own-player stop uses the existing current mode101 codec. No biology spawn is needed.
        var scene = ZoneSceneRuntime.CreateSharedScene(null, clock, policy);
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 100, 100);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token); var runtime = Runtime(programs, owner);
        await using var wire = await Transport.Open(scene, lease);
        await wire.Refresh(); await wire.Drain();
        Commit(scene.World, runtime, owner, TimeSpan.Zero, 50);
        await wire.Refresh();
        var stopped = await wire.Drain();
        Require(stopped.Count(p => IsStop(p, lease.ActorId)) == 1, "Tick did not stop the exact own-player lease once.");
        await wire.Refresh(); Require((await wire.Drain()).Count == 0, "Unchanged control repeated a stop.");
        var request = new MovementRequest(11, 10, 20, 10, [], 0, 7, 0);
        var result = await wire.Observe(request);
        var packets = await wire.Drain();
        Require(result is { Accepted: false } && packets.Count == 2
            && Id(packets[0]) == MovementPackets.PositionAcknowledgementMessage && IsStop(packets[1], lease.ActorId),
            "Controlled input missed ACK(authority) -> Stop ordering.");
        var r = new PacketReader(packets[0]); r.U16();
        Require(r.U32() == lease.ActorId && BitConverter.UInt32BitsToSingle(r.U32()) == 10
            && BitConverter.UInt32BitsToSingle(r.U32()) == 10, "Rejected source was echoed instead of authority."); r.End();
        clock.Set(5); ObserveAtDeadline(scene.World, runtime, TimeSpan.FromSeconds(5));
        Require((await wire.Observe(request)) is { Accepted: true }, "Expiry did not restore native movement request.");
        Require((await wire.Drain()).Count == 1, "Restored input still emitted cancellation.");
    }

    // Filled with a supported canonical .58 2055 definition, never a parallel resource definition.
    private const uint ControlEffectId = 37201;
    private static CandidateCombatEffectRuntime Runtime(ClientCombatEffectProgramCatalog programs, CombatEffectEntity owner)
    {
        var program = programs.Get(ControlEffectId).Program;
        Require(program is { Gaps.Count: 0 } && program.Controls.Any(c => c.Control == CandidateEffectControl.NoMove),
            "Canonical movement control fixture is not supported.");
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
            (_, _, _, _) => new(true, true, "qualified ordinary movement fixture; not native special kind11"));
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        return runtime;
    }
    private static void Commit(SharedSceneInstance world, CandidateCombatEffectRuntime runtime, CombatEffectEntity owner,
        TimeSpan now, int duration, ushort level = 1) => Require(world.TryCommitCombatEffectState(
            runtime.PrepareBatch([new(ControlEffectId, owner, owner, level, 1, duration)], now)), "Control commit refused.");
    private static void ObserveAtDeadline(SharedSceneInstance world, CandidateCombatEffectRuntime runtime, TimeSpan now)
    {
        Require(world.Snapshot().Elapsed == now && world.ReadCombatEffectFaults().Count == 0,
            "Natural scene observation did not advance a qualified effect clock.");
        Require(runtime.NextAt is null || runtime.NextAt > now, "Natural tick retained a due effect clock.");
    }
    private static LocalScenePlacement Placement(int mode) => new(1, 40325, new(10, 10),
        IsOffensiveTarget: true, InitialMaxHp: 100, PatrolEnabled: true, WalkSpeed: 1, RunSpeed: 2,
        PatrolRoute: new(mode, [new(0, new(40, 10), 0, 0), new(1, new(30, 10), 0, 0), new(2, new(50, 10), 0, 0)]));
    private static SharedSceneActor Biology(SharedSceneInstance world) => world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology);
    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static bool IsStop(byte[] packet, uint actor) => Id(packet) == SceneEntityPackets.MoveMessage
        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == actor
        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(10)) == 101;
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public void Set(double seconds) => ticks = TimeSpan.FromSeconds(seconds).Ticks;
    }
    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
        ZoneSceneRuntime runtime, CancellationTokenSource timeout) : IAsyncDisposable
    {
        public static async Task<Transport> Open(ZoneSceneDefinition scene, ScenePlayerLease lease, Clock? publicationClock = null)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token); var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept; var connection = new GameConnection(accepted.GetStream());
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token); await handshake;
                return new(client, accepted, connection, peer,
                    new(scene, lease, buffPublisher: new(timeProvider: publicationClock)), timeout);
            }
            finally { listener.Stop(); }
        }
        public Task<bool> Refresh() => runtime.RefreshAsync(connection, timeout.Token);
        public Task<ScenePlayerMovementObservation?> Observe(MovementRequest request)
            => runtime.ObserveMovementAsync(connection, request, timeout.Token);
        public async Task<IReadOnlyList<byte[]>> Drain()
        {
            await connection.SendAsync(new PacketWriter(65535).Build(), timeout.Token); var result = new List<byte[]>();
            while (true) { var p = await peer.ReadAsync(timeout.Token); if (Id(p) == 65535) return result; result.Add(p); }
        }
        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync(); await runtime.DisposeAsync(); await connection.DisposeAsync();
            accepted.Dispose(); client.Dispose(); timeout.Dispose();
        }
    }
}
