using System.Buffers.Binary;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

// Actual observer refresh/publication and world identity checks, entirely in
// scene memory. The held connection has no socket, account or database access.
internal static class SceneSelectedTargetPublicationTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    internal static async Task Run()
    {
        await BirthWaitsForCompletePublication();
        await RemovalWaitsForCompletePublication();
        await WaitingCancellationDoesNotReleaseThePublisher();
        await CapturedIdentityCannotRestoreRemovedOrReplacedTarget();
    }

    private static async Task BirthWaitsForCompletePublication()
    {
        var (scene, owner, target) = Create();
        await using var output = new HeldOutput();
        await using var view = new ZoneSceneRuntime(scene, owner);
        await Refresh(view, output);
        Move(scene.World, owner, new(100, 100));
        await Refresh(view, output);
        Require(view.ReadPublishedActorInterest().Count == 0, "The birth precondition did not actually publish removal.");
        Move(scene.World, owner, new(0, 0));
        var send = output.HoldNext(SceneEntityPackets.SpawnMessage, target.ActorId);
        var refreshing = Task.Run(() => view.RefreshAsync(output, CancellationToken.None));
        WorldGateHold? worldGate = null;
        try
        {
            await send.Reached.Task.WaitAsync(Deadline);
            var capturing = view.CapturePublishedActorInterestAsync(CancellationToken.None);
            Require(!capturing.IsCompleted && view.ReadPublishedActorInterest().Count == 0,
                "Selection captured an unsent or incomplete birth publication.");
            worldGate = await WorldGateHold.Enter(scene.World);
            send.Release();
            // Reproduce the exact old race: the view has its new FrozenSet,
            // while UpdatePlayerSelectedTargetInterest is blocked by world.
            await Until(() => view.ReadPublishedActorInterest().Contains(target));
            Require(!refreshing.IsCompleted && !capturing.IsCompleted,
                "Selection escaped between view publication and world interest synchronization.");
            worldGate.Release();
            Require(await refreshing.WaitAsync(Deadline), "The birth refresh did not complete.");
            var captured = await capturing.WaitAsync(Deadline);
            Require(captured.SetEquals([target]), "The completed native birth lost its exact incarnation.");
            scene.World.SetPlayerSummonTarget(owner, target.ActorId, captured);
            Selected(scene.World, owner, target);
        }
        finally
        {
            send.Release();
            if (worldGate is not null) await worldGate.DisposeAsync();
            await refreshing.WaitAsync(Deadline);
        }
    }

    private static async Task RemovalWaitsForCompletePublication()
    {
        var (scene, owner, target) = Create();
        await using var output = new HeldOutput();
        await using var view = new ZoneSceneRuntime(scene, owner);
        await Refresh(view, output);
        var before = await view.CapturePublishedActorInterestAsync(CancellationToken.None);
        scene.World.SetPlayerSummonTarget(owner, target.ActorId, before);
        Selected(scene.World, owner, target);
        Move(scene.World, owner, new(100, 100));
        var send = output.HoldNext(SceneEntityPackets.RemoveMessage, target.ActorId);
        var refreshing = Task.Run(() => view.RefreshAsync(output, CancellationToken.None));
        try
        {
            await send.Reached.Task.WaitAsync(Deadline);
            var capturing = view.CapturePublishedActorInterestAsync(CancellationToken.None);
            Require(!capturing.IsCompleted && view.ReadPublishedActorInterest().Contains(target),
                "Selection did not wait for the actual native removal to finish.");
            send.Release();
            Require(await refreshing.WaitAsync(Deadline), "The removal refresh did not complete.");
            var after = await capturing.WaitAsync(Deadline);
            Require(after.Count == 0 && before.SetEquals([target]),
                "Removal retained its target or mutated an earlier immutable capture.");
            Empty(scene.World, owner);
            scene.World.SetPlayerSummonTarget(owner, target.ActorId, before);
            Empty(scene.World, owner);
            scene.World.SetPlayerSummonTarget(owner, target.ActorId, after);
            Empty(scene.World, owner);
        }
        finally
        {
            send.Release();
            await refreshing.WaitAsync(Deadline);
        }
    }

    private static async Task WaitingCancellationDoesNotReleaseThePublisher()
    {
        var (scene, owner, target) = Create();
        await using var output = new HeldOutput();
        await using var view = new ZoneSceneRuntime(scene, owner);
        var send = output.HoldNext(SceneEntityPackets.SpawnMessage, target.ActorId);
        var refreshing = Task.Run(() => view.RefreshAsync(output, CancellationToken.None));
        try
        {
            await send.Reached.Task.WaitAsync(Deadline);
            using var cancellation = new CancellationTokenSource();
            var canceled = view.CapturePublishedActorInterestAsync(cancellation.Token);
            Require(!canceled.IsCompleted, "The cancellation case did not wait behind a real birth refresh.");
            cancellation.Cancel();
            try
            {
                await canceled.WaitAsync(Deadline);
                throw new InvalidDataException("A canceled interest capture returned successfully.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            Require(canceled.IsCanceled, "Waiting cancellation was replaced by a different failure.");
            var next = view.CapturePublishedActorInterestAsync(CancellationToken.None);
            Require(!next.IsCompleted && !refreshing.IsCompleted && view.ReadPublishedActorInterest().Count == 0,
                "Canceling a waiter released a publisher's update gate or admitted an incomplete birth.");
            send.Release();
            Require(await refreshing.WaitAsync(Deadline), "Cancellation damaged the owning observer refresh.");
            var captured = await next.WaitAsync(Deadline);
            scene.World.SetPlayerSummonTarget(owner, target.ActorId, captured);
            Selected(scene.World, owner, target);
        }
        finally
        {
            send.Release();
            await refreshing.WaitAsync(Deadline);
        }
    }

    private static async Task CapturedIdentityCannotRestoreRemovedOrReplacedTarget()
    {
        var (scene, owner, original) = Create();
        await using var output = new HeldOutput();
        await using var view = new ZoneSceneRuntime(scene, owner);
        await Refresh(view, output);
        var captured = await view.CapturePublishedActorInterestAsync(CancellationToken.None);
        scene.World.SetPlayerSummonTarget(owner, original.ActorId, captured);
        Selected(scene.World, owner, original);
        Move(scene.World, owner, new(100, 100));
        await Refresh(view, output);
        scene.World.SetPlayerSummonTarget(owner, original.ActorId, captured);
        Empty(scene.World, owner);

        var (replacementScene, _, replacement) = Create();
        Require(original.ActorId == replacement.ActorId && original.Incarnation != replacement.Incarnation,
            "Replacement did not contain two actual incarnations of one actor ID.");
        // Public allocators do not reuse IDs. Substitute only this isolated
        // live entry, after a real observer removal, for the defensive case.
        Entries(scene.World)[original.ActorId] = Entries(replacementScene.World)[replacement.ActorId];
        Move(scene.World, owner, new(0, 0));
        await Refresh(view, output);
        var current = await view.CapturePublishedActorInterestAsync(CancellationToken.None);
        Require(captured.SetEquals([original]) && current.SetEquals([replacement]),
            "Real re-entry did not publish the new identity independently of the old capture.");
        scene.World.SetPlayerSummonTarget(owner, replacement.ActorId, captured);
        Empty(scene.World, owner);
        scene.World.SetPlayerSummonTarget(owner, replacement.ActorId, current);
        Selected(scene.World, owner, replacement);
        await view.DisposeAsync();
        Require((await view.CapturePublishedActorInterestAsync(CancellationToken.None)).Count == 0,
            "Disposal retained a published interest capture.");
        scene.World.SetPlayerSummonTarget(owner, replacement.ActorId, current);
        Empty(scene.World, owner);
    }

    private static (ZoneSceneDefinition Scene, ScenePlayerLease Owner, CombatEffectEntity Target) Create()
    {
        // Re-entry fade timing is independent of publication ordering. Its
        // supported zero-delay policy keeps this controlled clock at zero.
        var policy = new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, ReentryDelayMilliseconds: 0);
        var world = new SharedSceneInstance(new("selection-publication"),
            [new(1, 1, new(1, 0), IsOffensiveTarget: true, InitialMaxHp: 100)],
            timeProvider: new Clock(), policy: policy);
        world.UseScheduledSnapshots();
        var owner = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var scene = new ZoneSceneDefinition(world, policy,
            new Dictionary<uint, ZoneScenePresentation> { [1] = new(1, new(5, 0x80000003)) }, 0, 0, []);
        var actor = world.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology);
        Require(world.TryGetBiologyCombatTarget(owner, actor.ActorId, out var target), "Missing real scene target identity.");
        return (scene, owner, new(actor.ActorId, target!.Incarnation));
    }

    private static async Task Refresh(ZoneSceneRuntime view, IGameConnection output)
        => Require(await view.RefreshAsync(output, CancellationToken.None).WaitAsync(Deadline), "Observer refresh failed.");

    private static void Move(SharedSceneInstance world, ScenePlayerLease owner, ScenePoint position)
        => Require(world.MovePlayer(owner, position), "The actual observer movement was refused.");

    private static async Task Until(Func<bool> ready)
    {
        var started = Stopwatch.StartNew();
        while (!ready())
        {
            if (started.Elapsed >= Deadline) throw new TimeoutException("The controlled view publication did not reach its world-gate boundary.");
            await Task.Delay(1);
        }
    }

    private static IDictionary Entries(SharedSceneInstance world) => (IDictionary)typeof(SharedSceneInstance)
        .GetField("actors", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    private static void Selected(SharedSceneInstance world, ScenePlayerLease owner, CombatEffectEntity expected)
        => Require(world.TryReadPlayerSelectedTarget(owner, out var selected) && selected.Target == expected,
            "Complete publication did not establish the exact selected identity.");

    private static void Empty(SharedSceneInstance world, ScenePlayerLease owner)
        => Require(!world.TryReadPlayerSelectedTarget(owner, out _) && world.ReadMapSelectedTarget(owner) == 0,
            "A removed or replaced identity restored a world selection.");

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidDataException(message); }

    private sealed class Clock : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 20, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class WorldGateHold : IAsyncDisposable
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim release = new();
        private Task holding = Task.CompletedTask;

        internal static async Task<WorldGateHold> Enter(SharedSceneInstance world)
        {
            var gate = typeof(SharedSceneInstance).GetField("gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
            var result = new WorldGateHold();
            // Monitor is entered/released on one worker; never held over await.
            result.holding = Task.Run(() =>
            {
                lock (gate)
                {
                    result.entered.TrySetResult();
                    if (!result.release.Wait(Deadline)) throw new TimeoutException("The controlled world gate was not released.");
                }
            });
            try { await result.entered.Task.WaitAsync(Deadline); return result; }
            catch { result.Release(); await result.holding.WaitAsync(Deadline); throw; }
        }

        internal void Release() => release.Set();
        public async ValueTask DisposeAsync()
        {
            Release();
            await holding.WaitAsync(Deadline);
            release.Dispose();
        }
    }

    private sealed class SendHold(ushort message, uint actorId)
    {
        internal TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Matches(ReadOnlyMemory<byte> payload) => payload.Length >= 6
            && BinaryPrimitives.ReadUInt16LittleEndian(payload.Span) == message
            && BinaryPrimitives.ReadUInt32LittleEndian(payload.Span[2..]) == actorId;
        internal void Release() => Released.TrySetResult();
        internal async Task Wait(CancellationToken cancellationToken)
        { Reached.TrySetResult(); await Released.Task.WaitAsync(cancellationToken); }
    }

    private sealed class HeldOutput : IGameConnection
    {
        private SendHold? next;
        internal ConcurrentQueue<byte[]> Frames { get; } = new();
        internal SendHold HoldNext(ushort message, uint actorId)
        {
            var hold = new SendHold(message, actorId);
            Require(Interlocked.CompareExchange(ref next, hold, null) is null, "Another native send hold was still armed.");
            return hold;
        }

        public bool IsClosed { get; private set; }
        public Guid Generation { get; } = Guid.NewGuid();
        public ConnectionOutputSnapshot? OutputSnapshot => null;
        public ConnectionInputSnapshot? InputSnapshot => null;
        public Task HandshakeAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void EnableReceiveQueue(ConnectionInputOptions? inputOptions = null) { }
        public Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public async Task SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Frames.Enqueue(payload.ToArray());
            var hold = Volatile.Read(ref next);
            if (hold is not null && hold.Matches(payload) && Interlocked.CompareExchange(ref next, null, hold) == hold)
                await hold.Wait(cancellationToken);
        }
        public async Task SendBatchAsync(IReadOnlyList<byte[]> frames, CancellationToken cancellationToken)
        { foreach (var frame in frames) await SendAsync(frame, cancellationToken); }
        public Task FlushAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public async Task<bool> TrySendAsync(ReadOnlyMemory<byte> payload, Func<bool> eligible, CancellationToken cancellationToken)
        { if (!eligible()) return false; await SendAsync(payload, cancellationToken); return true; }
        public void Abort(Exception? reason = null) => IsClosed = true;
        public ValueTask DisposeAsync() { IsClosed = true; return ValueTask.CompletedTask; }
    }
}
