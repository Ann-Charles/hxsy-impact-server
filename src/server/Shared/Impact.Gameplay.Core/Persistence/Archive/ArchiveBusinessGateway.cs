using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

public sealed class ArchiveBusinessGateway : IArchiveBusinessGateway
{
    private readonly ArchiveClient client;
    private readonly RemoteCharacterAssetPersistence persistence;
    private BusinessDatabaseTarget? target;
    private readonly bool ownsClient;
    private readonly ArchiveBusinessJournal journal;
    public Guid GameInstanceId=>client.GameInstanceId;
    public string StorageIdentity=>"archive:"+endpoint+":"+Store;
    private readonly string endpoint;
    public ArchiveStoreKind Store {get;}
    public int PersistenceWorkers {get;}
    public int ForegroundCapacity {get;}
    public int MaximumQueued {get;}
    public ICharacterAssetPersistence CharacterPersistence=>persistence;
    public ArchiveBusinessGateway(ArchiveClient client,string endpoint,ArchiveBusinessJournal journal,int workers=4,int foreground=8,int maximumQueued=256)
    {
        this.client=client;this.endpoint=endpoint;this.journal=journal;Store=ArchiveStoreKind.Business;ownsClient=true;
        PersistenceWorkers=workers;ForegroundCapacity=foreground;MaximumQueued=maximumQueued;
        persistence=new(client,batch=>target?.GroundTreasures.AcknowledgePending(batch),(account,character)=>ConfirmLoadedRole(account,character));
    }
    private ArchiveBusinessGateway(ArchiveBusinessGateway parent,ArchiveStoreKind store)
    {
        client=parent.client;persistence=parent.persistence;endpoint=parent.endpoint;Store=store;
        journal=parent.journal;
        PersistenceWorkers=parent.PersistenceWorkers;ForegroundCapacity=parent.ForegroundCapacity;MaximumQueued=parent.MaximumQueued;
    }
    internal void Bind(BusinessDatabaseTarget value)=>target=value;
    public void PrepareSessionInitialization(long account, long character, System.Text.Json.JsonElement arguments)
    {
        if (Store != ArchiveStoreKind.Business) throw new InvalidOperationException("Cold initialization requires the business store.");
        if (target?.Assets?.TryRead(account, character, out _) == true) return;
        persistence.PrepareSessionInitialization(account, character, arguments);
    }
    public IArchiveBusinessGateway ForStore(ArchiveStoreKind store)=>store==Store?this:new ArchiveBusinessGateway(this,store);
    public void Invoke(ArchiveBusinessOperation operation,object arguments,long account=0,long character=0)
        =>Invoke<object?>(operation,arguments,account,character);
    public T Invoke<T>(ArchiveBusinessOperation operation,object arguments,long account=0,long character=0)
    {
        BusinessDatabase.RequireNoMemoryIO();
        var read=ArchiveBusinessPolicy.IsRead(operation);
        var changesAssets=!read && ArchiveBusinessPolicy.ChangesRoleAssets(operation);
        using var reservation=changesAssets && character>0 ? target?.Assets?.EnterTransaction(character) : null;
        var baseline=changesAssets && character>0 ? target?.Assets?.CaptureArchiveBaseline(account,character) : null;
        var participant=baseline?.Owner??(!read && character>0?target?.Assets?.CaptureArchiveOwner(account,character):null);
        var call=new ArchiveBusinessCall(operation,Store,ArchiveDomainJson.Encode(arguments),Guid.NewGuid(),"",participant is null?[]:[participant])
            {ProducerGameInstanceId=client.GameInstanceId,AccountId=account,CharacterId=character,Baselines=baseline is null?[]:[baseline]};
        call=call with {CanonicalPayloadHash=ArchiveBusinessPolicy.Hash(call)};
        var previous=!read?journal.TryGet(Store,account,character,operation):null;
        if(previous?.Mode==ArchiveBusinessCallMode.Confirm)
        {
            ConfirmApplied(previous);
            if(journal.TryGet(Store,account,character,operation) is not null)
                throw new CharacterAssetUnavailableException("A prior applied result still awaits Archive confirmation.");
            previous=null;
        }
        if(previous is not null)
        {
            if(!ArchiveJson.Canonicalize(previous.Arguments).AsSpan().SequenceEqual(ArchiveJson.Canonicalize(call.Arguments)))
                throw new CharacterAssetUnavailableException("A different fixed request remains unresolved in this role scope.");
            call=previous;
        }
        if(!read)journal.Add(call);
        var confirmRejected = changesAssets ? target?.Assets?.TrackStrictArchiveCall(character,call.OperationId) : null;
        ArchiveBusinessResult result;
        try
        {
            result=Send(previous is null?call:call with {Mode=ArchiveBusinessCallMode.Resolve});
            if(previous is not null && result.Status==ArchiveBusinessStatus.Read) result=Send(call);
        }
        catch(ArchiveTransportUnavailableException)
        {
            // The same operation/hash is resolved at its PG serial point. A
            // lost response never generates a fresh purchase or random result.
            result=Send(call with {Mode=ArchiveBusinessCallMode.Resolve});
            if(result.Status==ArchiveBusinessStatus.Read)
                result=Send(call);
        }
        RequireResult(call,result);
        if(result.Status is ArchiveBusinessStatus.Conflict)
            throw new CharacterAssetVersionConflictException("Archive business owner/version changed.");
        if(result.Status is ArchiveBusinessStatus.CommitUnknown or ArchiveBusinessStatus.Processing)
            throw new CharacterAssetUnavailableException("Archive business completion remains unresolved; retain original operation.");
        if(result.Status==ArchiveBusinessStatus.Rejected)
        {
            confirmRejected?.Invoke();
            journal.Remove(call);
            if(call.Operation==ArchiveBusinessOperation.AccountBankTransferPrepared)
                throw new AccountBankRejectedException("Archive rejected account bank transfer: "+result.FailureKind);
            if(result.FailureKind==nameof(EidolonOperationException) && Enum.TryParse<EidolonError>(result.Diagnostic,out var error))
                throw new EidolonOperationException(error);
            if(result.FailureKind==nameof(InventoryOperationException) && Enum.TryParse<InventoryError>(result.Diagnostic,out var inventoryError))
                throw new InventoryOperationException(inventoryError);
            if(result.FailureKind==nameof(GuildOperationException) && Enum.TryParse<GuildError>(result.Diagnostic,out var guildError))
                throw new GuildOperationException(guildError);
            if(result.FailureKind==nameof(PlayerMailOperationException) && Enum.TryParse<PlayerMailError>(result.Diagnostic,out var mailError))
                throw new PlayerMailOperationException(mailError);
            if(result.FailureKind==nameof(ArgumentException))throw new ArgumentException("Archive business values failed validation.");
            if(result.FailureKind==nameof(InvalidOperationException))throw new InvalidOperationException("Archive business revision/state changed; refresh before retry.");
            throw new InvalidDataException("Archive business operation rejected: "+result.FailureKind);
        }
        if(read ? result.Status!=ArchiveBusinessStatus.Read : result.Status!=ArchiveBusinessStatus.Committed)
            throw new InvalidDataException("Archive result does not match the read/commit contract.");
        var value=ArchiveDomainJson.Decode<T>(result.Value);
        // Inventory-only results carry their exact committed watermark. Apply
        // under the original drained reservation before acknowledging the root.
        // Historical/other asset receipts retain the existing cold recovery path.
        if(!read)
        {
            if(!changesAssets || target?.Assets?.TryInstallStrictInventoryCommit(call,result,value)==true)
            {journal.MarkApplied(call);ConfirmApplied(call);}
        }
        return value;
    }
    public void RequireResolvedRoleOperations(long account,long character,
        ArchiveBusinessOperation? resumingOperation=null)
    {
        // A retry may retain its own original fixed root. Invoke still compares
        // the exact arguments before resolving it; all other kinds block entry.
        if(journal.GetForCharacter(Store,account,character).Any(call=>call.Operation!=resumingOperation))
            throw new CharacterAssetUnavailableException("Entry cleanup retains an unresolved strict Archive business root.");
    }
    public void ClearFailedSessionOperations(long account,long character)
    {
        BusinessDatabase.RequireNoMemoryIO();
        if(account<=0 || character<=0)throw new ArgumentOutOfRangeException(nameof(character));
        foreach(var call in journal.GetForCharacter(Store,account,character))
        {
            // An applied result only needs its original confirmation. An
            // unapplied root is retired under Archive's operation serial lock:
            // a durable committed receipt always wins over cancellation.
            if(call.Mode==ArchiveBusinessCallMode.Confirm)
            {ConfirmApplied(call);continue;}
            var result=Send(call with {Mode=ArchiveBusinessCallMode.RejectUncommitted});
            RequireResult(call,result);
            if(result.Status==ArchiveBusinessStatus.Rejected)
            {
                journal.Remove(call);
                Console.WriteLine($"Archive failed session root cleared: character={character}; operation={call.Operation}; root={call.OperationId:N}.");
            }
            // Never discard a committed but not yet installed baseline, nor
            // interpret a missing/unknown transport result as a rejection.
        }
    }
    private static void RequireResult(ArchiveBusinessCall call,ArchiveBusinessResult result)
    {
        if(result.Operation!=call.Operation || result.OperationId!=call.OperationId
            || result.CanonicalPayloadHash!=call.CanonicalPayloadHash)
            throw new InvalidDataException("Archive business completion changed retained identity.");
    }
    internal void ConfirmLoadedRole(long account,long character)
    {
        foreach(var call in journal.GetForCharacter(Store,account,character))
        {
            try
            {
                var resolution=Send(call with {Mode=ArchiveBusinessCallMode.Resolve});
                RequireResult(call,resolution);
                if(resolution.Status==ArchiveBusinessStatus.Committed)
                {journal.MarkApplied(call);ConfirmApplied(call);}
                else if(resolution.Status==ArchiveBusinessStatus.Rejected)
                    journal.Remove(call);
                else if(resolution.Status==ArchiveBusinessStatus.Read)
                {
                    var current=target?.Assets?.CaptureArchiveOwner(account,character);
                    if(current is not null && (call.Participants.Length==0 || call.ProducerGameInstanceId!=client.GameInstanceId
                        || call.Participants.Any(p=>p.CharacterId==character && (p.OwnerEpoch!=current.OwnerEpoch || p.OwnerToken!=current.OwnerToken))))
                        journal.Remove(call); // Actual new owner fenced every original queued mutation.
                }
            }
            catch{ /* Keep unresolved roots; a new operation cannot overwrite this scope. */ }
        }
    }
    private void ConfirmApplied(ArchiveBusinessCall call)
    {
        try
        {
            if(ArchiveBusinessPolicy.IsRead(call.Operation))return;
            var confirmed=Send(call with {Mode=ArchiveBusinessCallMode.Confirm});
            RequireResult(call,confirmed);
            if(confirmed.Status==ArchiveBusinessStatus.Committed)journal.Remove(call);
        }
        catch{ /* Retained encrypted root and Archive receipt survive this lost confirmation. */ }
    }
    private ArchiveBusinessResult Send(ArchiveBusinessCall call)
    {
        try
        {
            var wire=call.Mode is ArchiveBusinessCallMode.Execute or ArchiveBusinessCallMode.RejectUncommitted?call:call with {
                Arguments=ArchiveJson.ToElement(new { }),Baselines=[]};
            return client.CallAsync<ArchiveBusinessCall,ArchiveBusinessResult>(
                ArchiveMessageKind.TypedOperation,wire,ArchiveMessageKind.RpcResult,call.Participants.FirstOrDefault()).GetAwaiter().GetResult();
        }
        catch(ArchiveRemoteFailureException e) when(e.Code==ArchiveFailureCode.Conflict)
        {throw new CharacterAssetVersionConflictException("Archive operation participant/hash conflict.");}
        catch(ArchiveRemoteFailureException e) when(e.Code is ArchiveFailureCode.InvalidRequest or ArchiveFailureCode.Incompatible or ArchiveFailureCode.Unsupported or ArchiveFailureCode.Unauthorized)
        {throw new InvalidDataException("Archive operation rejected: "+e.Code);}
    }
    public async ValueTask DisposeAsync(){if(ownsClient) await client.DisposeAsync();}
}

public static class ArchiveBusinessPolicy
{
    public static bool ChangesRoleAssets(ArchiveBusinessOperation operation)=>operation is
        ArchiveBusinessOperation.ProfileLoad or ArchiveBusinessOperation.CharacterSecondaryClass or ArchiveBusinessOperation.InventoryInitialize
        or ArchiveBusinessOperation.InventoryEnsureContainer or ArchiveBusinessOperation.InventoryRepairDurability
        or ArchiveBusinessOperation.MallClaimPrepared or ArchiveBusinessOperation.EidolonAcquirePrepared
        or ArchiveBusinessOperation.EidolonWashPrepared or ArchiveBusinessOperation.EidolonFinishWash or ArchiveBusinessOperation.GmGrantPrepared
        or ArchiveBusinessOperation.HotbarSave or ArchiveBusinessOperation.CurrencySet or ArchiveBusinessOperation.GuildCurrencySnapshot
        or ArchiveBusinessOperation.PersistentItemEffectsSave or ArchiveBusinessOperation.SceneEffectTransitions
        or ArchiveBusinessOperation.AccountBankTransferPrepared or ArchiveBusinessOperation.AccountCardLearn or ArchiveBusinessOperation.AccountCardEdit
        or ArchiveBusinessOperation.GuardianChange or ArchiveBusinessOperation.GuildCreate or ArchiveBusinessOperation.PlayerMailImport
        or ArchiveBusinessOperation.GuildUpdate or ArchiveBusinessOperation.PlayerMailSend or ArchiveBusinessOperation.PlayerMailClaim;
    public static bool IsRead(ArchiveBusinessOperation operation)=>operation is ArchiveBusinessOperation.PlayerMailPending or
        ArchiveBusinessOperation.AccountAuthenticate or ArchiveBusinessOperation.CharacterList or ArchiveBusinessOperation.CharacterNameExists
        or ArchiveBusinessOperation.CharacterListProgress or ArchiveBusinessOperation.InventoryLoad or ArchiveBusinessOperation.LocationLoad
        or ArchiveBusinessOperation.RuntimeConfigurationRead or ArchiveBusinessOperation.MallConfigurationRead or ArchiveBusinessOperation.MallCatalogRead
        or ArchiveBusinessOperation.MallArchiveRead or ArchiveBusinessOperation.MallHistoryRead or ArchiveBusinessOperation.MallLimitsRead
        or ArchiveBusinessOperation.MallPending or ArchiveBusinessOperation.GroundRead or ArchiveBusinessOperation.SceneEffectsRead
        or ArchiveBusinessOperation.ProducedEventsRead or ArchiveBusinessOperation.GmAccountList or ArchiveBusinessOperation.GmCharacterList
        or ArchiveBusinessOperation.GmCharacterDetail or ArchiveBusinessOperation.GmGrantReplay or ArchiveBusinessOperation.GmGrantHistory
        or ArchiveBusinessOperation.QuestRead or ArchiveBusinessOperation.QuestActiveRead or ArchiveBusinessOperation.QuestFactsRead
        or ArchiveBusinessOperation.QuestObjectivesRead or ArchiveBusinessOperation.QuestEventRead or ArchiveBusinessOperation.CharacterBuffRead
        or ArchiveBusinessOperation.HotbarRead or ArchiveBusinessOperation.CurrencyRead
        or ArchiveBusinessOperation.MallAccountCatalog or ArchiveBusinessOperation.EidolonRead
        or ArchiveBusinessOperation.GroundExpiryCandidates or ArchiveBusinessOperation.QuestInventoryGoalsRead or ArchiveBusinessOperation.QuestItemTransfersRead
        or ArchiveBusinessOperation.GmQuestRetestPreview or ArchiveBusinessOperation.GmOfflineMapMovePreview
        or ArchiveBusinessOperation.AccountBankRead or ArchiveBusinessOperation.AccountCardRead or ArchiveBusinessOperation.GuardianRead or ArchiveBusinessOperation.GuildRead;
    public static string Hash(ArchiveBusinessCall call)=>Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(
        ArchiveJson.ToElement(call with {CanonicalPayloadHash="",Mode=ArchiveBusinessCallMode.Execute})))).ToLowerInvariant();
}
