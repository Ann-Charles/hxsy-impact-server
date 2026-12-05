using Impact.Service.Contracts;

namespace Impact.Service.Hosting;

internal enum HostLifecycleStage { Starting, Active, Draining, Drained, Quiescing, Quiesced, RecoveryRequired, Stopped }

// One owner for this host's lifecycle. No network caller owns its cancellation
// or may discard accepted drain work by disconnecting.
internal sealed class ServiceLifecycleCoordinator(ServiceHostContext context, IServiceApplication application)
{
    private readonly object gate = new();
    private readonly object statePublicationGate = new();
    private HostLifecycleStage stage = HostLifecycleStage.Starting;
    private string? failure;
    private string? hostFailure;
    private bool controlUnavailable;
    private Guid? drainId;
    private Task<ServiceDrainResult>? draining, quiescing;
    private Task? starting;
    // Startup waiting is cancellable without cancelling already accepted
    // gameplay or replacing the original application completion task.
    private readonly CancellationTokenSource startupCancellation = new();
    private Task<ServiceDrainResult>? applicationDrain;
    private Task? applicationStop;
    private ServiceDrainResult? drainResult;
    internal HostLifecycleStage Stage { get { lock (gate) return stage; } }
    internal Guid? DrainId { get { lock (gate) return drainId; } }
    internal bool HasAcceptedApplicationWork { get { lock (gate) return starting is not null || draining is not null || quiescing is not null; } }
    internal TaskCompletionSource Exit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal async Task StartApplicationAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource accepted;
        lock (gate)
        {
            // A management/local drain may arrive immediately after listener
            // start. It either prevents startup or waits this exact reserved
            // startup task; it can never drain then start an application.
            if (stage != HostLifecycleStage.Starting) return;
            cancellationToken.ThrowIfCancellationRequested();
            accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            starting = accepted.Task;
        }
        // The host-owned startup deadline can expire in an application's
        // synchronous initialization prefix, before its first incomplete await.
        using var startupObservation = cancellationToken.Register(CancelPendingStartup);
        _ = StartAcceptedAsync(accepted);
        try
        {
            await accepted.Task.WaitAsync(cancellationToken);
            lock (gate) if (stage == HostLifecycleStage.Starting) stage = HostLifecycleStage.Active;
            RecordState();
        }
        catch (Exception error)
        {
            bool drainingStartup;
            lock (gate) drainingStartup = error is OperationCanceledException
                && startupCancellation.IsCancellationRequested && draining is not null;
            // A call stack identifies the failing startup boundary without
            // echoing configuration, credentials or untrusted exception text.
            if (!drainingStartup)
            {
                Console.Error.WriteLine($"Application startup failed ({error.GetType().Name}).{Environment.NewLine}{error.StackTrace}");
                MarkRecovery("Application startup did not complete: " + error.GetType().Name);
            }
            // A timed-out async startup is still real work. The eventual drain
            // waits for that original task, not a fabricated cancelled result.
            try { application.CloseAdmission(); } catch { }
            CancelPendingStartup();
        }
    }

    private async Task StartAcceptedAsync(TaskCompletionSource completion)
    {
        try { await application.StartAsync(context, startupCancellation.Token); completion.TrySetResult(); }
        catch (OperationCanceledException error) { completion.TrySetCanceled(error.CancellationToken); }
        catch (Exception error) { completion.TrySetException(error); }
    }

    private void CancelPendingStartup()
    {
        Task? actual;
        lock (gate) actual = starting;
        // An Active application's startup token must not become a late runtime
        // stop signal. Cancellation callbacks run outside the lifecycle gate.
        if (actual is null || actual.IsCompleted) return;
        try { startupCancellation.Cancel(); }
        catch (Exception error) { MarkRecovery("Startup cancellation callback failed: " + error.GetType().Name); }
    }

    internal ServiceHealthSnapshot GetHealth()
    {
        RefreshActualCompletion();
        HostLifecycleStage observed;
        string? diagnostic;
        lock (gate) { observed = stage; diagnostic = hostFailure ?? failure; }
        ServiceApplicationHealth health;
        try { health = application.ObserveHealth(); }
        catch (Exception error)
        {
            MarkRecovery("Application health provider failed: " + error.GetType().Name);
            observed = HostLifecycleStage.RecoveryRequired;
            diagnostic = "Application health provider failed.";
            health = new(ServiceHealthState.RecoveryRequired, diagnostic, false, [], null, 0, new(0, 1, 0, 1, 0, 0), []);
        }
        var state = diagnostic is not null ? ServiceHealthState.RecoveryRequired : observed switch
        {
            HostLifecycleStage.Starting => ServiceHealthState.Alive,
            HostLifecycleStage.Draining or HostLifecycleStage.Drained or HostLifecycleStage.Quiescing
                or HostLifecycleStage.Quiesced or HostLifecycleStage.Stopped => ServiceHealthState.Draining,
            HostLifecycleStage.RecoveryRequired => ServiceHealthState.RecoveryRequired,
            _ => health.State
        };
        var admits = diagnostic is null && observed == HostLifecycleStage.Active && health.AdmitsNewWork;
        return new(context.Identity, context.BuildHash, ServiceContractVersions.Current, health.CatalogHash,
            health.SchemaRevision, state, diagnostic ?? health.Reason, admits,
            observed is HostLifecycleStage.Starting or HostLifecycleStage.Quiesced or HostLifecycleStage.Stopped
                ? Array.Empty<ServiceCapability>() : health.ReadyCapabilities, health.Dependencies, health.Queue);
    }

    internal Task<ServiceDrainResult> BeginDrainAsync(Guid operationId)
    {
        if (operationId == Guid.Empty) throw new InvalidDataException("A lifecycle drain requires its stable operation ID.");
        return BeginDrainCore(operationId);
    }

    private Task<ServiceDrainResult> BeginDrainCore(Guid? operationId)
    {
        TaskCompletionSource<ServiceDrainResult> accepted;
        lock (gate)
        {
            if (Exit.Task.IsCompleted) throw new InvalidDataException("This host has already completed its actual local/management quiesce.");
            if (operationId is { } requested && drainId is { } prior && prior != requested)
                throw new InvalidDataException("This host retains another accepted lifecycle operation.");
            // A local signal does not forge an operator/request identity. The
            // first authenticated Begin can attach its original root to the
            // same once-owned drain, even after the local wait timed out.
            if (operationId is not null) drainId ??= operationId;
            if (draining is not null) return draining;
            accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            draining = accepted.Task;
            stage = HostLifecycleStage.Draining;
        }
        // Fire only the single accepted lifecycle factory; no per-request
        // Task.Run and no application I/O while holding the lifecycle gate.
        _ = DrainAcceptedAsync(accepted);
        return accepted.Task;
    }

    private async Task DrainAcceptedAsync(TaskCompletionSource<ServiceDrainResult> completion)
    {
        var deadline = checked(Environment.TickCount64 + context.Options.DrainTimeoutMilliseconds);
        using var budget = new CancellationTokenSource(context.Options.DrainTimeoutMilliseconds);
        ServiceDrainResult result;
        try
        {
            // Reserve the full accepted phase, including any late startup. Its
            // actual completion outlives this bounded observation window.
            var actual = DrainApplicationToCompletionAsync(new(deadline));
            lock (gate) applicationDrain = actual;
            // Admission has already closed. A metadata write failure cannot
            // prevent the accepted application cleanup from actually running.
            RecordState();
            result = await actual.WaitAsync(budget.Token);
            result.Validate();
            if (!result.Completed) throw new InvalidDataException("The application retained unresolved drain work.");
            lock (gate) { drainResult = result; stage = HostLifecycleStage.Drained; failure = null; }
            RecordState();
        }
        catch (Exception error)
        {
            MarkRecovery("Application drain did not complete: " + error.GetType().Name);
            result = new(false, SafeUnresolved(), "The accepted application drain is unresolved; its owner and control path remain retained.");
            lock (gate) drainResult = result;
        }
        completion.TrySetResult(result);
    }

    private async Task<ServiceDrainResult> DrainApplicationToCompletionAsync(ServiceDrainContext drainContext)
    {
        try { application.CloseAdmission(); }
        finally { CancelPendingStartup(); }
        Task? startup;
        lock (gate) startup = starting;
        if (startup is not null)
            try { await startup; }
            catch when (startup.IsCompleted)
            { /* Settled partial startup still needs real application cleanup. */ }
        application.CloseAdmission();
        return await application.DrainAsync(drainContext, CancellationToken.None);
    }

    internal ServiceDrainResult Resolve(Guid operationId)
    {
        RefreshActualCompletion();
        ServiceDrainResult? retained;
        lock (gate)
        {
            if (drainId != operationId) throw new InvalidDataException("No accepted lifecycle operation has this identity.");
            retained = drainResult;
        }
        return retained ?? new(false, SafeUnresolved(), "The accepted application drain is still in progress.");
    }

    internal Task<ServiceDrainResult> QuiesceAsync(Guid operationId)
        => QuiesceCore(operationId, requireManagementRoot: true);

    private Task<ServiceDrainResult> QuiesceCore(Guid? operationId, bool requireManagementRoot)
    {
        RefreshActualCompletion();
        TaskCompletionSource<ServiceDrainResult> accepted;
        lock (gate)
        {
            if ((requireManagementRoot && drainId != operationId) || drainResult is not { Completed: true, UnresolvedOperations: 0 }
                || stage == HostLifecycleStage.RecoveryRequired)
                return Task.FromResult(new ServiceDrainResult(false, 1, "Quiesce requires the original completed application drain."));
            if (stage == HostLifecycleStage.Quiesced)
                return Task.FromResult(new ServiceDrainResult(true, 0, "The original application stop has actually completed."));
            if (quiescing is not null) return quiescing;
            accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            quiescing = accepted.Task; stage = HostLifecycleStage.Quiescing;
        }
        _ = QuiesceAcceptedAsync(accepted);
        return accepted.Task;
    }

    private async Task QuiesceAcceptedAsync(TaskCompletionSource<ServiceDrainResult> completion)
    {
        using var budget = new CancellationTokenSource(context.Options.QuiesceTimeoutMilliseconds);
        ServiceDrainResult result;
        try
        {
            var actual = application.StopAsync(CancellationToken.None);
            lock (gate) applicationStop = actual;
            await actual.WaitAsync(budget.Token);
            lock (gate) stage = HostLifecycleStage.Quiesced;
            RecordState();
            result = new(true, 0, "The application is quiesced; management remains until the terminal reply is written.");
        }
        catch (Exception error)
        {
            MarkRecovery("Application quiesce did not complete: " + error.GetType().Name);
            result = new(false, SafeUnresolved(), "Application stop remains unresolved; this is not a successful normal shutdown.");
        }
        completion.TrySetResult(result);
    }

    internal void TerminalReplyWritten(Guid operationId)
    {
        lock (gate)
        {
            if (drainId != operationId || stage != HostLifecycleStage.Quiesced)
                throw new InvalidDataException("Only the original actual Quiesced reply can release host exit.");
        }
        Exit.TrySetResult();
    }

    internal async Task StopFromSignalAsync()
    {
        await BeginDrainCore(null);
        RefreshActualCompletion();
        ServiceDrainResult? result;
        lock (gate) result = drainResult;
        if (result is null) return;
        if (!result.Completed) return;
        result = await QuiesceCore(null, requireManagementRoot: false);
        if (!result.Completed) return;
        lock (gate)
        {
            // An admitted manager must receive its actual terminal response.
            // A purely local signal has no transport reply to wait for.
            if ((drainId is null || controlUnavailable) && stage == HostLifecycleStage.Quiesced) Exit.TrySetResult();
        }
    }

    internal void MarkStopped()
    { lock (gate) stage = HostLifecycleStage.Stopped; RecordState(); }
    internal void MarkRecovery(string diagnostic)
    {
        lock (gate) { stage = HostLifecycleStage.RecoveryRequired; failure ??= diagnostic; }
        try { RecordState(); } catch { /* Health still reports the actual retained failure. */ }
    }
    internal void MarkHostRecovery(string diagnostic)
    {
        lock (gate) hostFailure ??= diagnostic;
        try { RecordState(); } catch { /* In-memory health retains the host failure. */ }
    }
    internal void MarkControlUnavailable()
    {
        lock (gate) controlUnavailable = true;
        MarkHostRecovery("The authenticated control listener ended before normal host quiesce; a trusted local signal may complete actual application retirement.");
    }
    private int SafeUnresolved()
    {
        try { return Math.Max(1, application.ObserveHealth().Queue.UnresolvedOperations); }
        catch { return 1; }
    }
    private void RefreshActualCompletion()
    {
        Task<ServiceDrainResult>? observedDrain;
        Task? observedStop;
        lock (gate)
        {
            if (stage != HostLifecycleStage.RecoveryRequired) return;
            observedDrain = applicationDrain; observedStop = applicationStop;
        }
        if (observedStop?.IsCompletedSuccessfully == true)
        {
            lock (gate)
            {
                if (stage != HostLifecycleStage.RecoveryRequired || !ReferenceEquals(applicationStop, observedStop)) return;
                stage = HostLifecycleStage.Quiesced; failure = null;
            }
            RecordState(); return;
        }
        if (observedStop is not null || observedDrain?.IsCompletedSuccessfully != true) return;
        var actual = observedDrain.Result;
        try { actual.Validate(); } catch { return; }
        if (!actual.Completed) return;
        lock (gate)
        {
            if (stage != HostLifecycleStage.RecoveryRequired || applicationStop is not null
                || !ReferenceEquals(applicationDrain, observedDrain)) return;
            drainResult = actual; stage = HostLifecycleStage.Drained; failure = null;
        }
        RecordState();
    }
    private void RecordState()
    {
        // Serialize publication and observe the current stage after taking the
        // publication gate. An older queued observer cannot overwrite newer
        // metadata with a previously captured stage. Application I/O never
        // runs under either short state/identity gate.
        lock (statePublicationGate)
        {
            HostLifecycleStage current;
            string? retainedHostFailure;
            lock (gate) { current = stage; retainedHostFailure = hostFailure; }
            ServiceProcessLease.WriteState(context,
                retainedHostFailure is not null && current != HostLifecycleStage.Stopped
                    ? HostLifecycleStage.RecoveryRequired.ToString() : current.ToString(),
                current == HostLifecycleStage.Stopped);
        }
    }
}
