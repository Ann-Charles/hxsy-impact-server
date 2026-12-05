using System.Text.Json;
using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;

namespace Impact.PersistenceHost;

// The transport supplies immutable values. Fixed workers, bounded retained
// requests and per-character FIFO keep PG work out of the socket read loop.
internal sealed class ArchivePersistenceDispatcher : IArchiveRequestDispatcher, IAsyncDisposable
{
    internal sealed record ServiceAccountExecution(ArchiveServiceAccountCall Call,
        ServiceInstanceIdentity Source,ServiceInstanceIdentity Target);
    private sealed record Admission(long QueueKey, bool Foreground, PostgresWorkClass Lane,
        ArchiveRequestIdentity? Identity = null, string? Hash = null, string? StableKey = null,
        bool Business = false, string? RecoveryKey = null, long ObservationSequence = 0,
        ColdRecoveryRoot? ColdRoot = null, ServiceAccountExecution? ServiceAccount = null,
        string? ScopeKey = null, bool PureRead = false, bool LeaseRefresh = false);
    private sealed record Pending(ArchiveRequestIdentity Identity, string Hash);
    private sealed record ColdRecoveryRoot(ArchivePersistenceCallKind Kind, Guid ProducerGameInstanceId,
        Guid CorrelationId, long CharacterId, string PayloadHash, object FixedRequest);
    private sealed class RecoveryObservation
    {
        internal int Outstanding;
        internal long LatestSequence;
        internal ColdRecoveryRoot? ColdRoot;
        internal string? ScopeKey;
    }
    private readonly object gate = new();
    private readonly ArchiveFixedAssetExecutor fixedAssets;
    private readonly CharacterPersistenceWorkPool workers;
    private readonly Func<ArchiveEnvelope, CancellationToken, Task<ArchiveEnvelope>>? business;
    private readonly Func<ArchiveEnvelope,ServiceAccountExecution,Task<ArchiveEnvelope>>? serviceAccounts;
    private readonly Dictionary<string, Pending> pending = new(StringComparer.Ordinal);
    private readonly int maximumRequests;
    private readonly long maximumBytes;
    private readonly int maximumDataRequests;
    private readonly long maximumDataBytes;
    private int admitted;
    private int admittedData;
    private int completing;
    private long retainedBytes;
    private long retainedDataBytes;
    private bool draining;
    private bool closed;
    private Task? finalDrain;
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly HashSet<string> unresolved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RecoveryObservation> observations = new(StringComparer.Ordinal);
    private long observationSequence;
    private int unresolvedCold;
    private readonly TaskCompletionSource completedReplies = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ArchiveServiceState installedState;
    public ArchiveServiceState State
    {
        get
        {
            lock (gate)
                return installedState with
                {
                    AdmitsNewWork = !draining && !closed && unresolved.Count < maximumRequests,
                    ReadinessReason = draining || closed
                        ? "Archive PG executor remains installed; new data admission is closed for drain/recovery."
                        : unresolvedCold != 0 ? "Archive is degraded for the exact side-effecting cold RPC targets; unrelated roles remain admissible."
                        : installedState.ReadinessReason
                };
        }
    }

    internal ArchiveExecutionSnapshot Snapshot()
    {
        // Do not hold the dispatcher gate while entering the work-pool gate.
        var work = workers.Snapshot();
        lock (gate)
            return new(completing, retainedBytes, maximumRequests, maximumBytes,
                work.OldestQueuedMilliseconds, unresolved.Count, unresolvedCold, draining, closed);
    }

    internal ArchivePersistenceDispatcher(BusinessDatabaseTarget target,
        Func<ArchiveEnvelope, CancellationToken, Task<ArchiveEnvelope>>? business = null,
        int backgroundWorkers = 4, int foregroundWorkers = 2, int maximumRequests = 256,
        long maximumBytes = 128L * 1024 * 1024, string? catalogSha256 = null,
        string? resourceIndexSha256 = null, string? policyVersion = null,
        Func<ArchiveEnvelope,ServiceAccountExecution,Task<ArchiveEnvelope>>? serviceAccounts = null)
    {
        if (maximumRequests < 1 || maximumBytes < 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maximumRequests));
        if (!target.IsPostgres || target.RuntimePublicationEnabled)
            throw new InvalidDataException("Archive requires the shared PG persistence-only execution target, without a Game projection.");
        ArchivePersistenceSchema.RequireReady(target);
        fixedAssets = new(target); this.business = business;
        this.serviceAccounts=serviceAccounts;
        this.maximumRequests = maximumRequests; this.maximumBytes = maximumBytes;
        maximumDataRequests = Math.Max(1, maximumRequests - Math.Min(32, Math.Max(1, maximumRequests / 8)));
        maximumDataBytes = maximumBytes - Math.Min(4L * 1024 * 1024, maximumBytes / 8);
        workers = new(maximumRequests, backgroundWorkers, foregroundWorkers, timeoutMilliseconds: 10000,
            attemptTimeoutMilliseconds: 10000, shutdownTimeoutMilliseconds: 30000);
        var capabilities = new List<ArchiveCapability> { ArchiveCapability.Handshake, ArchiveCapability.Health,
            ArchiveCapability.TypedBatchContracts, ArchiveCapability.SaveBatch, ArchiveCapability.ResolveReceipt,
            ArchiveCapability.OwnerLifecycle, ArchiveCapability.ColdReads, ArchiveCapability.ConfirmReceipts,
            ArchiveCapability.ChunkedPayloads };
        if (business is not null) capabilities.Add(ArchiveCapability.TypedOperations);
        installedState = new(true, "Archive PG fixed snapshots, owner lifecycle and receipt resolution are installed.",
            capabilities.ToArray(), BusinessDatabase.SchemaVersion, catalogSha256, resourceIndexSha256, policyVersion);
    }

    public bool TryDispatch(ArchiveEnvelope request, Func<ArchiveEnvelope, ValueTask> completion, out ArchiveFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(request); ArgumentNullException.ThrowIfNull(completion);
        Admission admission;
        try { admission = Describe(request); }
        catch (ArchiveProtocolException error) { failure = new(error.Code, error.Message); return false; }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or ArgumentException)
        { failure = new(ArchiveFailureCode.InvalidRequest, "Archive request has invalid bounded scheduling identity."); return false; }
        return TryDispatchCore(request,admission,IsControl(request),IsRecoveryControl(request),completion,out failure);
    }

    internal bool TryDispatchServiceAccount(ArchiveServiceAccountCall call,ServiceInstanceIdentity source,
        ServiceInstanceIdentity target,Func<ArchiveEnvelope,ValueTask> completion,out ArchiveFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(completion);
        if(serviceAccounts is null) {failure=new(ArchiveFailureCode.NotReady,"Login account execution is not installed.");return false;}
        call.Validate(call.Mode==ArchiveBusinessCallMode.Execute);
        source.RequireKind(ServiceKind.Login);target.RequireKind(ServiceKind.Archive);
        if(call.OriginalProducer.DeploymentId!=source.DeploymentId)
        {failure=new(ArchiveFailureCode.Unauthorized,"Login recovery changed its authenticated deployment.");return false;}
        var scope="login-account/"+call.ScopeHash;
        var key=BitConverter.ToInt64(Convert.FromHexString(call.ScopeHash))|long.MinValue;
        var recovery="service-business/"+call.OriginalProducer.DeploymentId.ToString("N")+"/"
            +call.OriginalProducer.InstanceId.ToString("N")+"/"+call.OperationId.ToString("N")+"/"+call.CanonicalPayloadHash;
        var request=ArchiveEnvelope.Create(ArchiveMessageKind.TypedOperation,call.OperationId,
            call.OriginalProducer.InstanceId,source.InstanceId,call,target.InstanceId,source.InstanceId);
        request=request with {RetainedPayloadBytes=ArchiveJson.Canonicalize(request.Payload).Length};
        var admission=new Admission(key,true,PostgresWorkClass.Foreground,Business:true,
            RecoveryKey:recovery,ServiceAccount:new(call,source,target),ScopeKey:scope);
        var control=call.Mode!=ArchiveBusinessCallMode.Execute;
        return TryDispatchCore(request,admission,control,control,completion,out failure);
    }

    private bool TryDispatchCore(ArchiveEnvelope request,Admission admission,bool control,bool recoveryControl,
        Func<ArchiveEnvelope,ValueTask> completion,out ArchiveFailure? failure)
    {
        // Until a caller supplies a trustworthy decoded-byte count, choose a
        // conservative value. The actual semantic JSON is decoded by workers.
        var bytes = RetainedBytes(request);
        Task<ArchiveEnvelope>? work = null;
        ArchiveEnvelope? immediate = null;
        lock (gate)
        {
            if (closed) { failure = new(ArchiveFailureCode.Busy, "Archive is draining."); return false; }
            if (draining && !recoveryControl)
            { failure = new(ArchiveFailureCode.Busy, "Archive admits only retained receipt/owner recovery while draining."); return false; }
            if (!recoveryControl && observations.Any(entry => entry.Value.ColdRoot?.CharacterId == admission.QueueKey && unresolved.Contains(entry.Key)))
            { failure = new(ArchiveFailureCode.NotReady, "This character retains an unresolved side-effecting cold RPC; no new request can replace it."); return false; }
            if(!recoveryControl && admission.ScopeKey is { } scope && observations.Any(entry=>
                entry.Value.ScopeKey==scope && entry.Key!=admission.RecoveryKey && unresolved.Contains(entry.Key)))
            {failure=new(ArchiveFailureCode.NotReady,"This account retains an unresolved original root; unrelated accounts remain admissible.");return false;}
            if (unresolved.Count >= maximumRequests && (admission.RecoveryKey is null || !unresolved.Contains(admission.RecoveryKey)))
            { failure = new(ArchiveFailureCode.Busy, "Archive unresolved-root observation budget requires existing recovery first."); return false; }
            if (admission.StableKey is { } key && pending.TryGetValue(key, out var current))
            {
                if (current.Identity != admission.Identity || current.Hash != admission.Hash)
                { failure = new(ArchiveFailureCode.Conflict, "An in-flight stable batch changed identity or semantic hash."); return false; }
                immediate = Response(request, ArchiveMessageKind.Receipt,
                    new ArchiveReceipt(current.Identity, current.Hash, ArchiveReceiptStatus.Processing));
                completing++;
            }
            else
            {
                if (admitted >= maximumRequests || bytes > maximumBytes - retainedBytes)
                { failure = new(ArchiveFailureCode.Busy, "Archive retained execution capacity is busy."); return false; }
                if (!control && (admittedData >= maximumDataRequests || bytes > maximumDataBytes - retainedDataBytes))
                { failure = new(ArchiveFailureCode.Busy, "Archive data capacity is busy; receipt/owner control capacity remains reserved."); return false; }
                admitted++; retainedBytes += bytes;
                if (!control) { admittedData++; retainedDataBytes += bytes; }
                admission = admission with { ObservationSequence = checked(++observationSequence) };
                if (admission.RecoveryKey is { } observedKey)
                {
                    if (!observations.TryGetValue(observedKey, out var observed))
                        observations.Add(observedKey, observed = new());
                    observed.Outstanding++;
                    observed.ColdRoot ??= admission.ColdRoot;
                    observed.ScopeKey ??= admission.ScopeKey;
                }
                if (request.Kind == ArchiveMessageKind.SubmitBatch && admission.StableKey is { } stable)
                    pending.Add(stable, new(admission.Identity!, admission.Hash!));
                try
                {
                    work = workers.Queue(admission.QueueKey, admission.Foreground, () => Execute(request, admission),
                        operation: "archive/" + request.Kind, workClass: admission.Lane,
                        retryable: CharacterPersistenceWorkPool.IsBusy);
                }
                catch (CharacterAssetUnavailableException)
                {
                    admitted--; retainedBytes -= bytes;
                    if (!control) { admittedData--; retainedDataBytes -= bytes; }
                    RetireObservation(admission);
                    if (request.Kind == ArchiveMessageKind.SubmitBatch && admission.StableKey is { } failedStable) pending.Remove(failedStable);
                    failure = new(ArchiveFailureCode.Busy, "Archive character FIFO is full or draining."); return false;
                }
                completing++;
            }
        }
        failure = null;
        if (immediate is not null) _ = CompleteDelivery(completion, immediate);
        else _ = Complete(work!, request, admission, bytes, control, completion);
        return true;
    }

    private ArchiveEnvelope Execute(ArchiveEnvelope request, Admission admission)
    {
        using var atomicAttempt = CharacterPersistenceWorkPool.EnterAttempt(CharacterPersistenceWorkPool.CurrentAttempt is { } attempt
            ? attempt with { AtomicDatabaseUnit = true } : null);
        try
        {
            if(admission.ServiceAccount is { } service && serviceAccounts is not null)
            {
                using(CharacterPersistenceWorkPool.EnterAttempt(CharacterPersistenceWorkPool.CurrentAttempt is { } accountAttempt
                    ? accountAttempt with { EnforceCharacterAffinity = false } : null))
                    return serviceAccounts(request,service).GetAwaiter().GetResult();
            }
            switch (request.Kind)
            {
                case ArchiveMessageKind.SubmitBatch:
                    return Response(request, ArchiveMessageKind.Receipt,
                        fixedAssets.Save(request.GameInstanceId, ArchiveJson.Deserialize<ArchiveSubmitBatch>(request.Payload)));
                case ArchiveMessageKind.ResolveReceipt:
                    return Response(request, ArchiveMessageKind.Receipt,
                        fixedAssets.Resolve(ArchiveJson.Deserialize<ArchiveResolveReceipt>(request.Payload)));
                case ArchiveMessageKind.ConfirmReceipt:
                    return Response(request, ArchiveMessageKind.ConfirmedReceipt,
                        fixedAssets.Confirm(request.GameInstanceId, ArchiveJson.Deserialize<ArchiveConfirmReceipt>(request.Payload)));
                case ArchiveMessageKind.OwnerRequest:
                    return Response(request, ArchiveMessageKind.OwnerReceipt,
                        fixedAssets.Owner(request.GameInstanceId, ArchiveJson.Deserialize<ArchiveOwnerRequest>(request.Payload)));
                case ArchiveMessageKind.ColdRead:
                    var call = ArchiveJson.Deserialize<ArchivePersistenceCall>(request.Payload);
                    return Response(request, ArchiveMessageKind.RpcResult, fixedAssets.Cold(request.GameInstanceId, call));
                case ArchiveMessageKind.TypedOperation when business is not null:
                    // The trusted local closed operation executor owns ordered
                    // account/multi-owner locks, not a fake scheduled character.
                    using (CharacterPersistenceWorkPool.EnterAttempt(CharacterPersistenceWorkPool.CurrentAttempt is { } businessAttempt
                        ? businessAttempt with { EnforceCharacterAffinity = false } : null))
                        return business(request, CancellationToken.None).GetAwaiter().GetResult();
                default:
                    throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "Uninstalled Archive operation category.");
            }
        }
        catch (Exception error) when (CharacterPersistenceWorkPool.IsBusy(error)) { throw; }
        catch (ArchiveProtocolException error)
        {
            LogExecutionFailure("protocol-rejected", request, admission, error);
            return Response(request, ArchiveMessageKind.Failure, new ArchiveFailure(error.Code, error.Message));
        }
        catch (CharacterAssetVersionConflictException error)
        {
            LogExecutionFailure("baseline-conflict", request, admission, error);
            return Failed(request, admission, ArchiveReceiptStatus.Conflict, ArchiveFailureCode.Conflict, "The durable fixed baseline changed.");
        }
        catch (PostgresDatabaseException error) when (admission.ColdRoot is not null
            && error.Kind == PostgresFailureKind.Rejected
            && error.InnerException is Npgsql.PostgresException rejected
            && rejected.SqlState.StartsWith("42", StringComparison.Ordinal))
        {
            // Fixed Load/Reserve execute their SQL and build their complete
            // value before their one Commit. A PostgreSQL syntax/type/schema
            // rejection aborts that transaction; its using scope has rolled
            // back before this catch. This is not an uncertain commit or a
            // failed publication after a successful cold owner acquisition.
            LogExecutionFailure("cold-rejected", request, admission, error);
            return Failed(request, admission, ArchiveReceiptStatus.RejectedBeforeExecution, ArchiveFailureCode.InvalidRequest,
                "The original cold transaction was rejected and rolled back before completion; no owner or ID allocation was committed.");
        }
        catch (Exception error) when (error is PostgresDatabaseException or TimeoutException or OperationCanceledException)
        {
            LogExecutionFailure("execute", request, admission, error);
            return Failed(request, admission, ArchiveReceiptStatus.CommitUnknown, ArchiveFailureCode.NotReady, "PG result is unresolved; retain original operation identity and resolve before replay.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or JsonException or OverflowException)
        {
            LogExecutionFailure("fixed-rejected", request, admission, error);
            return Failed(request, admission, ArchiveReceiptStatus.RejectedBeforeExecution, ArchiveFailureCode.InvalidRequest, "Archive fixed request failed validation or a durable constraint; no success receipt was issued.");
        }
    }

    private async Task Complete(Task<ArchiveEnvelope> work, ArchiveEnvelope request, Admission admission,
        long bytes, bool control, Func<ArchiveEnvelope, ValueTask> completion)
    {
        ArchiveEnvelope response;
        try { response = await work.ConfigureAwait(false); }
        catch (Exception error) when (error is TimeoutException or OperationCanceledException or CharacterAssetUnavailableException)
        {
            LogExecutionFailure("complete", request, admission, error);
            response = Failed(request, admission, ArchiveReceiptStatus.CommitUnknown, ArchiveFailureCode.Busy, "Archive queue deadline or drain left the operation unresolved; resolve its original receipt.");
        }
        catch (Exception error)
        {
            LogExecutionFailure("complete", request, admission, error);
            response = Failed(request, admission, ArchiveReceiptStatus.CommitUnknown, ArchiveFailureCode.NotReady, "Archive execution faulted; resolve the retained operation before another attempt.");
        }
        (bool Unknown, bool Definitive) outcome;
        try { outcome = ObserveOutcome(admission, response); }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or JsonException)
        { LogExecutionFailure("observe", request, admission, error); outcome = (true, false); }
        lock (gate)
        {
            if (admission.RecoveryKey is { } key && observations.TryGetValue(key, out var observation)
                && admission.ObservationSequence >= observation.LatestSequence)
            {
                observation.LatestSequence = admission.ObservationSequence;
                if (outcome.Unknown && unresolved.Add(key) && observation.ColdRoot is not null) unresolvedCold++;
                else if (outcome.Definitive && unresolved.Remove(key) && observation.ColdRoot is not null) unresolvedCold--;
            }
            RetireObservation(admission);
            admitted--; retainedBytes -= bytes;
            if (!control) { admittedData--; retainedDataBytes -= bytes; }
            if (request.Kind == ArchiveMessageKind.SubmitBatch && admission.StableKey is { } stable) pending.Remove(stable);
        }
        await CompleteDelivery(completion, response).ConfigureAwait(false);
    }

    private static void LogExecutionFailure(string phase, ArchiveEnvelope request, Admission admission, Exception error)
    {
        // Only closed operation identities and exception types/frames. Never
        // format Message, ToString, SQL, caller arguments or configuration.
        for (var depth = 0; error is not null && depth < 4; depth++)
        {
            Console.Error.WriteLine($"Archive execution fault: phase={phase}; kind={request.Kind}; cold={admission.ColdRoot?.Kind.ToString() ?? "none"}; character={admission.Identity?.Owner.CharacterId ?? admission.ColdRoot?.CharacterId ?? Math.Max(0, admission.QueueKey)}; batch={admission.Identity?.BatchId ?? "none"}; lastSequence={admission.Identity?.LastSequence.ToString() ?? "none"}; correlation={request.CorrelationId}; depth={depth}; exception={error.GetType().FullName}; sqlstate={(error as Npgsql.PostgresException)?.SqlState ?? "none"}.{Environment.NewLine}{error.StackTrace}");
            error = error.InnerException!;
        }
    }

    private async Task CompleteDelivery(Func<ArchiveEnvelope, ValueTask> completion, ArchiveEnvelope response)
    {
        try { await Deliver(completion, response).ConfigureAwait(false); }
        finally
        {
            lock (gate)
            {
                completing--;
                if (closed && completing == 0) completedReplies.TrySetResult();
                Pulse();
            }
        }
    }

    private static async Task Deliver(Func<ArchiveEnvelope, ValueTask> completion, ArchiveEnvelope response)
    {
        try { await completion(response).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or OperationCanceledException or InvalidOperationException)
        { /* PG completion is independent of socket delivery; never re-execute it. */ }
    }
    private static ArchiveEnvelope Failed(ArchiveEnvelope request, Admission admission, ArchiveReceiptStatus status,
        ArchiveFailureCode code, string diagnostic) => admission.Identity is { } identity && admission.Hash is { } hash
        ? Response(request, ArchiveMessageKind.Receipt, new ArchiveReceipt(identity, hash, status, Diagnostic: diagnostic))
        : Response(request, ArchiveMessageKind.Failure, new ArchiveFailure(code, diagnostic));
    private static ArchiveEnvelope Response<T>(ArchiveEnvelope request, ArchiveMessageKind kind, T value)
        => ArchiveEnvelope.Create(kind, request.CorrelationId, request.GameInstanceId, request.TransportSessionId, value,
            request.ArchiveInstanceId, request.RecoveryGameInstanceId);
    private static long RetainedBytes(ArchiveEnvelope request)
    {
        var encoded = request.RetainedPayloadBytes > 0 ? request.RetainedPayloadBytes
            : request.Kind is ArchiveMessageKind.SubmitBatch or ArchiveMessageKind.TypedOperation ? 32 * 1024 * 1024 : 65536;
        return checked((long)encoded * 3 + 4096);
    }
    private static bool IsControl(ArchiveEnvelope request)
        => request.Kind is ArchiveMessageKind.ResolveReceipt or ArchiveMessageKind.ConfirmReceipt or ArchiveMessageKind.OwnerRequest
            || request.Kind == ArchiveMessageKind.ColdRead
                && ArchivePersistenceCallIdentity.UsesCompletionReserve(ArchiveJson.Deserialize<ArchivePersistenceCall>(request.Payload))
            || request.Kind == ArchiveMessageKind.TypedOperation && request.Payload.TryGetProperty("mode", out var mode)
                && mode.ValueKind == JsonValueKind.String && mode.GetString() is "Resolve" or "Confirm";

    private static bool IsRecoveryControl(ArchiveEnvelope request)
        => request.Kind is ArchiveMessageKind.ResolveReceipt or ArchiveMessageKind.ConfirmReceipt
            || request.Kind == ArchiveMessageKind.ColdRead
                && ArchivePersistenceCallIdentity.UsesCompletionReserve(ArchiveJson.Deserialize<ArchivePersistenceCall>(request.Payload))
            || request.Kind == ArchiveMessageKind.OwnerRequest
                && ArchiveJson.Deserialize<ArchiveOwnerRequest>(request.Payload).Action is not ArchiveOwnerAction.Acquire
            || request.Kind == ArchiveMessageKind.TypedOperation
                && ArchiveJson.Deserialize<ArchiveBusinessCall>(request.Payload).Mode is ArchiveBusinessCallMode.Resolve or ArchiveBusinessCallMode.Confirm;

    // Only actual executor outcomes change this bounded in-process observation.
    // The durable receipt remains authoritative; health never queries PG.
    private static (bool Unknown, bool Definitive) ObserveOutcome(Admission admission, ArchiveEnvelope response)
    {
        if (admission.RecoveryKey is null) return (false, false);
        bool unknown;
        bool definitive;
        if (response.Kind == ArchiveMessageKind.Receipt)
        {
            var status = ReadStatus<ArchiveReceiptStatus>(response);
            unknown = status == ArchiveReceiptStatus.CommitUnknown;
            definitive = status is ArchiveReceiptStatus.Committed or ArchiveReceiptStatus.NotStarted
                or ArchiveReceiptStatus.RejectedBeforeExecution or ArchiveReceiptStatus.OwnerLost
                or ArchiveReceiptStatus.Conflict or ArchiveReceiptStatus.Incompatible;
        }
        else if (response.Kind == ArchiveMessageKind.RpcResult && admission.Business)
        {
            var status = ReadStatus<ArchiveBusinessStatus>(response);
            unknown = status == ArchiveBusinessStatus.CommitUnknown;
            definitive = status is ArchiveBusinessStatus.Committed or ArchiveBusinessStatus.Rejected
                or ArchiveBusinessStatus.Conflict or ArchiveBusinessStatus.Read;
        }
        else if (response.Kind == ArchiveMessageKind.RpcResult && admission.ColdRoot is not null)
        {
            var status = ArchiveJson.Deserialize<ArchivePersistenceResult>(response.Payload).Status;
            unknown = false;
            definitive = status is ArchivePersistenceCallStatus.NotStarted or ArchivePersistenceCallStatus.Committed or ArchivePersistenceCallStatus.Confirmed;
        }
        else if (response.Kind == ArchiveMessageKind.OwnerReceipt)
        {
            var status = ReadStatus<ArchiveOwnerStatus>(response);
            unknown = status == ArchiveOwnerStatus.Unknown;
            definitive = status is ArchiveOwnerStatus.Granted or ArchiveOwnerStatus.Renewed
                or ArchiveOwnerStatus.Released or ArchiveOwnerStatus.OwnerLost or ArchiveOwnerStatus.Rejected;
        }
        else if (response.Kind == ArchiveMessageKind.ConfirmedReceipt)
        { unknown = false; definitive = true; }
        else if (response.Kind == ArchiveMessageKind.Failure)
        {
            var code = response.Payload.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.String
                && Enum.TryParse<ArchiveFailureCode>(value.GetString(), out var parsed) ? parsed : ArchiveFailureCode.NotReady;
            // Closed read-only transactions cannot leave a business commit
            // unknown. Failed delivery still fails the request; it must not pin
            // retirement of unrelated writers or the whole Archive host.
            // Renewal cannot acquire a new token/epoch or change assets. An
            // unknown extension grants no new lease evidence to Game; release
            // or a later owner fence prevents any stale renewal from applying.
            // Its failed observation must not pin Archive after final release.
            unknown = !admission.PureRead && !admission.LeaseRefresh && (code is ArchiveFailureCode.NotReady or ArchiveFailureCode.Busy);
            definitive = admission.PureRead || admission.LeaseRefresh;
        }
        else { unknown = false; definitive = false; }
        return (unknown, definitive);
    }

    private static T ReadStatus<T>(ArchiveEnvelope response) where T : struct, Enum
        => response.Payload.TryGetProperty("status", out var value) && value.ValueKind == JsonValueKind.String
            && Enum.TryParse<T>(value.GetString(), out var parsed) ? parsed
                : throw new InvalidDataException("The installed Archive executor returned an invalid status.");

    private void RetireObservation(Admission admission)
    {
        if (admission.RecoveryKey is not { } key || !observations.TryGetValue(key, out var value)) return;
        if (--value.Outstanding == 0 && !unresolved.Contains(key)) observations.Remove(key);
    }

    private static Admission Describe(ArchiveEnvelope request)
    {
        if (request.Kind is ArchiveMessageKind.SubmitBatch or ArchiveMessageKind.ResolveReceipt or ArchiveMessageKind.ConfirmReceipt)
        {
            var identity = ArchiveJson.Deserialize<ArchiveRequestIdentity>(request.Payload.GetProperty("identity"));
            ArchiveValidation.ValidateIdentity(identity);
            var hash = request.Payload.GetProperty("canonicalPayloadHash").GetString()!; ArchiveValidation.RequireSha256(hash);
            if (identity.OperationKind != ArchiveOperationKind.SnapshotBatch)
                throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "Fixed character persistence requires a snapshot batch.");
            return new(identity.Owner.CharacterId, request.Kind != ArchiveMessageKind.SubmitBatch,
                request.Kind == ArchiveMessageKind.SubmitBatch ? PostgresWorkClass.Background : PostgresWorkClass.Foreground,
                identity, hash, identity.BatchId, RecoveryKey: "batch/" + identity.ProducerGameInstanceId.ToString("N")
                    + "/" + identity.Owner.CharacterId + "/" + identity.Owner.OwnerEpoch + "/" + identity.BatchId + "/" + hash);
        }
        if (request.Kind == ArchiveMessageKind.OwnerRequest)
        {
            var owner = ArchiveJson.Deserialize<ArchiveOwnerRequest>(request.Payload); ArchiveFixedAssetExecutor.ValidateOwner(owner.Owner);
            return new(owner.Owner.CharacterId, true, PostgresWorkClass.Lease,
                RecoveryKey: "owner/" + request.GameInstanceId.ToString("N") + "/" + owner.Owner.AccountId
                    + "/" + owner.Owner.CharacterId + "/" + owner.Owner.OwnerEpoch + "/" + owner.Action,
                PureRead: owner.Action == ArchiveOwnerAction.Resolve, LeaseRefresh: owner.Action == ArchiveOwnerAction.Renew);
        }
        if (request.Kind == ArchiveMessageKind.ColdRead)
        {
            var call = ArchiveJson.Deserialize<ArchivePersistenceCall>(request.Payload);
            ArchivePersistenceCallIdentity.Validate(call, request.GameInstanceId);
            if (call.Kind == ArchivePersistenceCallKind.CharacterLoad)
            {
                var load = ArchiveJson.Deserialize<ArchiveCharacterLoadRequest>(call.Arguments); ArchiveFixedAssetExecutor.ValidateLoad(load);
                return DescribeCold(call, load.CharacterId, load);
            }
            if (call.Kind == ArchivePersistenceCallKind.ReleaseOwner)
            {
                var release = ArchiveJson.Deserialize<ArchiveOwnerRequest>(call.Arguments);
                ArchiveFixedAssetExecutor.ValidateOwner(release.Owner);
                if (release.Action != ArchiveOwnerAction.Release)
                    throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest, "Fixed owner operation must release its original owner.");
                return DescribeCold(call, release.Owner.CharacterId, release);
            }
            var ids = ArchiveJson.Deserialize<ArchiveReserveIdentifiersRequest>(call.Arguments); ArchiveFixedAssetExecutor.ValidateOwner(ids.Owner);
            return DescribeCold(call, ids.Owner.CharacterId, ids);
        }
        if (request.Kind == ArchiveMessageKind.TypedOperation)
        {
            var call=ArchiveJson.Deserialize<ArchiveBusinessCall>(request.Payload);
            var key=call.CharacterId>0?call.CharacterId:call.AccountId>0?-call.AccountId:
                unchecked((long)BitConverter.ToUInt64(call.OperationId.ToByteArray()) | long.MinValue);
            return new(key,true,PostgresWorkClass.Foreground,Business:true,
                RecoveryKey: "business/" + call.Store + "/" + call.OperationId.ToString("N") + "/" + call.CanonicalPayloadHash,
                PureRead: call.Mode == ArchiveBusinessCallMode.Execute && ArchiveBusinessPolicy.IsRead(call.Operation));
        }
        throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported, "No PG executor is installed for this message kind.");
    }

    private static Admission DescribeCold<T>(ArchivePersistenceCall call,
        long character, T request) where T : notnull
    {
        var root = new ColdRecoveryRoot(call.Kind, call.ProducerGameInstanceId, call.OperationId, character, call.CanonicalPayloadHash, request);
        return new(character, true, PostgresWorkClass.Foreground,
            RecoveryKey: "cold/" + call.ProducerGameInstanceId.ToString("N") + "/" + call.OperationId.ToString("N")
                + "/" + call.Kind + "/" + call.CanonicalPayloadHash, ColdRoot: root);
    }

    public void BeginDrain()
    {
        lock (gate)
        {
            draining = true;
            Pulse();
        }
    }

    public async Task<int> DrainCommittedAsync(CancellationToken cancellationToken = default)
    {
        BeginDrain();
        while (true)
        {
            Task wait;
            lock (gate)
            {
                if (completing == 0) return unresolved.Count;
                wait = changed.Task;
            }
            await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public bool TrySealDrain()
    {
        lock (gate)
        {
            if (closed) return true;
            if (!draining || completing != 0 || unresolved.Count != 0) return false;
            closed = true;
            Pulse();
            return true;
        }
    }

    public void ResumeRecoveryAfterFailedSeal()
    {
        lock (gate)
        {
            if (finalDrain is not null)
                throw new InvalidOperationException("Archive final worker drain already started.");
            closed = false;
            draining = true;
            Pulse();
        }
    }

    public Task DrainAsync(CancellationToken cancellationToken = default)
    {
        Task task;
        lock (gate)
        {
            draining = closed = true;
            if (completing == 0) completedReplies.TrySetResult();
            task = finalDrain ??= FinalDrainAsync();
        }
        return task.WaitAsync(cancellationToken);
    }

    private async Task FinalDrainAsync()
    {
        await Task.Yield();
        await workers.DisposeAsync().ConfigureAwait(false);
        await completedReplies.Task.ConfigureAwait(false);
    }

    private void Pulse()
    {
        var previous = changed;
        changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        previous.TrySetResult();
    }
    public ValueTask DisposeAsync() => new(DrainAsync(CancellationToken.None));
}
