using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.PersistenceHost;

internal sealed class ArchiveAccountRpcHandler(ArchivePersistenceDispatcher dispatcher,
    ServiceInstanceIdentity identity,ArchiveAccountRpcConfiguration policy):IServiceRpcHandler
{
    public async ValueTask<JsonElement> HandleAsync(ServiceRpcRequestContext context,ServiceRpcOperation operation,
        Guid requestId,JsonElement arguments,CancellationToken acceptedLifetime)
    {
        context.Source.RequireKind(ServiceKind.Login);context.Target.RequireKind(ServiceKind.Archive);
        if(context.Target!=identity
            || !policy.AllowedLoginPeers.Any(peer=>peer.Kind==context.Source.Kind
                && peer.DeploymentId==context.Source.DeploymentId
                && (!peer.InstanceId.HasValue || peer.InstanceId==context.Source.InstanceId)
                && peer.BuildHash==context.SourceBuildHash))
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"This real service source is not authorized for the closed Archive account operation.");
        if(operation==ServiceRpcOperation.BusinessHealth)
        {
            var state=dispatcher.State;
            return ArchiveJson.ToElement(new ServiceBusinessHealthResult(identity,
                state.PersistenceReady && state.AdmitsNewWork,state.ReadinessReason));
        }
        if(operation!=ServiceRpcOperation.ArchiveAccountOperation)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unsupported,"This Login endpoint permits only closed account operations and memory readiness observation.");
        if(arguments.ValueKind!=JsonValueKind.Object || new[]{"operation","originalProducer","sourceBuildHash",
            "scopeHash","operationId","canonicalPayloadHash","arguments","mode","payloadSchemaVersion"}
            .Any(name=>!arguments.TryGetProperty(name,out _)))
            throw new ArchiveProtocolException(ArchiveFailureCode.InvalidRequest,"The Login account call omitted a required fixed field.");
        var call=ArchiveJson.Deserialize<ArchiveServiceAccountCall>(arguments);
        call.Validate(call.Mode==ArchiveBusinessCallMode.Execute);
        if(call.OriginalProducer.DeploymentId!=context.Source.DeploymentId
            || call.OriginalProducer==context.Source && call.SourceBuildHash!=context.SourceBuildHash)
            throw new ArchiveProtocolException(ArchiveFailureCode.Unauthorized,"The original Login producer/build changed its authenticated source.");
        if(call.Mode==ArchiveBusinessCallMode.Execute)
            ArchiveRequestHash.RequireSameHash(call.OperationId.ToString(),ArchiveServiceAccountHash.Compute(call),call.CanonicalPayloadHash);
        var completed=new TaskCompletionSource<ArchiveEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!dispatcher.TryDispatchServiceAccount(call,context.Source,context.Target,response=>
            {completed.TrySetResult(response);return ValueTask.CompletedTask;},out var failure))
            return ArchiveJson.ToElement(new ArchiveBusinessResult(call.Operation,call.OperationId,
                call.CanonicalPayloadHash,ArchiveBusinessStatus.Rejected,ArchiveJson.ToElement<object?>(null),
                failure?.Code.ToString(),failure?.Diagnostic));
        // Acceptance owns the PG attempt and result. A disconnected observer
        // cannot cancel it, change operation ID or route back to local PG.
        var result=await completed.Task.ConfigureAwait(false);
        if(result.Kind==ArchiveMessageKind.RpcResult)return result.Payload;
        return ArchiveJson.ToElement(new ArchiveBusinessResult(call.Operation,call.OperationId,
            call.CanonicalPayloadHash,ArchiveBusinessStatus.CommitUnknown,ArchiveJson.ToElement<object?>(null),
            "CommitUnknown","Resolve the original Login account root before a different operation."));
    }
}
