using Impact.Service.Contracts;

namespace Impact.Service.Hosting;

public sealed record ServiceHostContext(ServiceHostConfiguration Options, ServiceInstanceIdentity Identity,
    string BuildHash, int ProcessId, DateTimeOffset StartedUtc)
{
    public long ProcessStartUtcTicks { get; init; }
    public string LogDirectory => Path.Combine(Options.Workspace, "work", "logs", StartedUtc.ToString("yyyyMMdd"),
        "services", Identity.Kind.ToString().ToLowerInvariant(), Identity.InstanceId.ToString("N"));
    public string StandardOutputLogPath => Path.Combine(LogDirectory, "stdout.log");
    public string StandardErrorLogPath => Path.Combine(LogDirectory, "stderr.log");
}

public sealed record ServiceApplicationHealth(ServiceHealthState State, string Reason, bool AdmitsNewWork,
    IReadOnlyList<ServiceCapability> ReadyCapabilities, string? CatalogHash, int SchemaRevision,
    ServiceQueueHealth Queue, IReadOnlyList<ServiceDependencyHealth> Dependencies);
public sealed record ServiceDrainResult(bool Completed, int UnresolvedOperations, string Diagnostic)
{
    public void Validate()
    {
        if (UnresolvedOperations < 0 || string.IsNullOrWhiteSpace(Diagnostic) || Diagnostic.Length > 2048
            || Diagnostic.Any(char.IsControl) || Completed && UnresolvedOperations != 0)
            throw new InvalidDataException("A completed drain must have no unresolved work and a bounded actual result.");
    }
}

public sealed class ServiceDrainContext(long deadlineTick)
{
    public long DeadlineTick { get; } = deadlineTick;
    public int RemainingMilliseconds => checked((int)Math.Clamp(DeadlineTick - Environment.TickCount64, 0, int.MaxValue));
}

public interface IServiceApplicationFactory
{
    // Construction only. Listeners, workers, leases and database access belong
    // to StartAsync, so a rejected management startup has no hidden application.
    IServiceApplication Create(ServiceHostContext context);
}

public interface IServiceManagementApplication
{
    ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request);
}

// Internal process adapter only. These delegates/tasks never cross the wire.
public interface IServiceApplication
{
    Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken);
    ServiceApplicationHealth ObserveHealth();
    void CloseAdmission();
    // Once accepted, these return their actual owned completion tasks. A wait
    // deadline must not erase ongoing work; CloseAdmission is sticky across a
    // late startup. The host retains the tasks after its bounded wait expires.
    Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}

public sealed class UnmigratedServiceApplication : IServiceApplication
{
    private bool started;
    public Task StartAsync(ServiceHostContext context, CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); started = true; return Task.CompletedTask; }
    public ServiceApplicationHealth ObserveHealth() => new(ServiceHealthState.Degraded,
        started ? "Management lifecycle is active; this role's business runtime has not migrated." : "Business runtime has not started.",
        false, [], null, 0, new(0, 1, 0, 1, 0, 0), []);
    public void CloseAdmission() { }
    public Task<ServiceDrainResult> DrainAsync(ServiceDrainContext context, CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); return Task.FromResult(new ServiceDrainResult(true, 0, "No business work was admitted by this unmigrated role.")); }
    public Task StopAsync(CancellationToken cancellationToken)
    { cancellationToken.ThrowIfCancellationRequested(); started = false; return Task.CompletedTask; }
}
