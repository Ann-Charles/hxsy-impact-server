using System.Reflection;
using System.Text.Json;
using Impact.Service.Contracts;
using Impact.Service.Transport;

internal static partial class FiveServicePublicFoundationTests
{
    private static async Task LostConfirmCleanupReconnectReplay()
    {
        var entered = Signal(); var release = Signal(); var executed = 0;
        var (server, client) = await CreateRpc(new RpcHandler((_, _, _, _) =>
        {
            Interlocked.Increment(ref executed);
            return Task.FromResult(JsonSerializer.SerializeToElement(77));
        }));
        try
        {
            // Hold the real physical Confirm callback, not a fake business
            // receipt. The request/result already reached the actual server;
            // its original root remains in that server's shared ledger.
            HoldClientConfirmWrite(client, entered, release);
            var target = client.TargetIdentity; var oldSession = client.ConnectionGeneration;
            var root = Guid.NewGuid();
            Require(await client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, root, new { id = 1 }).WaitAsync(Bound) == 77,
                "Original request did not execute before losing its actual Confirm output.");
            await entered.Task.WaitAsync(Bound);
            Require(server.RetainedRequests == 1 && executed == 1, "The lost Confirm did not retain its actual original server root.");
            CloseClientSocket(client);
            await Eventually(() => !client.IsConnected);
            var reconnecting = client.ConnectAsync();
            Require(!reconnecting.IsCompleted, "Reconnection skipped an unfinished old physical write callback.");
            // Disposed socket makes the original callback genuinely fail after
            // it unwinds. A joined cleanup failure must be retained while a
            // new session may authenticate the same actual server instance.
            release.TrySetResult();
            await reconnecting.WaitAsync(Bound);
            Require(client.TargetIdentity == target && client.ConnectionGeneration != oldSession
                && client.LastRetiredTransportFailure is not null,
                "Reconnect lost its old cleanup diagnostic or crossed the original instance/session fence.");
            var replay = await client.InvokeAsync<object, int>(ServiceRpcOperation.GameZoneBusiness, root, new { id = 1 }).WaitAsync(Bound);
            Require(replay == 77 && executed == 1, "Cleanup recovery re-executed or lost the original accepted business root.");
            await Eventually(() => server.RetainedRequests == 0);
            Console.WriteLine("RPC reconnect: genuine lost Confirm, pending physical callback join, retained cleanup failure, same-instance reauthentication and original-root deduplication.");
        }
        finally { release.TrySetResult(); await QuietDispose(client); await QuietDispose(server); }
    }

    private static void HoldClientConfirmWrite(ServiceRpcClient client, TaskCompletionSource entered, TaskCompletionSource release)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var peer = typeof(ServiceRpcClient).GetField("peer", flags)!.GetValue(client)!;
        var output = peer.GetType().GetField("output", flags)!.GetValue(peer)!;
        var write = output.GetType().GetField("write", flags)!;
        var original = (Delegate)write.GetValue(output)!;
        var frameType = write.FieldType.GetGenericArguments()[0];
        var controlType = typeof(HeldConfirmationWrite<>).MakeGenericType(frameType);
        var control = Activator.CreateInstance(controlType, original, entered, release)!;
        write.SetValue(output, controlType.GetMethod("Write")!.CreateDelegate(write.FieldType, control));
    }

    private sealed class HeldConfirmationWrite<T>
    {
        private readonly Func<T, CancellationToken, Task> original;
        private readonly TaskCompletionSource entered, release;
        public HeldConfirmationWrite(Delegate original, TaskCompletionSource entered, TaskCompletionSource release)
        { this.original = (Func<T, CancellationToken, Task>)original; this.entered = entered; this.release = release; }
        public async Task Write(T frame, CancellationToken token)
        {
            if (typeof(T).GetProperty("Kind")!.GetValue(frame)?.ToString() == "Confirm")
            { entered.TrySetResult(); await release.Task.ConfigureAwait(false); }
            await original(frame, token).ConfigureAwait(false);
        }
    }
}
