using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence.Archive;

internal sealed partial class RemoteCharacterAssetPersistence
{
    private readonly record struct ColdScope(long Character, ArchivePersistenceCallKind Kind, string Token, bool Ground);
    private sealed class PendingCold(ColdScope scope, ArchivePersistenceCall call)
    {
        internal readonly object Gate = new();
        internal readonly ColdScope Scope = scope;
        internal readonly ArchivePersistenceCall Call = call;
        internal ArchivePersistenceResult? Received;
        internal bool Installed;
        internal volatile bool ExecutionSubmitted;
        internal Guid ReceiptIssuer;
        internal Task<ArchivePersistenceResult>? Flight, Confirmation;
    }
    private readonly object coldAdmission = new();
    private readonly Dictionary<ColdScope, PendingCold> cold = [];
    private TResponse ExactCold<TRequest,TResponse>(ArchivePersistenceCallKind kind, TRequest request)
    {
        var (account, character, token, ground) = request switch
        {
            ArchiveCharacterLoadRequest load => (load.AccountId, load.CharacterId, load.OwnerToken, false),
            ArchiveReserveIdentifiersRequest ids => (ids.Owner.AccountId, ids.Owner.CharacterId, ids.Owner.OwnerToken, ids.GroundCount != 0),
            ArchiveOwnerRequest release when release.Action == ArchiveOwnerAction.Release =>
                (release.Owner.AccountId, release.Owner.CharacterId, release.Owner.OwnerToken, false),
            _ => throw new InvalidDataException("Unsupported fixed cold request value.")
        };
        var scope = new ColdScope(character, kind, token, ground);
        var arguments = ArchiveDomainJson.Encode(request);
        while (true)
        {
            PendingCold pending;
            lock (coldAdmission)
            {
                if (!cold.TryGetValue(scope, out pending!))
                {
                    if (cold.Count >= 1024) throw new CharacterAssetUnavailableException("Unconfirmed cold results exhausted their bounded role budget.");
                    var call = new ArchivePersistenceCall(kind, arguments)
                    {
                        OperationId = Guid.NewGuid(), ProducerGameInstanceId = client.GameInstanceId,
                        AccountId = account, CharacterId = character
                    };
                    call = call with { CanonicalPayloadHash = ArchivePersistenceCallIdentity.Hash(call) };
                    cold.Add(scope, pending = new(scope, call));
                    var original = pending;
                    _ = CharacterPersistenceWorkPool.CurrentAttempt?.SourceCompletion?.ContinueWith(
                        _ => RetireUnsubmittedCold(original), CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
            }
            lock (pending.Gate)
            {
                if (pending.Installed) { RequireConfirmation(pending); continue; }
                if (!ArchiveJson.Canonicalize(arguments).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(pending.Call.Arguments)))
                    throw new CharacterAssetUnavailableException("An original cold request remains unresolved under this role/token scope.");
                // One bounded asynchronous flight owns all transport waits.
                // The scheduled role head observes it and gives its worker back.
                var attempt = CharacterPersistenceWorkPool.CurrentAttempt;
                pending.Flight ??= ResolveOrExecuteColdAsync(pending, attempt?.TryRetainCompletion, attempt?.IsSourceActive);
                if (!pending.Flight.IsCompleted) throw ColdRetry(pending, "The original asynchronous cold completion is still retained.");
                ArchivePersistenceResult result;
                try { result = pending.Flight.GetAwaiter().GetResult(); }
                catch (ArchiveTransportUnavailableException)
                { pending.Flight = null; throw ColdRetry(pending, "The original cold root requires exact resolution after transport loss."); }
                catch (ArchiveRemoteFailureException error) when (error.Code is ArchiveFailureCode.Busy or ArchiveFailureCode.NotReady)
                { pending.Flight = null; throw ColdRetry(pending, "The original cold root awaits Archive execution capacity."); }
                if (result.Status == ArchivePersistenceCallStatus.NotStarted)
                { pending.Flight = null; throw new CharacterPersistenceBusyException("The fresh cold request expired before side-effect admission."); }
                if (result.Status != ArchivePersistenceCallStatus.Committed)
                    throw new CharacterAssetVersionConflictException("A consumed cold result cannot be installed again or replaced by a fresh request.");
                pending.Received = result;
                return ArchiveDomainJson.Decode<TResponse>(result.Result);
            }
        }
    }
    private static Exception ColdRetry(PendingCold pending, string diagnostic) => pending.ExecutionSubmitted
        ? new CharacterPersistenceRecoveryRequiredException(diagnostic) : new CharacterPersistenceBusyException(diagnostic);
    private async Task<ArchivePersistenceResult> ResolveOrExecuteColdAsync(PendingCold pending, Func<bool>? retainCompletion, Func<bool>? sourceActive)
    {
        try
        {
            var result = await SendColdAsync(pending.Call with { Mode = ArchivePersistenceCallMode.Resolve }).ConfigureAwait(false);
            if (result.Status != ArchivePersistenceCallStatus.NotStarted) return result;
            // Expired fresh sources cannot create a hidden late owner. Exact
            // absence plus no Execute submission also releases their slot.
            if (retainCompletion is not null && !retainCompletion())
            { RetireUnsubmittedCold(pending); return result; }
            pending.ExecutionSubmitted = true;
            return await SendColdAsync(pending.Call).ConfigureAwait(false);
        }
        catch
        {
            if (!pending.ExecutionSubmitted && sourceActive is not null && !sourceActive()) RetireUnsubmittedCold(pending);
            throw;
        }
    }
    private void RetireUnsubmittedCold(PendingCold pending)
    {
        lock (coldAdmission)
            if (!pending.ExecutionSubmitted && cold.GetValueOrDefault(pending.Scope) == pending) cold.Remove(pending.Scope);
    }
    private async Task<ArchivePersistenceResult> SendColdAsync(ArchivePersistenceCall call)
    {
        var verified = coldTransport is null
            ? await client.CallVerifiedAsync<ArchivePersistenceCall,ArchivePersistenceResult>(ArchiveMessageKind.ColdRead,
                call, ArchiveMessageKind.RpcResult).ConfigureAwait(false)
            : await coldTransport(call).ConfigureAwait(false);
        var result = verified.Response;
        if (result.Kind != call.Kind || result.OperationId != call.OperationId
            || result.CanonicalPayloadHash != call.CanonicalPayloadHash || !Enum.IsDefined(result.Status))
            throw new InvalidDataException("Cold persistence completion changed its original fixed root.");
        if (verified.ArchiveInstanceId == Guid.Empty) throw new InvalidDataException("Fixed receipt has no authenticated issuer.");
        lock (coldAdmission)
            if (cold.Values.FirstOrDefault(value => value.Call.OperationId == call.OperationId) is { } pending)
                pending.ReceiptIssuer = verified.ArchiveInstanceId;
        return result;
    }
    private void ColdLoaded(long account, long character, CharacterAssetLoad value)
    {
        var owner = Require(character); PendingCold pending;
        lock (coldAdmission)
            pending = cold.GetValueOrDefault(new(character, ArchivePersistenceCallKind.CharacterLoad, owner.Identity.OwnerToken, false))
                ?? throw new CharacterAssetVersionConflictException("Installed cold snapshot has no original retained load root.");
        lock (pending.Gate)
        {
            var result = pending.Received ?? throw new CharacterAssetVersionConflictException("Cold load has no actual committed fixed result.");
            var original = ArchiveDomainJson.Decode<ArchiveCharacterLoadResponse>(result.Result);
            if (pending.Call.AccountId != account || original.AssetVersion != value.Version || original.OwnerEpoch != value.OwnerEpoch)
                throw new CharacterAssetVersionConflictException("Installed cold role changed its original committed baseline.");
            pending.Installed = true; StartConfirmation(pending);
        }
    }
    public void IdentifiersInstalled(long character, bool ground, IReadOnlyList<long> identifiers)
    {
        var owner = Require(character); PendingCold pending;
        lock (coldAdmission)
            pending = cold.GetValueOrDefault(new(character, ArchivePersistenceCallKind.ReserveIdentifiers, owner.Identity.OwnerToken, ground))
                ?? throw new CharacterAssetVersionConflictException("Installed ID range has no original retained allocation root.");
        lock (pending.Gate)
        {
            var result = pending.Received ?? throw new CharacterAssetVersionConflictException("ID allocation has no actual fixed result.");
            var original = ArchiveDomainJson.Decode<ArchiveReserveIdentifiersResponse>(result.Result);
            if (!(ground ? original.GroundIds : original.ItemIds).SequenceEqual(identifiers))
                throw new CharacterAssetVersionConflictException("Installed ID range changed its exact original committed allocation.");
            pending.Installed = true; StartConfirmation(pending);
        }
    }
    private void StartConfirmation(PendingCold pending)
    {
        if (pending.Confirmation is null || pending.Confirmation.IsFaulted)
        {
            pending.Confirmation = ConfirmColdAsync(pending);
            _ = pending.Confirmation.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
    private async Task<ArchivePersistenceResult> ConfirmColdAsync(PendingCold pending)
    {
        var result = await SendColdAsync(pending.Call with { Mode = ArchivePersistenceCallMode.Confirm }).ConfigureAwait(false);
        if (result.Status != ArchivePersistenceCallStatus.Confirmed)
            throw new CharacterAssetUnavailableException("The original installed cold result still awaits exact confirmation.");
        lock (coldAdmission)
            if (cold.GetValueOrDefault(pending.Scope) == pending) cold.Remove(pending.Scope);
        return result;
    }
    private void RequireConfirmation(PendingCold pending)
    {
        if (!pending.Installed) throw new CharacterAssetUnavailableException("A cold receipt cannot be confirmed before its actual memory installation.");
        StartConfirmation(pending);
        if (!pending.Confirmation!.IsCompleted)
            throw new CharacterPersistenceRecoveryRequiredException("Original installed cold confirmation is still in flight.");
        try { pending.Confirmation.GetAwaiter().GetResult(); } // Completed only; never waits for network I/O here.
        catch (ArchiveTransportUnavailableException)
        { throw new CharacterPersistenceRecoveryRequiredException("The original installed confirmation requires exact retry after transport loss."); }
        catch (ArchiveRemoteFailureException error) when (error.Code is ArchiveFailureCode.Busy or ArchiveFailureCode.NotReady)
        { throw new CharacterPersistenceRecoveryRequiredException("The original installed confirmation awaits Archive capacity."); }
    }
    private void ConfirmInstalledCold(long character)
    {
        PendingCold[] pending;
        lock (coldAdmission) pending = cold.Values.Where(value => value.Scope.Character == character
            && value.Scope.Kind != ArchivePersistenceCallKind.ReleaseOwner).ToArray();
        foreach (var value in pending) lock (value.Gate) RequireConfirmation(value);
    }
}
