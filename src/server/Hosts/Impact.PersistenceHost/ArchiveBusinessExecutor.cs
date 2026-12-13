using System.Text;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Domain;
using Impact.Service.Contracts;

namespace Impact.PersistenceHost;

internal sealed class ArchiveBusinessExecutor(BusinessDatabaseTarget business,BusinessDatabaseTarget mall,
    ServerRuntimeConfiguration? configurationSnapshot=null,ItemMallManagementStore? mallSnapshot=null)
{
    internal Task<ArchiveEnvelope> ExecuteAsync(ArchiveEnvelope envelope,CancellationToken cancellationToken)
    {
        var call=ArchiveJson.Deserialize<ArchiveBusinessCall>(envelope.Payload);
        if(!Enum.IsDefined(call.Operation) || !Enum.IsDefined(call.Store) || !Enum.IsDefined(call.Mode)
            || call.OperationId==Guid.Empty || call.ProducerGameInstanceId==Guid.Empty || call.PayloadSchemaVersion!=ArchiveProtocol.CurrentPayloadSchemaVersion
            || call.Participants is null || call.Baselines is null || call.Participants.Length>16
            || call.AccountId<0 || call.CharacterId<0)
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,"Invalid closed business identity.");
        ArchiveValidation.RequireSha256(call.CanonicalPayloadHash);
        if(call.Mode is ArchiveBusinessCallMode.Execute or ArchiveBusinessCallMode.RejectUncommitted)
        {
            if(call.ProducerGameInstanceId!=envelope.GameInstanceId && envelope.RecoveryGameInstanceId!=envelope.GameInstanceId)
                throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"Recovered fixed business roots require their explicit authenticated recovery caller.");
            ArchiveRequestHash.RequireSameHash(call.OperationId.ToString(),ArchiveBusinessPolicy.Hash(call),call.CanonicalPayloadHash);
        }
        return ExecuteCore(envelope,call);
    }

    internal Task<ArchiveEnvelope> ExecuteServiceAccountAsync(ArchiveEnvelope carrier,
        ArchiveServiceAccountCall service,ServiceInstanceIdentity authenticatedSource,ServiceInstanceIdentity target)
    {
        authenticatedSource.RequireKind(ServiceKind.Login);target.RequireKind(ServiceKind.Archive);
        service.Validate(service.Mode==ArchiveBusinessCallMode.Execute);
        if(service.OriginalProducer.DeploymentId!=authenticatedSource.DeploymentId)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"A Login root may only be recovered by its authenticated deployment.");
        if(service.Mode==ArchiveBusinessCallMode.Execute)
            ArchiveRequestHash.RequireSameHash(service.OperationId.ToString(),ArchiveServiceAccountHash.Compute(service),service.CanonicalPayloadHash);
        var call=new ArchiveBusinessCall(service.Operation,ArchiveStoreKind.Business,service.Arguments,
            service.OperationId,service.CanonicalPayloadHash,[])
        {ProducerGameInstanceId=service.OriginalProducer.InstanceId,Mode=service.Mode};
        // This internal scheduling carrier never authenticates a Game. The old
        // producer column stores the actual Login instance; its explicit role,
        // deployment and source build are retained as redacted receipt metadata.
        return ExecuteCore(carrier,call,service);
    }

    private Task<ArchiveEnvelope> ExecuteCore(ArchiveEnvelope envelope,ArchiveBusinessCall call,
        ArchiveServiceAccountCall? service=null)
    {
        var target=call.Store==ArchiveStoreKind.Business?business:mall;
        var read=service is null && ArchiveBusinessPolicy.IsRead(call.Operation) && call.Mode==ArchiveBusinessCallMode.Execute;
        using var db=BusinessDatabase.Open(target,readOnly:read);using var tx=db.BeginTransaction(readOnly:read);
        if(!read)
        {
            // Stable-operation serialization is also used by Resolve: absence
            // cannot authorize replay while its original transaction can commit.
            using var serial=db.CreateCommand();serial.Transaction=tx;
            serial.CommandText="SELECT pg_advisory_xact_lock(@key);";
            serial.Parameters.AddWithValue("@key",BitConverter.ToInt64(call.OperationId.ToByteArray()));serial.ExecuteScalar();
            if(ReadResult(db,tx,call,service) is { } stored)
            {
                if(call.Mode==ArchiveBusinessCallMode.Confirm)
                {
                    using var confirm=db.CreateCommand();confirm.Transaction=tx;
                    confirm.CommandText="UPDATE archive_business_operations SET confirmed_utc_ms=coalesce(confirmed_utc_ms,@now) WHERE operation_id=@id;";
                    confirm.Parameters.AddWithValue("@id",call.OperationId);confirm.Parameters.AddWithValue("@now",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());confirm.ExecuteNonQuery();
                }
                tx.Commit();
                if(stored.Status==ArchiveBusinessStatus.Committed && call.Mode!=ArchiveBusinessCallMode.Confirm) PublishOperatingSnapshot(call.Operation);
                return Task.FromResult(Response(envelope,stored));
            }
            if(call.Mode==ArchiveBusinessCallMode.RejectUncommitted)
            {
                if(service is not null || call.Store!=ArchiveStoreKind.Business || call.AccountId<=0 || call.CharacterId<=0
                    || ArchiveBusinessPolicy.IsRead(call.Operation))
                    throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,"Session cleanup requires a fixed character business mutation.");
                BusinessDatabase.RequireOwner(db,tx,call.AccountId,call.CharacterId);
                // The same lock serializes Execute and this terminal refusal.
                // No committed receipt exists and a delayed Execute must see
                // this tombstone rather than apply the old request later.
                var rejected=Result(call,ArchiveBusinessStatus.Rejected,null)
                    with {FailureKind="SessionUncommitted",Diagnostic="Original operation retired before session initialization."};
                WriteResult(db,tx,call,rejected,service);
                tx.Commit();return Task.FromResult(Response(envelope,rejected));
            }
            if(call.Mode!=ArchiveBusinessCallMode.Execute)
            {tx.Commit();return Task.FromResult(Response(envelope,Result(call,ArchiveBusinessStatus.Read,null)));}
            if(service is not null)
            {
                using var scope=db.CreateCommand();scope.Transaction=tx;
                scope.CommandText="SELECT pg_advisory_xact_lock(@key);";
                scope.Parameters.AddWithValue("@key",BitConverter.ToInt64(Convert.FromHexString(service.ScopeHash))|long.MinValue);
                scope.ExecuteScalar();
            }
            if(call.AccountId>0 && UsesAccountLock(call.Operation))
                BusinessDatabase.RequireAccount(db,tx,call.AccountId);
            foreach(var owner in call.Participants.OrderBy(p=>p.CharacterId))
            {
                if(call.Store!=ArchiveStoreKind.Business || owner.AccountId!=call.AccountId || owner.CharacterId!=call.CharacterId)
                    throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,"Undeclared cross-owner business operation.");
                BusinessDatabase.RequireOwner(db,tx,owner.AccountId,owner.CharacterId);
                RequireFence(db,tx,call,call.ProducerGameInstanceId,owner);
                // The SQL trigger needs the same verified capability on this
                // physical transaction; checking the fence alone does not install it.
                PostgresCharacterAssetPersistence.Authorize(db,tx,owner.CharacterId,owner.OwnerToken);
            }
            if(call.CharacterId>0 && call.Participants.Length==0)
            {
                BusinessDatabase.RequireOwner(db,tx,call.AccountId,call.CharacterId);
                using var live=db.CreateCommand();live.Transaction=tx;
                live.CommandText="SELECT owner_token FROM character_asset_state WHERE character_id=@character AND owner_lease_until_utc_ms>@now AND owner_token IS NOT NULL FOR UPDATE;";
                live.Parameters.AddWithValue("@character",call.CharacterId);live.Parameters.AddWithValue("@now",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if(live.ExecuteScalar() is not null) throw new ArchiveProtocolException(ArchiveFailureCode.Conflict,"An online role mutation requires its common drained reservation.");
            }
        }
        if(!read && service is null) BusinessSavepoint(db,tx,"SAVEPOINT archive_business_execute;");
        object? value;
        try
        {using(ArchiveBusinessUnitOfWork.Enter(db,tx))
        {
            if((call.Operation is ArchiveBusinessOperation.RuntimeConfigurationRead or ArchiveBusinessOperation.MallCatalogRead)
                && (call.Arguments.ValueKind!=JsonValueKind.Object || call.Arguments.EnumerateObject().Any()))
                throw new ArgumentException("Operating snapshot reads require empty closed arguments.");
            if(call.Operation==ArchiveBusinessOperation.RuntimeConfigurationRead && configurationSnapshot is not null)
                value=configurationSnapshot.Current;
            else if(call.Operation==ArchiveBusinessOperation.MallCatalogRead && mallSnapshot is not null)
                value=mallSnapshot.Snapshot();
            else if(!ArchiveCharacterOperations.TryExecute(call.Operation,target,call.Arguments,call.AccountId,call.CharacterId,out value)
                && !ArchiveAssetBusinessOperations.TryExecute(call.Operation,target,call.Arguments,call.AccountId,call.CharacterId,out value)
                && !ArchiveManagementOperations.TryExecute(call.Operation,target,call.Arguments,call.AccountId,call.CharacterId,out value))
                throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported,"Closed business operation is not installed.");
        }}
        catch(PlayerMailOperationException error)
        {
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=nameof(PlayerMailOperationException),Diagnostic=error.Error.ToString()});
        }
        catch(GuildOperationException error)
        {
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=nameof(GuildOperationException),Diagnostic=error.Error.ToString()});
        }
        catch(EidolonOperationException error)
        {
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=nameof(EidolonOperationException),Diagnostic=error.Error.ToString()});
        }
        catch(InventoryOperationException error)
        {
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=nameof(InventoryOperationException),Diagnostic=error.Error.ToString()});
        }
        catch(PostgresDatabaseException error) when(error.Kind==PostgresFailureKind.Rejected)
        {
            // Only a completed rollback proves no effect. Connection loss and
            // commit-unknown still retain their original recovery root.
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=nameof(PostgresDatabaseException)});
        }
        catch(Exception error) when(error is ArgumentException or InvalidDataException or InvalidOperationException or JsonException or OverflowException)
        {
            return Reject(Result(call,ArchiveBusinessStatus.Rejected,null)
                with {FailureKind=error.GetType().Name});
        }
        ArchiveInventoryCommit? inventoryCommit=null;
        if(!read && call.Participants.Length>0 && ArchiveBusinessPolicy.ChangesRoleAssets(call.Operation))
        {
            foreach(var owner in call.Participants)
            {
                using var version=db.CreateCommand();version.Transaction=tx;
                version.CommandText="UPDATE character_asset_state SET asset_version=asset_version+1 WHERE character_id=@character RETURNING asset_version,archive_saved_sequence;";
                version.Parameters.AddWithValue("@character",owner.CharacterId);
                using var row=version.ExecuteReader();
                if(!row.Read())throw new InvalidDataException("Committed business operation lost its asset watermark.");
                if(ArchiveInventoryCommitValues.Supports(call.Operation))
                    inventoryCommit=ArchiveInventoryCommitValues.Create(call,value,row.GetInt64(0),row.GetInt64(1));
            }
        }
        var result=Result(call,read?ArchiveBusinessStatus.Read:ArchiveBusinessStatus.Committed,value)
            with {InventoryCommit=inventoryCommit};
        if(!read) WriteResult(db,tx,call,result,service);
        tx.Commit();
        if(!read) PublishOperatingSnapshot(call.Operation);
        return Task.FromResult(Response(envelope,result));

        Task<ArchiveEnvelope> Reject(ArchiveBusinessResult rejected)
        {
            if(read || service is not null) tx.Rollback();
            else
            {
                // Roll back all business effects while retaining the operation
                // lock. Persist the refusal before responding, so lost replies
                // and future logins cannot turn a failed request into a retry.
                BusinessSavepoint(db,tx,"ROLLBACK TO SAVEPOINT archive_business_execute;");
                BusinessSavepoint(db,tx,"RELEASE SAVEPOINT archive_business_execute;");
                WriteResult(db,tx,call,rejected,service);
                tx.Commit();
            }
            return Task.FromResult(Response(envelope,rejected));
        }
    }
    private void PublishOperatingSnapshot(ArchiveBusinessOperation operation)
    {
        try
        {
            if(operation is ArchiveBusinessOperation.RuntimeConfigurationUpdate or ArchiveBusinessOperation.RuntimeLegacyMallImport
                or ArchiveBusinessOperation.StrengtheningConfigurationUpdate) configurationSnapshot?.Reload();
            if(operation is ArchiveBusinessOperation.MallTreeUpdate or ArchiveBusinessOperation.MallActivitiesUpdate
                or ArchiveBusinessOperation.MallProductSave or ArchiveBusinessOperation.MallProductDelete
                or ArchiveBusinessOperation.MallCatalogImport or ArchiveBusinessOperation.MallArchivedActivitiesImport) mallSnapshot?.Reload();
        }
        catch(Exception error) when(StorageFailure.IsDatabase(error) || error is IOException or InvalidDataException
            or JsonException or OverflowException or ArgumentException)
        { Console.Error.WriteLine("Operating snapshot publication unconfirmed after committed operation="+operation+"; error="+error.GetType().Name+"; retain receipt and use explicit reload."); }
    }
    private static void BusinessSavepoint(BusinessConnection db,BusinessTransaction tx,string sql)
    {
        using var command=db.CreateCommand();command.Transaction=tx;command.CommandText=sql;command.ExecuteNonQuery();
    }
    private static void WriteResult(BusinessConnection db,BusinessTransaction tx,ArchiveBusinessCall call,
        ArchiveBusinessResult result,ArchiveServiceAccountCall? service)
    {
        using var receipt=db.CreateCommand();receipt.Transaction=tx;
        receipt.CommandText="INSERT INTO archive_business_operations(operation_id,operation_kind,payload_sha256,request_json,result_json,producer_game_instance_id,committed_utc_ms) VALUES(@id,@kind,@hash,@request::jsonb,@result::jsonb,@game,@now);";
        receipt.Parameters.AddWithValue("@id",call.OperationId);receipt.Parameters.AddWithValue("@kind",call.Operation.ToString());receipt.Parameters.AddWithValue("@hash",call.CanonicalPayloadHash);
        var metadata=service is null?ArchiveJson.ToElement(call with {Arguments=ArchiveJson.ToElement(new {redacted=true})})
            :ArchiveJson.ToElement(service with {Arguments=ArchiveJson.ToElement(new {redacted=true})});
        receipt.Parameters.AddWithValue("@request",metadata.GetRawText());receipt.Parameters.AddWithValue("@result",ArchiveJson.ToElement(result).GetRawText());
        receipt.Parameters.AddWithValue("@game",call.ProducerGameInstanceId);receipt.Parameters.AddWithValue("@now",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());receipt.ExecuteNonQuery();
    }
    private static void RequireFence(BusinessConnection db,BusinessTransaction tx,ArchiveBusinessCall call,Guid game,ArchiveOwnerIdentity owner)
    {
        var changesAssets=ArchiveBusinessPolicy.ChangesRoleAssets(call.Operation);
        var baseline=call.Baselines.SingleOrDefault(b=>b.Owner==owner);
        if(changesAssets && baseline is null)throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,"Participant baseline is missing.");
        using var command=db.CreateCommand();command.Transaction=tx;
        command.CommandText="SELECT asset_version,owner_epoch,owner_token,owner_game_instance_id,archive_saved_sequence,owner_lease_until_utc_ms FROM character_asset_state WHERE character_id=@character FOR UPDATE;";
        command.Parameters.AddWithValue("@character",owner.CharacterId);using var row=command.ExecuteReader();
        if(!row.Read() || changesAssets && (row.GetInt64(0)!=baseline!.AssetVersion || row.GetInt64(4)!=baseline.SavedSequence)
            || row.GetInt64(1)!=owner.OwnerEpoch || row.IsDBNull(2) || row.GetString(2)!=owner.OwnerToken
            || row.IsDBNull(3) || row.GetFieldValue<Guid>(3)!=game || row.GetInt64(5)<=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
            throw new ArchiveProtocolException(ArchiveFailureCode.Conflict,"Archive business participant lost its owner/version/saved-prefix fence.");
    }
    private static ArchiveBusinessResult? ReadResult(BusinessConnection db,BusinessTransaction tx,ArchiveBusinessCall call,
        ArchiveServiceAccountCall? service)
    {
        using var command=db.CreateCommand();command.Transaction=tx;
        command.CommandText="SELECT payload_sha256,result_json::text,request_json::text,producer_game_instance_id FROM archive_business_operations WHERE operation_id=@id;";command.Parameters.AddWithValue("@id",call.OperationId);
        using var row=command.ExecuteReader();if(!row.Read())return null;
        ArchiveRequestHash.RequireSameHash(call.OperationId.ToString(),row.GetString(0),call.CanonicalPayloadHash);
        var metadata=ArchiveJson.Parse(Encoding.UTF8.GetBytes(row.GetString(2)));
        var serviceReceipt=metadata.TryGetProperty("originalProducer",out _);
        if(serviceReceipt!=(service is not null))
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"A receipt belongs to a different authenticated service contract.");
        if(service is not null)
        {
            var original=ArchiveJson.Deserialize<ArchiveServiceAccountCall>(metadata);
            if(original.Operation!=service.Operation || original.OriginalProducer!=service.OriginalProducer
                || original.SourceBuildHash!=service.SourceBuildHash || original.ScopeHash!=service.ScopeHash
                || original.PayloadSchemaVersion!=service.PayloadSchemaVersion
                || row.GetFieldValue<Guid>(3)!=service.OriginalProducer.InstanceId)
                throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"Login recovery changed its original producer, build or account scope.");
        }
        return ArchiveJson.Deserialize<ArchiveBusinessResult>(ArchiveJson.Parse(Encoding.UTF8.GetBytes(row.GetString(1))));
    }
    private static bool UsesAccountLock(ArchiveBusinessOperation operation)=>operation is
        ArchiveBusinessOperation.MallPurchase or ArchiveBusinessOperation.MallClaimPrepared or ArchiveBusinessOperation.MallBalance
        or ArchiveBusinessOperation.CharacterCreate or ArchiveBusinessOperation.CharacterDelete or ArchiveBusinessOperation.EidolonAcquirePrepared or ArchiveBusinessOperation.EidolonTeam
        or ArchiveBusinessOperation.EidolonSummon or ArchiveBusinessOperation.EidolonRecall or ArchiveBusinessOperation.EidolonRenew
        or ArchiveBusinessOperation.EidolonWashPrepared or ArchiveBusinessOperation.EidolonFinishWash or ArchiveBusinessOperation.EidolonRelease;
    private static ArchiveBusinessResult Result(ArchiveBusinessCall call,ArchiveBusinessStatus status,object? value)
        =>new(call.Operation,call.OperationId,call.CanonicalPayloadHash,status,ArchiveDomainJson.Encode(value));
    private static ArchiveEnvelope Response(ArchiveEnvelope request,ArchiveBusinessResult result)
        =>request with {Kind=ArchiveMessageKind.RpcResult,Payload=ArchiveJson.ToElement(result)};
}
