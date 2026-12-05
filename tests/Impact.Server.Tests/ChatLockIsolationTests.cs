using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class ChatLockIsolationTests
{
    internal static async Task Run()
    {
        await PresenceDoesNotWaitForSceneTransaction();
        await SlowPeerAndBoundedDrops();
        await RejectedFrameDoesNotAdvanceCipher();
    }

    private static async Task PresenceDoesNotWaitForSceneTransaction()
    {
        var world = new SharedSceneInstance(new("chat-lock-test"), []);
        var lease = world.RegisterPlayer(1, 1, new(2, 3), 100, 100);
        var gate = typeof(SharedSceneInstance).GetField("gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;
        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = Task.Run(() =>
        {
            lock (gate) { holding.SetResult(); release.Task.GetAwaiter().GetResult(); }
        });
        try
        {
            await holding.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var read = await Task.Run(() => world.TryReadChatPosition(lease, out var point) && point == new ScenePoint(2, 3))
                .WaitAsync(TimeSpan.FromSeconds(5));
            Require(read, "Chat waited for an unrelated scene transaction or lost its position.");
        }
        finally { release.TrySetResult(); await owner; }
        world.MovePlayer(lease, new(4, 5));
        Require(world.TryReadChatPosition(lease, out var moved) && moved == new ScenePoint(4, 5), "Chat position did not follow movement.");
        var replacement = world.RegisterPlayer(1, 1, new(6, 7), 100, 100);
        Require(!world.TryReadChatPosition(lease, out _) && world.TryReadChatPosition(replacement, out _), "Old lease read replacement presence.");
        world.DetachPlayer(replacement);
        Require(!world.TryReadChatPosition(replacement, out _), "Detached lease retained chat presence.");
    }

    private static async Task SlowPeerAndBoundedDrops()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new ChatDeliveryQueue(async (_, token) =>
        {
            entered.TrySetResult(); await waiting.Task.WaitAsync(token); return true;
        }, capacity: 1);
        var fast = new ChatDeliveryQueue((_, _) => { completed.TrySetResult(); return Task.FromResult(true); }, capacity: 1);
        var presence = new ChatPresence(1, Guid.NewGuid(), "chat", 4, new("S002"), new(0, 0), 100);
        var delivery = new ChatDelivery(presence, 5, PlayerChatPackets.Public(5, "chat", "text", false), false);
        try
        {
            Require(slow.TryEnqueue(delivery), "First chat was not admitted.");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Require(slow.TryEnqueue(delivery) && !slow.TryEnqueue(delivery), "Full chat queue blocked or grew beyond its bound.");
            Require(fast.TryEnqueue(delivery), "Another peer was blocked by the slow recipient.");
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            slow.Stop(); fast.Stop();
            await Task.WhenAll(slow.Completion, fast.Completion).WaitAsync(TimeSpan.FromSeconds(5));
        }
        Require(!slow.TryEnqueue(delivery) && slow.Dropped >= 2, "Stopped/full queue did not account for dropped messages.");
    }

    private static async Task RejectedFrameDoesNotAdvanceCipher()
    {
        using var stream = new GameConnectionFailureTests.FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(default);
        Require(!await connection.TrySendAsync(new byte[] { 1, 2, 3, 4 }, () => false, default)
            && stream.PacketWrites.Count == 0 && !connection.IsClosed, "Stale chat advanced or closed transport.");
        await connection.SendAsync(new byte[] { 0x34, 0x12, 0x78, 0x56, 0x34, 0x12 }, default);
        await connection.FlushAsync();
        Require(stream.PacketWrites.Single().SequenceEqual(Convert.FromHexString("0600862B1B53C42F")),
            "Dropping a stale chat consumed RC4 bytes before the next business frame.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
