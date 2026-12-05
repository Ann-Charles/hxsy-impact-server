using System.Collections.Concurrent;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Postgres;

namespace Impact.Server.Persistence.Archive;

internal sealed partial class RemoteCharacterAssetPersistence(ArchiveClient client, Action<CharacterAssetBatch> publish,Action<long,long> loaded,
    Func<ArchivePersistenceCall,Task<ArchiveVerifiedResponse<ArchivePersistenceResult>>>? coldTransport = null,
    Func<FrozenArchiveRequest,Task<ArchiveVerifiedResponse<ArchiveReceipt>>>? saveTransport = null,
    Func<ArchiveOwnerRequest,Task<ArchiveOwnerReceipt>>? renewalTransport = null)
    : ICharacterAssetPersistence, IAsyncCharacterAssetLeasePersistence, IAppliedCharacterAssetPersistence, IVerifiedCharacterAssetPersistence,
        IStrictInventoryCommitPersistence
{
    private sealed class Owner(ArchiveOwnerIdentity identity, long version, long sequence)
    {
        internal readonly ArchiveOwnerIdentity Identity = identity;
        internal readonly object RenewalGate = new();
        internal Task<CharacterAssetLeaseRenewal>? Renewal;
        internal bool Releasing;
        internal long Version = version, Sequence = sequence;
    }
    private readonly ConcurrentDictionary<long, Owner> owners = new();
    private readonly Dictionary<long, (long Account, JsonElement Arguments)> sessionInitializations = new();
    internal void PrepareSessionInitialization(long account, long character, JsonElement arguments)
    {
        if (account <= 0 || character <= 0 || arguments.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Cold initialization requires an actual role and fixed values.");
        lock (coldAdmission)
        {
            if (sessionInitializations.TryGetValue(character, out var previous))
            {
                if (previous.Account != account || !ArchiveJson.Canonicalize(previous.Arguments).AsSpan()
                    .SequenceEqual(ArchiveJson.Canonicalize(arguments)))
                    throw new CharacterAssetUnavailableException("Original cold initialization values remain retained.");
                return;
            }
            if (sessionInitializations.Count >= 1024)
                throw new CharacterAssetUnavailableException("Cold initialization admission is full.");
            sessionInitializations.Add(character, (account, arguments.Clone()));
        }
    }
    private readonly ConcurrentDictionary<string, FrozenArchiveRequest> retained = new();
    private readonly ConcurrentDictionary<string, Task> confirmations = new();
    private readonly ConcurrentDictionary<string, Lazy<Task<ArchiveVerifiedResponse<ArchiveReceipt>>>> saveFlights = new();
    private readonly ConcurrentDictionary<long, CharacterAssetArchiveSaveEvidence> committedSaves = new();
    private readonly ConcurrentDictionary<long, CharacterAssetArchiveReleaseEvidence> releasedOwners = new();
    public CharacterAssetArchiveSaveEvidence? CaptureCommittedSave(long character) => committedSaves.GetValueOrDefault(character);
    public CharacterAssetArchiveReleaseEvidence? CaptureReleasedOwner(long character) => releasedOwners.GetValueOrDefault(character);
    public void ForgetRetiredEvidence(ArchiveOwnerIdentity owner)
    {
        if (!releasedOwners.TryGetValue(owner.CharacterId, out var release) || release.Receipt.Owner != owner)
            throw new CharacterAssetUnavailableException("Original Archive Released evidence is required before receipt cleanup.");
        if (committedSaves.TryGetValue(owner.CharacterId, out var save) && save.Receipt.Identity.Owner == owner)
            committedSaves.TryRemove(new KeyValuePair<long, CharacterAssetArchiveSaveEvidence>(owner.CharacterId, save));
        releasedOwners.TryRemove(new KeyValuePair<long, CharacterAssetArchiveReleaseEvidence>(owner.CharacterId, release));
    }
    public void Loaded(long account,long character,CharacterAssetLoad value)
    {
        ColdLoaded(account, character, value); loaded(account,character);
        lock (coldAdmission) sessionInitializations.Remove(character);
    }

    public CharacterAssetLoad Load(long account,long character,string token,int reserve)
    {
        var request = new ArchiveCharacterLoadRequest(account,character,token,reserve);
        lock (coldAdmission)
            if (sessionInitializations.TryGetValue(character, out var initialization))
            {
                if (initialization.Account != account) throw new CharacterAssetVersionConflictException("Cold initialization account changed.");
                request = request with { SessionInitialization = initialization.Arguments };
            }
        var value = Cold<ArchiveCharacterLoadRequest,ArchiveCharacterLoadResponse>(ArchivePersistenceCallKind.CharacterLoad,request);
        var loaded = ArchiveDomainJson.Decode<CharacterAssetLoad>(value.Snapshot);
        if (loaded.Version != value.AssetVersion || loaded.OwnerEpoch != value.OwnerEpoch)
            throw new InvalidDataException("Archive cold snapshot metadata differs from its fixed response.");
        owners[character] = new(new(account,character,token,value.OwnerEpoch),value.AssetVersion,value.LastSavedSequence);
        return loaded with {LastSavedSequence=value.LastSavedSequence,LeaseUntilUtcMs=value.LeaseUntilUtcMilliseconds};
    }
    private TResponse Cold<TRequest,TResponse>(ArchivePersistenceCallKind kind,TRequest value)
    {
        return ExactCold<TRequest,TResponse>(kind, value);
    }
    public long Save(CharacterAssetBatch batch)
    {
        var owner = Require(batch.CharacterId);
        if(!retained.ContainsKey(batch.Id) && retained.Count>=1024)
            throw new CharacterAssetUnavailableException("Archive unconfirmed fixed-receipt capacity is full.");
        var frozen = retained.GetOrAdd(batch.Id,_=>ArchiveAssetBatchAdapter.Freeze(client.GameInstanceId,batch,owner.Sequence));
        ArchiveReceipt receipt;
        Guid receiptIssuer;
        try
        {
            var attempt = CharacterPersistenceWorkPool.CurrentAttempt;
            // The role FIFO owns this immutable batch until actual completion.
            // Network waits must not occupy either shared background worker.
            var pending = saveFlights.GetOrAdd(batch.Id, _ => new(() => ResolveSaveAsync(frozen, attempt?.TryRetainCompletion)));
            var flight = pending.Value;
            if (!flight.IsCompleted)
                throw new CharacterPersistenceRecoveryRequiredException("Original fixed save is still in flight.");
            ArchiveVerifiedResponse<ArchiveReceipt> observed;
            try { observed = flight.GetAwaiter().GetResult(); }
            catch { saveFlights.TryRemove(new KeyValuePair<string, Lazy<Task<ArchiveVerifiedResponse<ArchiveReceipt>>>>(batch.Id, pending)); throw; }
            receipt = observed.Response; receiptIssuer = observed.ArchiveInstanceId;
            if (!ArchiveAssetBatchAdapter.TryConfirm(frozen, receipt, out _))
                saveFlights.TryRemove(new KeyValuePair<string, Lazy<Task<ArchiveVerifiedResponse<ArchiveReceipt>>>>(batch.Id, pending));
        }
        catch(ArchiveTransportUnavailableException)
        {throw new CharacterPersistenceRecoveryRequiredException("The original accepted save requires exact receipt resolution after transport loss.");}
        catch(ArchiveRemoteFailureException e) when(e.Code is ArchiveFailureCode.Busy or ArchiveFailureCode.NotReady)
        {throw new CharacterPersistenceRecoveryRequiredException("The original accepted save awaits Archive capacity.");}
        catch(ArchiveRemoteFailureException e) when(e.Code is ArchiveFailureCode.Conflict or ArchiveFailureCode.InvalidRequest or ArchiveFailureCode.Unsupported or ArchiveFailureCode.Incompatible or ArchiveFailureCode.Unauthorized)
        {throw new CharacterAssetVersionConflictException(
            $"Archive permanently rejected the retained fixed request: code={e.Code}; diagnostic={e.Message}", e);}
        if(!ArchiveAssetBatchAdapter.TryConfirm(frozen,receipt,out var completion))
        {
            if(receipt.Status is ArchiveReceiptStatus.Busy or ArchiveReceiptStatus.Queued or ArchiveReceiptStatus.Processing or ArchiveReceiptStatus.CommitUnknown)
                throw new CharacterPersistenceRecoveryRequiredException("Archive retained save has no committed completion.");
            // A terminal refusal still fences this owner. Preserve its actual
            // status: validation rejection is not proof of a version conflict.
            throw new CharacterAssetVersionConflictException(
                $"Archive rejected the retained fixed request: receiptStatus={receipt.Status}; "
                + $"diagnostic={receipt.Diagnostic ?? "none"}");
        }
        if (!committedSaves.ContainsKey(batch.CharacterId) && committedSaves.Count >= 1024)
            throw new CharacterAssetUnavailableException("Committed save-evidence capacity is full; the original frozen receipt remains retained.");
        committedSaves[batch.CharacterId] = new(receipt, receiptIssuer);
        return completion!.AssetVersion;
    }
    private async Task<ArchiveVerifiedResponse<ArchiveReceipt>> ResolveSaveAsync(FrozenArchiveRequest frozen, Func<bool>? retain)
    {
        if (saveTransport is not null)
        {
            if (retain is not null && !retain()) throw new CharacterPersistenceBusyException("The original save source expired before submission.");
            return await saveTransport(frozen).ConfigureAwait(false);
        }
        // Resolve and Submit share the actual owner serial point in Archive.
        var observed = await client.CallVerifiedAsync<ArchiveResolveReceipt,ArchiveReceipt>(ArchiveMessageKind.ResolveReceipt,
            new(frozen.Identity,frozen.CanonicalPayloadHash),ArchiveMessageKind.Receipt,frozen.Identity.Owner).ConfigureAwait(false);
        if (observed.Response.Status != ArchiveReceiptStatus.NotStarted) return observed;
        if (retain is not null && !retain())
            throw new CharacterPersistenceBusyException("The original save source expired before submission.");
        return await client.CallVerifiedAsync<ArchiveSubmitBatch,ArchiveReceipt>(ArchiveMessageKind.SubmitBatch,
            frozen.ToSubmitBatch(),ArchiveMessageKind.Receipt,frozen.Identity.Owner).ConfigureAwait(false);
    }
    public void Applied(CharacterAssetBatch batch,long version)
    {
        // This hook follows the actual Game baseline install. Confirmation
        // failure never changes a successful save into a rolled back operation.
        if(owners.TryGetValue(batch.CharacterId,out var owner))
            lock(owner.RenewalGate){owner.Version=Math.Max(owner.Version,version);owner.Sequence=Math.Max(owner.Sequence,batch.LastSequence);}
        saveFlights.TryRemove(batch.Id, out _);
        try{publish(batch);}catch{ /* Projection acknowledgements never roll back PG. */ }
        if(retained.TryGetValue(batch.Id,out var frozen))
            _=ConfirmAsync(frozen,version,batch.LastSequence);
    }
    public void InventoryCommitted(ArchiveInventoryCommit commit)
    {
        var owner=Require(commit.Before.Owner.CharacterId);
        lock(owner.RenewalGate)
        {
            if(owner.Identity!=commit.Before.Owner || owner.Version>commit.AssetVersion || owner.Sequence>commit.SavedSequence)
                throw new CharacterAssetVersionConflictException("Strict inventory receipt changed its original remote owner or saved prefix.");
            owner.Version=commit.AssetVersion;owner.Sequence=commit.SavedSequence;
        }
    }
    private async Task ConfirmAsync(FrozenArchiveRequest request,long version,long sequence)
    {
        try
        {
            var response=await client.CallAsync<ArchiveConfirmReceipt,ArchiveConfirmedReceipt>(ArchiveMessageKind.ConfirmReceipt,
                new(request.Identity,request.CanonicalPayloadHash,version,sequence),ArchiveMessageKind.ConfirmedReceipt,request.Identity.Owner);
            if(response.Identity!=request.Identity || response.CanonicalPayloadHash!=request.CanonicalPayloadHash || response.ConfirmedSequence<sequence)
                throw new InvalidDataException("Archive confirmation changed its retained identity.");
            retained.TryRemove(request.Identity.BatchId!,out _);
        }
        catch { /* Unconfirmed durable receipts remain in Archive; a reconnect/release retries them. */ }
        finally { confirmations.TryRemove(request.Identity.BatchId!,out _); }
    }
    private Owner Require(long character)=>owners.TryGetValue(character,out var value)?value:
        throw new CharacterAssetUnavailableException("Archive owner was not loaded through the common entry.");
    private ArchiveReserveIdentifiersResponse Reserve(int itemCount,int groundCount)
    {
        var character=CharacterPersistenceWorkPool.CurrentAttempt?.CharacterId
            ?? throw new InvalidOperationException("Identifier allocation requires its scheduled role.");
        var owner=Require(character);
        return Cold<ArchiveReserveIdentifiersRequest,ArchiveReserveIdentifiersResponse>(ArchivePersistenceCallKind.ReserveIdentifiers,
            new(owner.Identity,itemCount,groundCount));
    }
    public IReadOnlyList<long> ReserveInstances(int count)=>Reserve(count,0).ItemIds;
    public IReadOnlyList<long> ReserveGroundInstances(int count)=>Reserve(0,count).GroundIds;
    public IReadOnlyList<long> Renew(IReadOnlyList<CharacterAssetLease> leases)=>leases.Where(l=>RenewOne(l).Status==CharacterAssetLeaseRenewalStatus.Renewed).Select(l=>l.Character).ToArray();
    public CharacterAssetLeaseRenewal RenewOne(CharacterAssetLease lease)
        => RenewOneAsync(lease).GetAwaiter().GetResult();
    public Task<CharacterAssetLeaseRenewal> RenewOneAsync(CharacterAssetLease lease)
    {
        var owner=Require(lease.Character);
        lock (owner.RenewalGate)
        {
            if(owner.Releasing || owner.Identity.OwnerToken!=lease.Token || owner.Identity.OwnerEpoch!=lease.Epoch)
                return Task.FromResult(new CharacterAssetLeaseRenewal(CharacterAssetLeaseRenewalStatus.OwnerLost));
            // One flight per existing loaded owner bounds retained network
            // work; concurrent observations never submit a second renewal.
            if (owner.Renewal is { IsCompleted: false } retainedRenewal) return retainedRenewal;
            return owner.Renewal = RenewOwnerAsync(owner);
        }
    }
    private async Task<CharacterAssetLeaseRenewal> RenewOwnerAsync(Owner owner)
    {
        var request = new ArchiveOwnerRequest(ArchiveOwnerAction.Renew,owner.Identity,owner.Version,owner.Sequence);
        var reply = renewalTransport is null
            ? await client.CallAsync<ArchiveOwnerRequest,ArchiveOwnerReceipt>(ArchiveMessageKind.OwnerRequest,
                request,ArchiveMessageKind.OwnerReceipt,owner.Identity).ConfigureAwait(false)
            : await renewalTransport(request).ConfigureAwait(false);
        if (reply.Owner != owner.Identity)
            throw new CharacterAssetVersionConflictException("Archive renewal changed the exact acquired owner identity.");
        return reply.Status switch {
            ArchiveOwnerStatus.Renewed=>new(CharacterAssetLeaseRenewalStatus.Renewed,reply.LeaseUntilUtcMilliseconds??0),
            ArchiveOwnerStatus.Busy=>new(CharacterAssetLeaseRenewalStatus.Busy),
            _=>new(CharacterAssetLeaseRenewalStatus.OwnerLost)};
    }
    public void Release(long character,string token)
    {
        var owner=Require(character);
        if(owner.Identity.OwnerToken!=token) throw new CharacterAssetVersionConflictException("Archive release token changed.");
        lock (owner.RenewalGate)
        {
            owner.Releasing = true;
            if (owner.Renewal is { IsCompleted: false })
                throw new CharacterPersistenceRecoveryRequiredException("Final owner release joins its original in-flight renewal before changing PG ownership.");
        }
        PendingCold? installedRelease;
        lock (coldAdmission) installedRelease = cold.GetValueOrDefault(new(character, ArchivePersistenceCallKind.ReleaseOwner, token, false));
        if (releasedOwners.TryGetValue(character, out var released) && released.Receipt.Owner == owner.Identity)
        {
            // Confirm removes its pending slot asynchronously. The installed
            // Released evidence, rather than slot presence, owns this retry.
            if (installedRelease is not null)
                lock (installedRelease.Gate) RequireConfirmation(installedRelease);
            owners.TryRemove(character, out _); return;
        }
        ConfirmInstalledCold(character);
        foreach(var request in retained.Values.Where(x=>x.Identity.Owner.CharacterId==character))
        {
            var confirmation = confirmations.GetOrAdd(request.Identity.BatchId!, _ =>
                ConfirmAsync(request,request.Identity.ExpectedAssetVersion+1,request.Identity.LastSequence));
            if (!confirmation.IsCompleted)
                throw new CharacterPersistenceRecoveryRequiredException("Final owner release awaits its original saved-prefix confirmation.");
            confirmation.GetAwaiter().GetResult();
            confirmations.TryRemove(new KeyValuePair<string, Task>(request.Identity.BatchId!, confirmation));
            if (retained.ContainsKey(request.Identity.BatchId!))
                throw new CharacterPersistenceRecoveryRequiredException("Final owner release retains an unconfirmed saved-prefix receipt.");
        }
        if (!releasedOwners.ContainsKey(character) && releasedOwners.Count >= 1024)
            throw new CharacterAssetUnavailableException("Owner release-evidence capacity is full before release.");
        var reply = ExactCold<ArchiveOwnerRequest, ArchiveOwnerReceipt>(ArchivePersistenceCallKind.ReleaseOwner,
            new(ArchiveOwnerAction.Release,owner.Identity,owner.Version,owner.Sequence));
        if(reply.Status!=ArchiveOwnerStatus.Released) throw new CharacterAssetVersionConflictException("Archive owner release is unresolved.");
        if (reply.Owner != owner.Identity || reply.LastCommittedSequence != owner.Sequence || reply.AssetVersion != owner.Version)
            throw new CharacterAssetVersionConflictException("Archive Released evidence changed its acquired owner or committed baseline.");
        PendingCold pending;
        lock (coldAdmission) pending = cold[new(character, ArchivePersistenceCallKind.ReleaseOwner, token, false)];
        lock (pending.Gate)
        {
            if (pending.ReceiptIssuer == Guid.Empty)
                throw new InvalidDataException("Fixed release requires its actual authenticated receipt issuer.");
            releasedOwners[character] = new(reply, pending.ReceiptIssuer);
            pending.Installed = true;
            // Keep this original role head until confirmation actually settles.
            // A failed confirmation must have a retry owner after final detach,
            // rather than leaking one bounded cold slot per disconnected role.
            RequireConfirmation(pending);
        }
        owners.TryRemove(character,out _);
    }
}
