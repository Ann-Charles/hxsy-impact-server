using System.Diagnostics;
using System.Text.Json;

namespace Impact.Service.Manager;

public static partial class ServiceManagerCommand
{
    internal static bool MatchesStartTime(Process process, long expectedStartUtcTicks)
    {
        var actual = process.StartTime.ToUniversalTime().Ticks;
        return OperatingSystem.IsWindows()
            ? actual == expectedStartUtcTicks
            : Math.Abs(actual - expectedStartUtcTicks) <= TimeSpan.FromSeconds(2).Ticks;
    }

    internal static Process? OpenOriginalProcess(int processId, long expectedStartUtcTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(processId);
        Process process;
        try { process = Process.GetProcessById(processId); }
        catch (ArgumentException) { return null; } // No live PID; the caller still requires its stopped proof/lease.
        try
        {
            // GetProcessById and StartTime alone do not retain a Windows process
            // handle. Pin before reading StartTime or sending a terminal RPC, so
            // exit observation and ExitCode use this exact original process even
            // when it exits before WaitForExitAsync enables its event handler.
            if (OperatingSystem.IsWindows())
            {
                var handle = process.SafeHandle;
                if (handle.IsInvalid || handle.IsClosed)
                    throw new InvalidOperationException("The original process handle could not be retained.");
            }
            if (!MatchesStartTime(process, expectedStartUtcTicks))
                throw new InvalidDataException("The saved PID has changed ownership.");
            return process;
        }
        catch { process.Dispose(); throw; } // Handle/permission/identity failure remains a hard fence.
    }

    internal static async Task RequireNormalProcessExitAsync(Process original, CancellationToken cancellationToken)
    {
        await original.WaitForExitAsync(cancellationToken);
        if (!OperatingSystem.IsWindows()) return;
        var actualExitCode = original.ExitCode;
        if (actualExitCode != 0)
            throw new InvalidOperationException($"The original service process {original.Id} exited with code {actualExitCode}; normal shutdown was not confirmed.");
    }

    internal static string? TryRecordFailure(string? workspace, string? action, string? target, Exception error)
    {
        if (workspace is null) return null;
        try
        {
            var root = Path.Combine(workspace, "work", "logs");
            var directory = Path.Combine(root, DateTimeOffset.Now.ToString("yyyyMMdd"), "service-manager");
            var path = Path.Combine(directory, $"failure-{DateTimeOffset.UtcNow:HHmmssfffffff}-{Guid.NewGuid():N}.json");
            Contained(root, path);
            Directory.CreateDirectory(directory);
            var exceptions = new List<object>();
            var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
            for (var current = error; current is not null && exceptions.Count < 8 && seen.Add(current); current = current.InnerException)
            {
                // Manager throws use fixed messages/numeric process identities.
                // Process framework errors contain process metadata. Configuration,
                // JSON and remote transport messages may contain secrets: omit
                // their text while retaining the real type/HResult/stack frames.
                var messageOwner = current.TargetSite?.Module.Assembly;
                var safeMessage = messageOwner == typeof(ServiceManagerCommand).Assembly || messageOwner == typeof(Process).Assembly;
                exceptions.Add(new
                {
                    Type = current.GetType().FullName, current.HResult,
                    Message = safeMessage ? current.Message : "Message omitted: configuration/transport text is not a safe diagnostic.",
                    MessageOmitted = !safeMessage,
                    Stack = new StackTrace(current, fNeedFileInfo: true).ToString()
                });
            }
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(output, new { Utc = DateTimeOffset.UtcNow, ManagerProcessId = Environment.ProcessId,
                Action = action, Target = target, Exceptions = exceptions }, Json);
            return path;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        { return null; } // Diagnostic I/O must never replace the original failure or claim a stop.
    }
}
