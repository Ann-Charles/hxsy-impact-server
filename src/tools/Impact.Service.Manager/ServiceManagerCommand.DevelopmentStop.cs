using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

namespace Impact.Service.Manager;

public static partial class ServiceManagerCommand
{
    private sealed record DevelopmentStopSnapshot(ObservedProcess State, string StateHash, JsonElement OriginalState);
    private sealed record DevelopmentStopTarget(ServiceHostConfiguration Options,
        DevelopmentStopSnapshot? Snapshot, Process? OriginalProcess);
    private sealed record DevelopmentStopEvidence(ServiceKind Role, string StateFile, string? OriginalStateHash,
        JsonElement? OriginalState, string? OriginalDrain);

    private static async Task StopDevelopmentAsync(string workspace, IReadOnlyList<ServiceKind> kinds)
    {
        if (kinds.Count == 0 || kinds.Any(kind => !Projects.ContainsKey(kind)))
            throw new ArgumentException("Select at least one exact managed service role.");
        var selected = kinds.Distinct().Order().Select(kind => Load(workspace, kind)).ToArray();
        var operationLeases = new List<FileStream>();
        var runtimeLeases = new List<FileStream>();
        var targets = new List<DevelopmentStopTarget>();
        try
        {
            // One stable management-lock order, including all selected roles,
            // prevents a partial preflight from racing deployment or restart.
            foreach (var options in selected) operationLeases.Add(OperationLease(options));
            foreach (var options in selected)
            {
                var snapshot = CaptureDevelopmentStopState(options);
                var process = snapshot is null ? null : OwnedProcess(options, snapshot.State);
                targets.Add(new(options, snapshot, process));
                if (process is null) runtimeLeases.Add(StoppedRuntimeGuard(options));
            }

            var operationId = Guid.NewGuid();
            var intentFile = Path.Combine(workspace, "work", "runtime", "services", ".development-stops",
                operationId.ToString("N") + ".json");
            Contained(Path.Combine(workspace, "work", "runtime"), intentFile);
            var evidence = targets.Select(target => new DevelopmentStopEvidence(target.Options.Kind,
                target.Options.StateFile, target.Snapshot?.StateHash, target.Snapshot?.OriginalState,
                File.Exists(JournalFile(target.Options)) ? File.ReadAllText(JournalFile(target.Options)) : null)).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(intentFile)!);
            // The complete intent and original evidence must be durable before
            // the first termination. A failed write never permits any kill.
            using (var intent = new FileStream(intentFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                JsonSerializer.Serialize(intent, new
                {
                    kind = "development-direct-stop-intent", operationId, requestedUtc = DateTimeOffset.UtcNow,
                    skipsDrain = true, recentOrdinaryMemoryResultsMayBeLost = true,
                    durableReceiptsAndOwnerFencesRemainAuthoritative = true, targets = evidence
                }, Json);
                intent.Flush(true);
            }

            foreach (var kind in new[] { ServiceKind.Gateway, ServiceKind.Login, ServiceKind.Map, ServiceKind.Game, ServiceKind.Archive })
            {
                var target = targets.SingleOrDefault(value => value.Options.Kind == kind);
                if (target is null) continue;
                var options = target.Options;
                var original = target.OriginalProcess;
                var terminationRequested = false;
                if (original is not null)
                {
                    RequireDevelopmentStopOriginal(options, target.Snapshot!.State);
                    // OwnedProcess retained this exact original process handle
                    // and verified PID/start time. Never reopen a PID, kill by
                    // name, or terminate the process tree here.
                    if (!original.HasExited)
                    {
                        try { original.Kill(); terminationRequested = true; }
                        catch (InvalidOperationException) when (original.HasExited) { }
                    }
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await original.WaitForExitAsync(timeout.Token);
                    runtimeLeases.Add(await DevelopmentStoppedRuntimeGuardAsync(options));
                }

                if (target.Snapshot is null)
                {
                    if (Observe(options) is not null)
                        throw new InvalidDataException("Runtime state appeared after the direct-stop preflight.");
                    Print(new { options.Kind, operationId, intentFile, running = false, ownedRuntime = false });
                    continue;
                }

                var stopped = RequireDevelopmentStopOriginal(options, target.Snapshot.State);
                var crashRetired = HasCrashRetirement(options, stopped.State);
                if (!stopped.State.SafelyStopped && !crashRetired)
                {
                    var path = CrashRetirementFile(options, stopped.State.Identity);
                    Contained(Path.Combine(workspace, "work", "runtime"), path);
                    if (File.Exists(path))
                        throw new InvalidDataException("The original crash record changed; retain it for diagnosis.");
                    var retirement = new CrashRetirement(stopped.State.Identity, Hash(options.StateFile),
                        DateTimeOffset.UtcNow, stopped.OriginalState);
                    using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    JsonSerializer.Serialize(output, retirement, Json); output.Flush(true);
                    crashRetired = true;
                }
                // Keep the original state and incomplete drain journal intact.
                // Crash retirement is not SafelyStopped, Committed or Confirmed.
                Print(new
                {
                    options.Kind, operationId, intentFile, original = stopped.State.Identity,
                    processExited = true, terminationRequested, drainSkipped = true,
                    safelyStopped = stopped.State.SafelyStopped, crashRetired,
                    recentOrdinaryMemoryResultsMayBeLost = !stopped.State.SafelyStopped,
                    durableRecovery = "Existing Archive receipts and owner fences remain authoritative."
                });
            }
        }
        finally
        {
            foreach (var target in targets) target.OriginalProcess?.Dispose();
            foreach (var lease in runtimeLeases.AsEnumerable().Reverse()) lease.Dispose();
            foreach (var lease in operationLeases.AsEnumerable().Reverse()) lease.Dispose();
        }
    }

    private static async Task<FileStream> DevelopmentStoppedRuntimeGuardAsync(ServiceHostConfiguration options)
    {
        // Called only after the exact original process has actually exited.
        // Windows can release its lifetime file handle shortly afterwards.
        // Keep every operation lease and require the same exclusive guard;
        // never delete the lock, reopen a PID or turn another IO error into retry.
        var elapsed = Stopwatch.StartNew();
        var budget = TimeSpan.FromSeconds(5);
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? originalFailure = null;
        while (true)
        {
            if (originalFailure is not null && elapsed.Elapsed >= budget) originalFailure.Throw();
            try { return StoppedRuntimeGuard(options); }
            catch (IOException error) when (error.HResult == unchecked((int)0x80070020)
                || error.HResult == unchecked((int)0x80070021))
            {
                originalFailure ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
                var remaining = budget - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) originalFailure.Throw();
                await Task.Delay(remaining < TimeSpan.FromMilliseconds(50) ? remaining : TimeSpan.FromMilliseconds(50));
            }
        }
    }

    private static DevelopmentStopSnapshot? CaptureDevelopmentStopState(ServiceHostConfiguration options)
    {
        if (!File.Exists(options.StateFile)) return null;
        var bytes = File.ReadAllBytes(options.StateFile);
        using var document = JsonDocument.Parse(bytes);
        var state = document.RootElement.Deserialize<ObservedProcess>(Json)
            ?? throw new InvalidDataException("The original runtime state is missing.");
        return new(state, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), document.RootElement.Clone());
    }

    private static DevelopmentStopSnapshot RequireDevelopmentStopOriginal(ServiceHostConfiguration options, ObservedProcess original)
    {
        var current = CaptureDevelopmentStopState(options)
            ?? throw new InvalidDataException("The original runtime state disappeared during direct stop.");
        if (current.State.Identity != original.Identity || current.State.ProcessId != original.ProcessId
            || current.State.ProcessStartUtcTicks != original.ProcessStartUtcTicks || current.State.BuildHash != original.BuildHash)
            throw new InvalidDataException("The original runtime state changed ownership during direct stop.");
        return current;
    }
}
