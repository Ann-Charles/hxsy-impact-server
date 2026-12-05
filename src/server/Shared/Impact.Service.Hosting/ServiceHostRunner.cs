using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Service.Hosting;

public static class ServiceHostRunner
{
    public static async Task<int> RunAsync(ServiceKind expectedKind, string[] args,
        IServiceApplicationFactory? factory = null, CancellationToken cancellationToken = default)
    {
        ServiceHostCommandLine command;
        ServiceHostConfiguration options;
        byte[] key;
        try
        {
            command = ServiceHostCommandLine.Parse(args);
            options = ServiceHostConfiguration.Load(command.ConfigurationFile, expectedKind);
            key = options.LoadManagementKey();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Service configuration rejected ({error.GetType().Name}). Use --config <ignored .local.json> [--validate-config].");
            return 2;
        }
        if (command.ValidateOnly)
        {
            CryptographicOperations.ZeroMemory(key);
            Console.WriteLine($"{expectedKind} configuration validated; no process lease, listener, application or database was started.");
            return 0;
        }
        if (Interlocked.CompareExchange(ref activeHost, 1, 0) != 0)
        {
            CryptographicOperations.ZeroMemory(key);
            Console.Error.WriteLine("This process already owns a service lifecycle; a second host was not started.");
            return 2;
        }
        ServiceLifecycleCoordinator? lifecycle = null;
        ServiceControlServer? control = null;
        ServiceProcessLease? lease = null;
        ServiceHostConsole? logs = null;
        ServiceHostSignals? signals = null;
        var safeToRelease = false;
        var applicationStartRequested = false;
        var controlStartRequested = false;
        try
        {
            if (expectedKind == ServiceKind.Archive && factory is null)
                throw new InvalidDataException("Archive requires its real native persistence application adapter.");
            var assembly = Assembly.GetEntryAssembly()?.Location;
            if (string.IsNullOrWhiteSpace(assembly) || !File.Exists(assembly))
                throw new InvalidDataException("The actual host entry build identity is unavailable.");
            using var process = Process.GetCurrentProcess();
            var context = new ServiceHostContext(options, new(expectedKind, options.DeploymentId, Guid.NewGuid()),
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly))).ToLowerInvariant(),
                process.Id, DateTimeOffset.UtcNow) { ProcessStartUtcTicks = process.StartTime.ToUniversalTime().Ticks };
            logs = new(context);
            lease = ServiceProcessLease.Acquire(context);
            ServiceProcessLease.WriteState(context, HostLifecycleStage.Starting.ToString(), false);
            var application = factory?.Create(context) ?? new UnmigratedServiceApplication();
            lifecycle = new(context, application);
            var callbacks = new ServiceHostControlApplication(context, lifecycle, application);
            control = new(new ServiceControlServerOptions
            {
                Identity = context.Identity, Address = IPAddress.Parse(options.ManagementAddress), Port = options.ManagementPort,
                ManagementPrincipalId = options.ManagementPrincipalId, AuthenticationKey = key, BuildHash = context.BuildHash,
                MaximumConnections = options.MaximumControlConnections, MaximumFrameBytes = options.MaximumControlFrameBytes
            }, callbacks);
            signals = new(lifecycle, cancellationToken);
            using var startup = new CancellationTokenSource(options.StartupTimeoutMilliseconds);
            controlStartRequested = true;
            await control.StartAsync(startup.Token).WaitAsync(startup.Token);
            Console.WriteLine($"{expectedKind} management listening; instance={context.Identity.InstanceId}; this does not imply business readiness.");

            applicationStartRequested = true;
            await lifecycle.StartApplicationAsync(startup.Token);
            await WaitForActualQuiesceAsync(lifecycle, control);
            var controlStoppedNormally = await RetireControlAsync(lifecycle, control, signals, options.QuiesceTimeoutMilliseconds);
            safeToRelease = true; // Actual application stop and accepted control replies have both finished.
            lifecycle.MarkStopped();
            return controlStoppedNormally ? 0 : 1;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Service lifecycle failed ({error.GetType().Name}); no successful normal shutdown was asserted.");
            if (safeToRelease) return 1; // Only state publication can fail after actual resource retirement.
            if (lifecycle is null)
            {
                // Factory construction/lease/config failure did not invoke an
                // application or start a control listener.
                safeToRelease = true;
                return 1;
            }
            lifecycle.MarkHostRecovery("Host lifecycle failed: " + error.GetType().Name);
            if (applicationStartRequested || lifecycle.HasAcceptedApplicationWork)
            {
                // Keep Main, original application tasks, authenticated control
                // and signal registrations alive. Keeping a static reference
                // then returning would let the OS terminate unresolved work.
                await WaitForActualQuiesceAsync(lifecycle, control!);
            }
            else Console.Error.WriteLine("The application StartAsync was never invoked; only partial management resources require retirement.");
            if (control is not null && controlStartRequested)
                await RetireControlAsync(lifecycle, control, signals!, options.QuiesceTimeoutMilliseconds);
            safeToRelease = true;
            try { lifecycle.MarkStopped(); }
            catch (Exception stateError) { Console.Error.WriteLine("Stopped process metadata could not be published (" + stateError.GetType().Name + ")."); }
            return 1;
        }
        finally
        {
            if (safeToRelease)
            {
                signals?.Dispose(); lease?.Dispose(); logs?.Dispose(); CryptographicOperations.ZeroMemory(key);
                Volatile.Write(ref activeHost, 0);
            }
        }
    }

    private static async Task WaitForActualQuiesceAsync(ServiceLifecycleCoordinator lifecycle, ServiceControlServer control)
    {
        var ended = await Task.WhenAny(lifecycle.Exit.Task, control.Completion);
        if (ended != lifecycle.Exit.Task)
        {
            // Observe a fault without treating listener failure as application
            // quiesce. Original native recovery paths/local signals remain.
            if (control.Completion.IsFaulted) _ = control.Completion.Exception;
            lifecycle.MarkControlUnavailable();
            Console.Error.WriteLine("Control transport ended; Main retains application ownership until its real lifecycle completes.");
        }
        await lifecycle.Exit.Task;
    }

    private static async Task<bool> RetireControlAsync(ServiceLifecycleCoordinator lifecycle, ServiceControlServer control,
        ServiceHostSignals signals, int timeoutMilliseconds)
    {
        while (true)
        {
            try
            {
                var actual = control.StopAsync(CancellationToken.None);
                try { await actual.WaitAsync(TimeSpan.FromMilliseconds(timeoutMilliseconds)); }
                catch (TimeoutException)
                {
                    lifecycle.MarkHostRecovery("Control transport stop exceeded its observation budget; its original task is retained.");
                    await actual; // Real accepted replies, not a cancelled wait, determine release.
                }
                return true;
            }
            catch (Exception error)
            {
                lifecycle.MarkHostRecovery("Control transport retirement requires recovery: " + error.GetType().Name);
                if (control.ResourcesRetired)
                {
                    Console.Error.WriteLine("Control resources actually retired after an earlier transport failure; this is a safe abnormal exit, not successful normal shutdown.");
                    return false;
                }
                Console.Error.WriteLine("Control resources remain owned after failed retirement; waiting for an explicit local signal to re-observe the original stop.");
                await signals.WaitForRetryAsync();
            }
        }
    }

    private static int activeHost;
}
