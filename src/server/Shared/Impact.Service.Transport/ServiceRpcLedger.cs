using Impact.Service.Contracts;

namespace Impact.Service.Transport;

// Unconfirmed transport results survive session reconnects in this process.
// This is not a business receipt: handlers still enforce their stable natural
// source/sequence and committed roots after a consumed transport result retires.
internal sealed class ServiceRpcLedger(int maximumRequests, long maximumBytes)
{
    private sealed record Entry(ServiceRpcOperation Operation, string Hash, long Bytes, long StartedTick, TaskCompletionSource<RpcResponse> Result)
    {
        internal long QueuedTimestamp { get; } = ServicePerformanceDiagnostics.Timestamp();
    }
    private readonly object gate = new();
    private readonly Dictionary<(ServiceInstanceIdentity, Guid), Entry> pending = new();
    private readonly Dictionary<(ServiceInstanceIdentity, Guid), (ServiceRpcOperation Operation, string Hash)> confirmed = new();
    private readonly Queue<(ServiceInstanceIdentity, Guid)> confirmedOrder = new();
    private long bytes;
    private bool accepting = true;
    private bool sealedAdmission;
    public int Pending { get { lock (gate) return pending.Values.Count(value => !value.Result.Task.IsCompleted); } }
    public long RetainedBytes { get { lock (gate) return bytes; } }
    public long OldestAgeMilliseconds { get { lock (gate) return pending.Count == 0 ? 0 : Math.Max(0, Environment.TickCount64 - pending.Values.Min(value => value.StartedTick)); } }
    public int RetainedRequests { get { lock (gate) return pending.Count; } }
    public bool AdmitsNewWork { get { lock (gate) return accepting && !sealedAdmission
        && pending.Count < maximumRequests - Math.Min(32, maximumRequests / 4)
        && bytes < maximumBytes - Math.Min(4L * 1024 * 1024, maximumBytes / 4); } }
    public void CloseAdmission() { lock (gate) accepting = false; }
    public void Seal() { lock (gate) { accepting = false; sealedAdmission = true; } }
    public Task[] CaptureWork() { lock (gate) return pending.Values.Select(value => (Task)value.Result.Task).ToArray(); }
    public Task<RpcResponse> Accept(ServiceInstanceIdentity source, RpcCall call, long retainedBytes, Func<Task<RpcResponse>> execute)
    {
        var identity = (source, call.RequestId); Entry entry;
        lock (gate)
        {
            if (pending.TryGetValue(identity, out entry!))
            {
                ServiceRpcWire.Require(entry.Hash == call.CallHash, "Service RPC replay changed its original content.");
                return entry.Result.Task;
            }
            if (confirmed.TryGetValue(identity, out var hash))
            {
                ServiceRpcWire.Require(hash.Hash == call.CallHash && hash.Operation == call.Operation, "Consumed service RPC identity changed content.");
                return Task.FromResult(new RpcResponse(call.RequestId, call.CallHash, ServiceRpcWire.Null, true,
                    "Transport result was already consumed; resolve the original business source instead of executing it again."));
            }
            var completionOperation = IsCompletionOperation(call);
            var reservedRequests = Math.Min(32, maximumRequests / 4);
            var reservedBytes = Math.Min(4L * 1024 * 1024, maximumBytes / 4);
            var control = UsesControlReserve(call, retainedBytes);
            var requestLimit = control ? maximumRequests : maximumRequests - reservedRequests;
            var byteLimit = control ? maximumBytes : maximumBytes - reservedBytes;
            if (sealedAdmission || (!accepting && !completionOperation) || pending.Count >= requestLimit || retainedBytes > byteLimit - bytes)
                return Task.FromResult(new RpcResponse(call.RequestId, call.CallHash, ServiceRpcWire.Null, false,
                    "Service RPC admission is closed or its bounded retained budget is full."));
            entry = new(call.Operation, call.CallHash, retainedBytes, Environment.TickCount64, new(TaskCreationOptions.RunContinuationsAsynchronously));
            pending.Add(identity, entry); bytes += retainedBytes;
        }
        // Admission bounds the number of these owned jobs. A synchronous legacy
        // handler cannot stall this physical connection's sole frame reader.
        _ = Task.Run(() => ExecuteAsync(entry, call, execute));
        return entry.Result.Task;
    }
    internal static bool IsCompletionOperation(RpcCall call)
    {
        var completion = call.Operation is ServiceRpcOperation.CompatibilityClose or ServiceRpcOperation.GatewayOutput
            or ServiceRpcOperation.GatewayFlush or ServiceRpcOperation.GatewayAbort or ServiceRpcOperation.BusinessHealth
            or ServiceRpcOperation.LoginConnectionClosed or ServiceRpcOperation.LoginConsumeWorld or ServiceRpcOperation.CompatibilityResolveInput
            or ServiceRpcOperation.GameZoneEntryResolve or ServiceRpcOperation.MapRouteResolveInput or ServiceRpcOperation.MapRouteClose
            or ServiceRpcOperation.MapRouteOutput or ServiceRpcOperation.MapRouteFlush or ServiceRpcOperation.MapRouteAbort
            or ServiceRpcOperation.CommonPrepare or ServiceRpcOperation.CommonDecision or ServiceRpcOperation.CommonFinalize or ServiceRpcOperation.CommonConfirmCompletion
            or ServiceRpcOperation.CommonResolve or ServiceRpcOperation.CommonCapture or ServiceRpcOperation.CommonRetire
            or ServiceRpcOperation.CommonResolveRetirement or ServiceRpcOperation.CommonConfirmSavedPrefix or ServiceRpcOperation.CommonConfirmFence
            or ServiceRpcOperation.MapRetirementCapture or ServiceRpcOperation.MapRetirementConfirm or ServiceRpcOperation.CommonRelease
            or ServiceRpcOperation.CommonRejectedOwnerRelease
            or ServiceRpcOperation.GameNaturalEvent or ServiceRpcOperation.GameAssetCost
            or ServiceRpcOperation.GameZoneBusiness or ServiceRpcOperation.GameZoneBusinessResolve or ServiceRpcOperation.MapBusinessPublication
            or ServiceRpcOperation.MapBusinessPresence or ServiceRpcOperation.MapGameLocalCompletion;
        if (call.Operation == ServiceRpcOperation.ArchiveAccountOperation && call.Arguments.TryGetProperty("mode", out var mode))
            completion = mode.ValueKind == System.Text.Json.JsonValueKind.String && mode.GetString() is "Resolve" or "Confirm";
        return completion;
    }
    internal static bool UsesControlReserve(RpcCall call, long bytes)
        => IsPositiveCompletionPreparation(call)
            || call.Operation is not (ServiceRpcOperation.GatewayOutput or ServiceRpcOperation.MapRouteOutput
            or ServiceRpcOperation.GameNaturalEvent or ServiceRpcOperation.GameAssetCost or ServiceRpcOperation.CommonPrepare
            or ServiceRpcOperation.GameZoneBusiness or ServiceRpcOperation.MapBusinessPublication)
            && IsCompletionOperation(call) && bytes <= 3L * 65536 + 4096;
    private static bool IsPositiveCompletionPreparation(RpcCall call)
    {
        if (call.Operation != ServiceRpcOperation.CommonPrepare
            || !call.Arguments.TryGetProperty("plan", out var plan)
            || !plan.TryGetProperty("capacityClass", out var capacity)) return false;
        // This only selects transport reserve; authenticated participants still
        // require the real retired actor/owner capture before execution.
        return capacity.ValueKind == System.Text.Json.JsonValueKind.String && capacity.GetString() == "Completion";
    }
    public async Task<ServiceRpcRequestObservation> WaitForRequestAsync(ServiceInstanceIdentity source, Guid requestId,
        ServiceRpcOperation expectedOperation, CancellationToken cancellationToken)
    {
        Entry? entry;
        lock (gate)
        {
            if (!pending.TryGetValue((source, requestId), out entry))
            {
                if (confirmed.TryGetValue((source, requestId), out var consumed))
                {
                    ServiceRpcWire.Require(consumed.Operation == expectedOperation, "Admission observation targeted a different operation.");
                    return new(requestId, expectedOperation, ServiceRpcRequestState.Consumed, consumed.Hash);
                }
                return new(requestId, expectedOperation, ServiceRpcRequestState.NotRetained, null);
            }
            ServiceRpcWire.Require(entry.Operation == expectedOperation, "Admission observation cannot substitute a different operation.");
        }
        await entry.Result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new(requestId, expectedOperation, ServiceRpcRequestState.Completed, entry.Hash);
    }
    private static async Task ExecuteAsync(Entry entry, RpcCall call, Func<Task<RpcResponse>> execute)
    {
        var queueMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(entry.QueuedTimestamp);
        var started = ServicePerformanceDiagnostics.Timestamp();
        double synchronousMs = 0;
        try
        {
            var executing = execute();
            synchronousMs = ServicePerformanceDiagnostics.ElapsedMilliseconds(started);
            entry.Result.TrySetResult(await executing.ConfigureAwait(false));
        }
        catch (Exception error)
        {
            // Preserve the exact unresolved result. Log only safe routing/type
            // and stack metadata, never handler messages, arguments or config.
            var cause = error.GetBaseException();
            Console.Error.WriteLine($"Service RPC retained: operation={call.Operation}; root={call.RequestId:N}; type={cause.GetType().FullName}.{Environment.NewLine}{cause.StackTrace}");
            entry.Result.TrySetResult(new(call.RequestId, call.CallHash, ServiceRpcWire.Null, true,
                "Accepted service RPC work remains unresolved; retain its original request and business identity."));
        }
        finally
        {
            if (ServicePerformanceDiagnostics.Enabled)
                ServicePerformanceDiagnostics.Record("rpc-ledger", call.Operation.ToString(), call.RequestId, entry.Bytes,
                    [("queueMs", queueMs), ("synchronousMs", synchronousMs), ("handlerMs", ServicePerformanceDiagnostics.ElapsedMilliseconds(started))]);
        }
    }
    public void Confirm(ServiceInstanceIdentity source, RpcConfirm confirmation)
    {
        lock (gate)
        {
            var identity = (source, confirmation.RequestId);
            if (!pending.TryGetValue(identity, out var entry)) return;
            ServiceRpcWire.Require(entry.Hash == confirmation.CallHash && entry.Result.Task.IsCompleted,
                "A service RPC result cannot be confirmed under a different hash or before completion.");
            pending.Remove(identity); bytes -= entry.Bytes;
            while (confirmedOrder.Count >= Math.Max(1024, maximumRequests * 16)) confirmed.Remove(confirmedOrder.Dequeue());
            confirmed[identity] = (entry.Operation, confirmation.CallHash); confirmedOrder.Enqueue(identity);
        }
    }
}
