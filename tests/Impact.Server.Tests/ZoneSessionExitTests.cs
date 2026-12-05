using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

internal static class ZoneSessionExitTests
{
    private const float SpawnX = 466.198f, SpawnY = 437.207f;
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(3);

    internal static async Task Run()
    {
        await VerifyRequestQualification();
        await VerifyPreparationCancellationAndConfirmation();
        await VerifyClosingAndFinalLocation();
        await VerifyOldLeaseCannotRemoveReplacement();
        await VerifyCleanupDespiteSceneAndRecoveryFaults();
        await VerifyPendingCombatStopsOnDispose(skill: false);
        await VerifyPendingCombatStopsOnDispose(skill: true);
        await VerifyPendingCombatStopsOnDispose(skill: false, prepareFirst: true);
        await VerifyPendingCombatStopsOnDispose(skill: true, prepareFirst: true);
        await VerifyInFlightSceneWrite(menuExit: true, releaseWrite: true);
        await VerifyInFlightSceneWrite(menuExit: true, releaseWrite: true, stopRuntimeDirectly: true);
        await VerifyInFlightSceneWrite(menuExit: false, releaseWrite: false);
        await VerifyInFlightSceneWrite(menuExit: true, releaseWrite: false);
    }

    private static async Task VerifyInFlightSceneWrite(bool menuExit, bool releaseWrite, bool stopRuntimeDirectly = false)
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture, pauseWrites: true);
        await wire.Enter();
        if (menuExit) await wire.CompleteMenuExit();
        var runtime = ReadField<ZoneSceneRuntime>(wire.Session, "scene");
        var lease = ReadField<ScenePlayerLease>(wire.Session, "sceneLease");
        var paused = wire.PausedWrites!;
        paused.Arm();
        Require(fixture.Scene.World.TryCommitPlayerHealth(lease,
                actor => new ScenePersistedHealth<int>(0, actor.CurrentHp - 1, actor.MaxHp), out _),
            "The drain fixture could not publish an own-player health change.");
        await paused.Entered.WaitAsync(OperationTimeout);
        var disposal = stopRuntimeDirectly ? runtime.StopForMenuExitAsync().AsTask() : wire.Session.DisposeAsync().AsTask();
        try
        {
            // Scene retirement now drains short publication admission, not the
            // socket writer. Explicit connection drain owns physical completion.
            var queued = stopRuntimeDirectly ? runtime.RefreshAsync(wire.Connection, wire.Token) : null;
            await disposal.WaitAsync(OperationTimeout);
            if (queued is not null)
                Require(!await queued.WaitAsync(OperationTimeout), "A queued refresh continued after menu stop.");
            if (stopRuntimeDirectly) await wire.Session.DisposeAsync().AsTask().WaitAsync(OperationTimeout);
            Require(!wire.HasPlayer && !paused.Canceled && !wire.Connection.IsClosed,
                "A slow socket held the retiring scene lease or scene cleanup canceled an accepted wire frame.");
            if (releaseWrite)
            {
                var draining = wire.Connection.FlushAsync(wire.Token);
                Require(!draining.IsCompleted && !paused.Canceled && !wire.Connection.IsClosed,
                    "Connection Flush falsely completed its encrypted in-flight prefix.");
                paused.Release();
                await draining.WaitAsync(OperationTimeout);
                Require(!wire.Connection.IsClosed && !wire.HasPlayer,
                    "The completed write closed the detached transport or retained its exiting lease.");
                var packets = await wire.Drain();
                Require(packets.Count == 1 && packets[0].SequenceEqual(ActorStatePackets.CurrentHpDelta(fixture.Actor, -1)),
                    "The drained write or subsequent barrier lost RC4 continuity or duplicated its HP update.");
                Require(!await runtime.RefreshAsync(wire.Connection, wire.Token)
                    && (await wire.Drain()).Count == 0,
                    "The stopped scene resumed publishing after session cleanup.");
            }
            else
            {
                if (menuExit)
                {
                    var draining = wire.Connection.FlushAsync(wire.Token);
                    Require(!draining.IsCompleted && !paused.Canceled && !wire.Connection.IsClosed,
                        "The stalled menu exit bypassed its connection drain grace period.");
                    try
                    {
                        await draining.WaitAsync(OperationTimeout);
                        throw new InvalidOperationException("A stalled encrypted writer falsely drained successfully.");
                    }
                    catch (IOException) { }
                }
                else wire.Connection.Abort(new IOException("Synthetic peer/fault lifecycle abort."));
                await paused.WriteCanceled.WaitAsync(OperationTimeout);
                Require(paused.Canceled && wire.Connection.IsClosed && !wire.HasPlayer,
                    "A stalled/ordinary abort retained a cipher-advanced transport or scene lease.");
            }
        }
        finally { paused.Release(); }
    }

    private static async Task VerifyPreparationCancellationAndConfirmation()
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        Require(await wire.Handle(SessionExitRequests.ConfirmMessage, [0, 0])
            && !wire.Session.SessionExitRequested && (await wire.Drain()).Count == 0,
            "An orphan confirmation closed a scene or created a response.");
        foreach (var body in new byte[][] { [], [0], [0, 0, 0], [2, 0] })
            await ExpectInvalidData(() => wire.Handle(SessionExitRequests.ConfirmMessage, body));
        await ExpectInvalidData(() => wire.Handle(SessionExitRequests.CancelMessage, [0]));
        Require(!await wire.Handle(SessionExitRequests.ConfirmMessage, [1, 0]),
            "Channel confirmation was accepted as a character-menu exit.");
        await wire.PrepareExit();
        Require(fixture.Locations.Get(fixture.Character.AccountId, fixture.Character.Id) is null,
            "Preparing an exit force-saved a checkpoint before confirmation.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(5));
        Require(await wire.Handle(SessionExitRequests.RequestMessage, ExitBody(fixture.Actor))
            && (await wire.Drain()).Count == 0 && wire.HasPlayer,
            "Duplicate preparation restarted the native countdown or removed the lease.");
        Require(await wire.Handle(SessionExitRequests.ConfirmMessage, [0, 0])
            && !wire.Session.SessionExitRequested && wire.HasPlayer
            && (await wire.Drain()).Select(Id).SequenceEqual([SessionExitPackets.CancellationMessage]),
            "An early confirmation did not cancel safely while preserving the lease.");
        await wire.PrepareExit();
        Require(await wire.Handle(SessionExitRequests.CancelMessage, [])
            && (await wire.Drain()).Select(Id).SequenceEqual([SessionExitPackets.CancellationMessage]),
            "Client cancellation did not restore its native state.");
        Require(await wire.Handle(SessionExitRequests.CancelMessage, [])
            && (await wire.Drain()).Count == 0, "Duplicate cancellation produced another transition.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(11));
        Require(await wire.Handle(SessionExitRequests.ConfirmMessage, [0, 0])
            && !wire.Session.SessionExitRequested && wire.HasPlayer,
            "A confirmation after cancellation closed the old preparation.");
        await wire.PrepareExit();
        var position = new ScenePoint(460, 430);
        Require(await wire.Handle(MovementRequests.MoveMessage, MoveBody(position, new(461, 431))),
            "A movement during countdown was blocked.");
        var movePackets = await wire.Drain();
        Require(movePackets.Select(Id).Take(2).SequenceEqual(
                [SessionExitPackets.CancellationMessage, MovementPackets.PositionAcknowledgementMessage])
            && wire.Player.Position == position && !wire.Session.SessionExitRequested,
            "Movement did not cancel before acknowledging and applying its source position.");
        await wire.PrepareExit();
        fixture.Clock.Advance(TimeSpan.FromSeconds(5));
        Require(await wire.Handle(SessionExitRequests.RequestMessage, ExitBody(fixture.Actor))
            && (await wire.Drain()).Count == 0, "Duplicate preparation reset native UI time.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(5));
        Require(await wire.Handle(SessionExitRequests.ConfirmMessage, [0, 0])
            && wire.Session.SessionExitRequested && wire.HasPlayer,
            "A qualified confirmation after duplicate preparation did not request host cleanup.");
        Require(await wire.Handle(SessionExitRequests.ConfirmMessage, [0, 0])
            && await wire.Handle(SessionExitRequests.CancelMessage, [])
            && (await wire.Drain()).Count == 0 && wire.Session.SessionExitRequested,
            "Duplicate confirmation/cancellation reversed or replayed the committed exit.");
        var transition = SessionExitPackets.WorldSelectionTransition(1, 2);
        var reader = new PacketReader(transition[2..]);
        Require(Id(transition) == SessionExitPackets.WorldTransitionMessage && transition.Length == 14
            && reader.U16() == 1 && reader.U32() == 0 && reader.U16() == 2
            && reader.U16() == 0 && reader.U16() == 0,
            "World selection prelude differs from the current twelve-byte native reset branch.");
        reader.End();
    }

    private static async Task VerifyRequestQualification()
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture);
        var valid = ExitBody(fixture.Actor);
        Require(valid.Length == 9 && SessionExitRequests.Parse(valid) == new SessionExitRequest(fixture.Actor, 1, uint.MaxValue),
            "The menu exit fixture differs from the current u32/byte/u32 payload.");
        Require(!await wire.Handle(SessionExitRequests.RequestMessage, valid)
            && !wire.Session.SessionExitRequested && (await wire.Drain()).Count == 0,
            "A menu exit before scene readiness became a successful transition.");
        await wire.Enter();
        foreach (var body in new[]
        {
            ExitBody(fixture.Actor, operation: 2), ExitBody(fixture.Actor, operation: 0),
            ExitBody(fixture.Actor, operation: byte.MaxValue), ExitBody(fixture.Actor, target: 0),
            ExitBody(fixture.Actor, target: fixture.Actor)
        })
        {
            Require(!await wire.Handle(SessionExitRequests.RequestMessage, body)
                && !wire.Session.SessionExitRequested && (await wire.Drain()).Count == 0,
                "A channel/unknown operation or another exit target closed the Zone or fabricated a reply.");
        }
        foreach (var body in new[] { ExitBody(checked(fixture.Actor + 1)), valid[..^1], valid.Concat(new byte[] { 0 }).ToArray() })
        {
            await ExpectInvalidData(() => wire.Handle(SessionExitRequests.RequestMessage, body));
            Require(!wire.Session.SessionExitRequested && wire.HasPlayer && (await wire.Drain()).Count == 0,
                "A non-self or malformed menu request closed the lease or emitted a success.");
        }
        const ulong value = 0x06000C92D000C92E;
        Require(await wire.Handle(HotbarPackets.UpdateMessage, HotbarBody(value))
            && fixture.Hotbars.Get(fixture.Character.AccountId, fixture.Character.Id)[0][0] == value,
            "A rejected transition prevented subsequent qualified Zone business.");
    }

    private static async Task VerifyClosingAndFinalLocation()
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        var finalSource = new ScenePoint(382.25f, 513.5f);
        await wire.Move(finalSource, new(389, 519));
        const ulong saved = 0x06000C92D000C92D;
        Require(await wire.Handle(HotbarPackets.UpdateMessage, HotbarBody(saved)), "The pre-exit hotbar write failed.");
        var recovery = ReadField<Task>(wire.Session, "recoveryTicking");
        await wire.CompleteMenuExit();
        Require(await wire.Handle(SessionExitRequests.RequestMessage, ExitBody(fixture.Actor))
            && (await wire.Drain()).Count == 0, "A duplicate exit was not consumed idempotently before disposal.");
        await recovery.WaitAsync(OperationTimeout);
        await ExpectInvalidData(() => wire.Handle(HotbarPackets.UpdateMessage, HotbarBody(saved + 1)));
        await ExpectInvalidData(() => wire.Handle(MovementRequests.MoveMessage,
            MoveBody(new(100, 200), new(110, 210))));
        Require(fixture.Hotbars.Get(fixture.Character.AccountId, fixture.Character.Id)[0][0] == saved
            && wire.Player.Position == finalSource, "Closing Zone business changed SQLite or the accepted scene position.");
        var mall = new ItemMallStore(fixture.Path, fixture.Inventory, ItemMallCatalog.Empty);
        await ExpectInvalidData(async () =>
        {
            _ = await wire.Session.ClaimMallAsync(mall, fixture.Character.AccountId, 123,
                wire.Connection, wire.Token).WaitAsync(OperationTimeout);
            return true;
        });
        Require((await wire.Drain()).Count == 0,
            "A closing Zone consumed a mall delivery or published an inventory result after role admission was rejected.");
        var first = wire.Session.DisposeAsync().AsTask();
        var second = wire.Session.DisposeAsync().AsTask();
        await Task.WhenAll(first, second).WaitAsync(OperationTimeout);
        Require(!wire.HasPlayer, "Concurrent disposal retained the exiting player lease.");
        var location = fixture.Locations.Get(fixture.Character.AccountId, fixture.Character.Id);
        Require(location is not null && location.Position == finalSource && location.BelongsTo(2, fixture.Scene.World.Key),
            "Explicit exit did not force-save the last accepted source XY in its actual scene.");
        await wire.Session.DisposeAsync().AsTask().WaitAsync(OperationTimeout);
        Require(fixture.Locations.Get(fixture.Character.AccountId, fixture.Character.Id) == location
            && (await wire.Drain()).Count == 0, "Repeated disposal rewrote the checkpoint or restarted background Zone output.");
    }

    private static async Task VerifyOldLeaseCannotRemoveReplacement()
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        await wire.CompleteMenuExit();
        var position = new ScenePoint(401, 502);
        var replacement = fixture.Scene.World.RegisterPlayer(fixture.Actor, fixture.Character.Id, position, 351, 351);
        await wire.Session.DisposeAsync().AsTask().WaitAsync(OperationTimeout);
        Require(fixture.Scene.World.TrySnapshot(replacement, out var observation) && observation.Player.Position == position,
            "An old Zone exit removed the newly registered lease for the same character.");
        Require(fixture.Locations.Get(fixture.Character.AccountId, fixture.Character.Id) is null,
            "An old Zone captured and persisted the replacement lease's position.");
        Require(fixture.Scene.World.UnregisterPlayer(replacement), "The replacement test lease could not be released.");
    }

    private static async Task VerifyCleanupDespiteSceneAndRecoveryFaults()
    {
        var fixture = new Fixture();
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        var lease = ReadField<ScenePlayerLease>(wire.Session, "sceneLease");
        var recovery = ReadField<Task>(wire.Session, "recoveryTicking");
        await wire.CompleteMenuExit();
        await recovery.WaitAsync(OperationTimeout);
        // Replace only a task that has already stopped: no orphaned recovery loop.
        typeof(ZoneSession).GetField("recoveryTicking", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(wire.Session, Task.FromException(new InvalidOperationException("injected exit recovery fault")));
        fixture.Clock.Fault = true;
        wire.AllowInjectedClockDisposalFailure = true;
        try
        {
            try { await wire.Session.DisposeAsync().AsTask().WaitAsync(OperationTimeout); }
            catch (InvalidOperationException error) when (error.Message == Clock.FaultMessage) { }
        }
        finally { fixture.Clock.Fault = false; }
        Require(fixture.Clock.FaultReads > 0 && !fixture.Scene.World.TrySnapshot(lease, out _) && !wire.HasPlayer,
            "A failed recovery task or final location snapshot prevented exact-lease detachment.");

        var world = fixture.Scene.World;
        var detached = world.RegisterPlayer(fixture.Actor, fixture.Character.Id, new(400, 500), 351, 351);
        fixture.Clock.Fault = true;
        try
        {
            try
            {
                world.Snapshot();
                throw new InvalidOperationException("The synthetic scene clock did not fail.");
            }
            catch (InvalidOperationException error) when (error.Message == Clock.FaultMessage) { }
            Require(world.DetachPlayer(detached) && !world.DetachPlayer(detached),
                "Emergency detach advanced the failing world clock or did not detach exactly once.");
        }
        finally { fixture.Clock.Fault = false; }
        Require(!world.TrySnapshot(detached, out _) && !wire.HasPlayer,
            "Emergency detach retained its actor after a world advancement failure.");
        var replacement = world.RegisterPlayer(fixture.Actor, fixture.Character.Id, new(401, 501), 351, 351);
        fixture.Clock.Fault = true;
        try { Require(!world.DetachPlayer(detached), "Emergency detach accepted an old token for a replacement actor."); }
        finally { fixture.Clock.Fault = false; }
        Require(world.TrySnapshot(replacement, out _) && world.DetachPlayer(replacement),
            "An old token removed the replacement lease or left it impossible to detach.");
    }

    private static async Task VerifyPendingCombatStopsOnDispose(bool skill, bool prepareFirst = false)
    {
        var fixture = new Fixture(withTarget: true);
        await using var wire = await Transport.Open(fixture);
        await wire.Enter();
        if (prepareFirst)
        {
            await wire.PrepareExit();
            fixture.Clock.Advance(TimeSpan.FromSeconds(11));
        }
        var world = fixture.Scene.World;
        var lease = ReadField<ScenePlayerLease>(wire.Session, "sceneLease");
        var targetId = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryGetBiologyCombatTarget(lease, targetId, out var target), "The pending exit target did not qualify.");
        var cache = wire.Player.OffensiveCache ?? throw new InvalidDataException("The pending exit source cache is missing.");
        var resourceCalls = 0;
        if (skill)
        {
            var spell = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 10, 0, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 0, 0), "synthetic-exit-spell", "synthetic-exit-formula", [])
            { Presentation = new(0, 0, 1) };
            var profile = new ScenePlayerTargetSkillProfile(spell, new(1, 1, 100, 0, 100, 0, 0), cache,
                [TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(1500)],
                35, 12, 10, "explicit pending exit fixture");
            Require(world.TryBeginPlayerTargetSkill(lease, target!, new(1, 1, 0, 0), profile, () => new(true), out _,
                impactCommit: (_, _) =>
                {
                    resourceCalls++;
                    fixture.Hotbars.Save(fixture.Character.AccountId, fixture.Character.Id, new(0, 0, 123));
                    return new(true);
                }) is null, "The delayed skill could not be armed before menu exit.");
        }
        else
        {
            var keys = new[] { (.4f, "hit_l"), (.4f, "hit_r"), (1f, "end") };
            var timeline = new MotionTimelineDefinition("synthetic-exit", 1020, 3, "synthetic", "synthetic", 1,
                [], keys.Select((key, index) => new MotionTextKeyDefinition(key.Item1, key.Item2,
                    $"synthetic-{index}", index + 1, [])).ToArray(), "synthetic", "synthetic", 1, "synthetic", "synthetic");
            var slices = CandidateOrdinaryAttackTiming.CreateSlices(new(0, 0, 0, 20, 20), timeline,
                TimeSpan.Zero, CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
            var profile = new ScenePlayerOrdinaryAttackProfile(new(1, 190, 4, 100, 0, 0, 0), slices, 20, 10,
                "explicit pending exit fixture", cache);
            var rejected = world.TryBeginPlayerOrdinaryAttack(lease, target!, new(1, 1, 0, 0), profile,
                () => new(true), out _);
            Require(rejected is null, $"The delayed ordinary attack could not be armed before menu exit: {rejected}.");
        }
        Require(world.TryGetPlayerMenuExitState(lease, out var exitState) && exitState.InCombat,
            "The authoritative exit query missed an active player combat plan.");
        Require(await wire.Handle(prepareFirst ? SessionExitRequests.ConfirmMessage : SessionExitRequests.RequestMessage,
                prepareFirst ? [0, 0] : ExitBody(fixture.Actor))
            && !wire.Session.SessionExitRequested && wire.HasPlayer
            && (await wire.Drain()).Select(Id).SequenceEqual([SessionExitPackets.CancellationMessage]),
            "A pending combat plan was allowed to prepare an exit or lost its scene lease.");
        await wire.Session.DisposeAsync().AsTask().WaitAsync(OperationTimeout);
        await wire.Drain();
        fixture.Clock.Advance(TimeSpan.FromSeconds(10));
        Require(world.DispatchPlayerOrdinaryCombat() == 0 && world.DispatchPlayerTargetSkills() == 0
            && world.Snapshot().Actors.Single(actor => actor.ActorId == targetId).CurrentHp == 1000
            && resourceCalls == 0 && fixture.Hotbars.Get(fixture.Character.AccountId, fixture.Character.Id).Count == 0,
            "An exited lease committed a pending hit or its delayed resource transaction.");
        Require((await wire.Drain()).Count == 0, "A stopped Zone view published combat after disposal.");
    }

    private static byte[] ExitBody(uint actor, byte operation = 1, uint target = uint.MaxValue) =>
        new PacketWriter(SessionExitRequests.RequestMessage).U32(actor).Byte(operation).U32(target).Build()[2..];

    private static byte[] HotbarBody(ulong value) => new PacketWriter(HotbarPackets.UpdateMessage)
        .U16(0).U16(0).U32((uint)value).U32((uint)(value >> 32)).Build()[2..];

    private static byte[] MoveBody(ScenePoint source, ScenePoint target) => new PacketWriter(MovementRequests.MoveMessage)
        .U32(BitConverter.SingleToUInt32Bits(source.X)).U32(BitConverter.SingleToUInt32Bits(source.Y))
        .U32(BitConverter.SingleToUInt32Bits(target.X)).U32(BitConverter.SingleToUInt32Bits(target.Y))
        .U16(0).U16(0).U16(0).U32(0).Build()[2..];

    private static T ReadField<T>(object target, string name) =>
        (T)(target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target)
            ?? throw new InvalidDataException($"The exit fixture field {name} is unavailable."));

    private static async Task ExpectInvalidData(Func<Task<bool>> action)
    {
        try { await action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("The invalid/closing Zone request was not rejected.");
    }

    private sealed class Fixture
    {
        internal string Path { get; }
        internal Character Character { get; }
        internal uint Actor => checked((uint)Character.Id);
        internal InventoryStore Inventory { get; }
        internal HotbarStore Hotbars { get; }
        internal CharacterLocationStore Locations { get; }
        internal ZoneSceneDefinition Scene { get; }
        internal Clock Clock { get; } = new();

        internal Fixture(bool withTarget = false)
        {
            var directory = System.IO.Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "zone-session-exit.db");
            var characters = new CharacterStore(Path);
            characters.Initialize();
            var account = characters.GetOrCreateLocalAccount("zone-session-exit");
            Character = characters.Create(account, 0, "退出角色", 4, new byte[32]);
            Inventory = new(Path, _ => null);
            Hotbars = new(Path);
            Locations = new(Path);
            SceneMapData? map = null;
            if (withTarget)
            {
                var fields = Enumerable.Repeat("", 71).ToArray();
                fields[0] = "1"; fields[1] = "M1"; fields[10] = "5";
                fields[13] = "10"; fields[16] = "20"; fields[21] = "0"; fields[22] = "0";
                var combat = new CandidateBiologyCombatDefinition(1, 20, false, 10, false, 0, false,
                    "1", 1, "synthetic-exit-biology", "synthetic", "synthetic-exit-source", "synthetic-exit-resource", fields);
                var definition = new SceneBiologyDefinition(1, "SyntheticExitTarget", null, "1", fields,
                    TemplateMaxHp: 1000, TemplateLevel: 1, TemplateCategory: 1, CandidateCombat: combat);
                Require(SceneBiologyPlayerCombatProfile.TryCreate(definition, out _, out var reason),
                    "The pending-exit fixture lacks a qualified common biology combat baseline: " + reason);
                map = new(2, "SyntheticExitScene", "S002",
                    [SceneTestData.Placement(1, definition, SpawnX + 2, SpawnY)], [], []);
            }
            Scene = ZoneSceneRuntime.CreateSharedScene(map, Clock, combatRandom: new HitRandom());
        }

        internal ZoneSession CreateSession() => new(Character, new(Path), Inventory, [],
            itemUse: new ItemUseStore(Path, Inventory, _ => null), sharedSceneDefinition: Scene,
            locationStore: Locations, hotbarStore: Hotbars);
    }

    private sealed class Clock : TimeProvider
    {
        internal const string FaultMessage = "injected exit scene clock fault";
        private long timestamp;
        private volatile bool fault;
        internal bool Fault { get => fault; set => fault = value; }
        internal int FaultReads { get; private set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp()
        {
            if (!fault) return timestamp;
            FaultReads++;
            throw new InvalidOperationException(FaultMessage);
        }
        internal void Advance(TimeSpan value) => timestamp += value.Ticks;
    }

    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int upperBound) => 0;
    }

    private sealed class Transport(TcpClient client, TcpClient accepted, GameConnection connection, Peer peer,
        ZoneSession session, Fixture fixture, CancellationTokenSource timeout, PausedWriteStream? pausedWrites) : IAsyncDisposable
    {
        internal ZoneSession Session => session;
        internal GameConnection Connection => connection;
        internal CancellationToken Token => timeout.Token;
        internal bool AllowInjectedClockDisposalFailure { get; set; }
        internal PausedWriteStream? PausedWrites => pausedWrites;
        internal bool HasPlayer => fixture.Scene.World.Snapshot().Actors.Any(actor => actor.ActorId == fixture.Actor);
        internal SharedSceneActor Player => fixture.Scene.World.Snapshot().Actors.Single(actor => actor.ActorId == fixture.Actor);

        internal static async Task<Transport> Open(Fixture fixture, bool pauseWrites = false)
        {
            var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            try
            {
                var accept = listener.AcceptTcpClientAsync(timeout.Token);
                var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, timeout.Token);
                var accepted = await accept;
                var paused = pauseWrites ? new PausedWriteStream(accepted.GetStream()) : null;
                var connection = new GameConnection((Stream?)paused ?? accepted.GetStream(), pauseWrites
                    ? new ConnectionOutputOptions(MaximumQueueAgeMilliseconds: 30000,
                        WriteTimeoutMilliseconds: 800, DrainTimeoutMilliseconds: 1000) : null);
                var handshake = connection.HandshakeAsync(timeout.Token);
                var peer = await Peer.OpenAsync(client.GetStream(), timeout.Token);
                await handshake;
                return new(client, accepted, connection, peer, fixture.CreateSession(), fixture, timeout, paused);
            }
            finally { listener.Stop(); }
        }

        internal Task<bool> Handle(ushort message, byte[] body) =>
            session.HandleAsync(message, new PacketReader(body), connection, timeout.Token).WaitAsync(OperationTimeout);

        internal async Task Enter()
        {
            Require(await Handle(43672, []), "The exit fixture did not prepare its scene.");
            Require(Id(await peer.ReadAsync(timeout.Token)) == ZoneInitializationPackets.ScenePreparationMessage,
                "Exit preparation lost its native map reply.");
            foreach (var message in ZoneInitializationPackets.RequestSequence)
            {
                Require(await Handle(message, []), "The exit fixture ignored initialization.");
                Require(Id(await peer.ReadAsync(timeout.Token)) == ZoneInitializationPackets.ResponseMessage(message),
                    "Exit initialization changed the native response order.");
            }
            Require(await Handle(15433, []), "The exit fixture never became ready.");
            await Drain();
        }

        internal async Task Move(ScenePoint source, ScenePoint target)
        {
            Require(await Handle(MovementRequests.MoveMessage, MoveBody(source, target)), "The pre-exit movement was ignored.");
            Require((await Drain()).Count(packet => Id(packet) == MovementPackets.PositionAcknowledgementMessage) == 1,
                "Pre-exit movement did not acknowledge its source XY.");
        }

        internal async Task PrepareExit()
        {
            Require(await Handle(SessionExitRequests.RequestMessage, ExitBody(fixture.Actor))
                && !Session.SessionExitRequested && HasPlayer,
                "Preparation prematurely finalized or removed the player lease.");
            var packets = await Drain();
            Require(packets.Count == 1 && packets[0].SequenceEqual(SessionExitPackets.Countdown()),
                "Preparation did not send the native countdown alone.");
        }

        internal async Task CompleteMenuExit()
        {
            await PrepareExit();
            fixture.Clock.Advance(TimeSpan.FromSeconds(11));
            Require(await Handle(SessionExitRequests.ConfirmMessage, [0, 0])
                && Session.SessionExitRequested && HasPlayer && (await Drain()).Count == 0,
                "Confirmed exit disposed inline or sent a World packet on Zone.");
        }

        internal async Task<IReadOnlyList<byte[]>> Drain()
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

        public async ValueTask DisposeAsync()
        {
            await timeout.CancelAsync();
            try { await session.DisposeAsync().AsTask().WaitAsync(OperationTimeout); }
            catch (InvalidOperationException error) when (AllowInjectedClockDisposalFailure && error.Message == Clock.FaultMessage) { }
            finally
            {
                await connection.DisposeAsync();
                accepted.Dispose(); client.Dispose(); timeout.Dispose();
            }
        }
    }

    // Pause after GameConnection has encrypted the real TCP frame; release it to
    // the real peer so that the test verifies continuity, not only write counts.
    private sealed class PausedWriteStream(Stream inner) : Stream
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource writeCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int armed;
        private int canceled;
        internal Task Entered => entered.Task;
        internal Task WriteCanceled => writeCanceled.Task;
        internal bool Canceled => Volatile.Read(ref canceled) != 0;
        internal void Arm() => Interlocked.Exchange(ref armed, 1);
        internal void Release() => released.TrySetResult();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref armed, 0) != 0)
            {
                entered.TrySetResult();
                try { await released.Task.WaitAsync(cancellationToken); }
                catch (OperationCanceledException)
                { Interlocked.Exchange(ref canceled, 1); writeCanceled.TrySetResult(); throw; }
            }
            await inner.WriteAsync(buffer, cancellationToken);
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);
        public override bool CanRead => inner.CanRead;
        public override bool CanWrite => inner.CanWrite;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
