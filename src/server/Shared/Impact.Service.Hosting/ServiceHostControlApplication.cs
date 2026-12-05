using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Service.Hosting;

internal sealed class ServiceHostControlApplication(ServiceHostContext context, ServiceLifecycleCoordinator lifecycle,
    IServiceApplication application)
    : IServiceControlApplication
{
    public ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
        => application is IServiceManagementApplication management
            ? management.ManageAsync(request) : throw new ServiceControlException("This role has no operator business capability.");
    private readonly object gate = new();
    private ServiceDrainIdentity? root;
    public ServiceHealthSnapshot GetHealth() => lifecycle.GetHealth();

    public async ValueTask<ServiceDrainStatus> BeginDrainAsync(ServiceDrainIdentity drain, CancellationToken applicationLifetime)
    {
        if (drain.Target != context.Identity) return Rejected(drain.OperationId, "The drain targets another process instance.");
        lock (gate)
        {
            if (root is not null && root != drain)
                return Rejected(drain.OperationId, "Another original drain root is retained; resolve that root instead.");
            root ??= drain;
        }
        try { await lifecycle.BeginDrainAsync(drain.OperationId); }
        catch (InvalidDataException)
        {
            lock (gate)
                if (root == drain && lifecycle.DrainId != drain.OperationId) root = null;
            return Rejected(drain.OperationId, "A different or already quiesced host lifecycle operation is retained.");
        }
        return ResolveDrain(drain.OperationId);
    }

    public ServiceDrainStatus ResolveDrain(Guid operationId)
    {
        ServiceDrainIdentity? retained;
        lock (gate) retained = root;
        if (retained is null || retained.OperationId != operationId)
            return new(operationId, context.Identity, ServiceDrainPhase.Unknown, null, 0, 0, "No original management drain with this identity was admitted.");
        var result = lifecycle.Resolve(operationId);
        var stage = lifecycle.Stage;
        var phase = stage switch
        {
            HostLifecycleStage.Drained => ServiceDrainPhase.Drained,
            HostLifecycleStage.Quiesced or HostLifecycleStage.Stopped => ServiceDrainPhase.Quiesced,
            HostLifecycleStage.RecoveryRequired => ServiceDrainPhase.RecoveryRequired,
            _ => ServiceDrainPhase.Draining
        };
        return new(operationId, context.Identity, phase, retained,
            phase == ServiceDrainPhase.Draining ? 1 : 0,
            phase == ServiceDrainPhase.RecoveryRequired ? Math.Max(1, result.UnresolvedOperations) : 0,
            phase == ServiceDrainPhase.Quiesced ? "The original application stop has actually completed." : result.Diagnostic);
    }

    public async ValueTask<ServiceDrainStatus> QuiesceAsync(Guid operationId, CancellationToken applicationLifetime)
    {
        ServiceDrainIdentity? retained;
        lock (gate) retained = root;
        if (retained is null || retained.OperationId != operationId)
            return Rejected(operationId, "Quiesce requires the original accepted management drain.");
        await lifecycle.QuiesceAsync(operationId);
        return ResolveDrain(operationId);
    }
    public void OnQuiesceReplyWritten(ServiceDrainIdentity drain)
    {
        lock (gate)
            if (root != drain) throw new InvalidDataException("A terminal reply cannot release a different lifecycle root.");
        lifecycle.TerminalReplyWritten(drain.OperationId);
    }
    private ServiceDrainStatus Rejected(Guid operationId, string diagnostic)
        => new(operationId, context.Identity, ServiceDrainPhase.Rejected, null, 0, 0, diagnostic);
}
