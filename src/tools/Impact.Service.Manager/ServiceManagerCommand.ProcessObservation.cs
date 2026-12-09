using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
        // A PID whose start time differs from the recorded one is a reused PID, not
        // this deployment's original process. A reboot or any later process can
        // take the number, so a mismatch proves the recorded original is gone; it
        // must never be adopted, contacted or terminated. Report absence exactly
        // like a missing PID and let the caller require its stopped proof/lease.
        try
        {
            // GetProcessById and StartTime alone do not retain a Windows process
            // handle. Pin before reading StartTime or sending a terminal RPC, so
            // exit observation and ExitCode use this exact original process even
            // when it exits before WaitForExitAsync enables its event handler.
            if (OperatingSystem.IsWindows())
            {
                Microsoft.Win32.SafeHandles.SafeProcessHandle handle;
                try { handle = process.SafeHandle; }
                catch (Win32Exception denied) when (denied.NativeErrorCode == ErrorAccessDenied)
                {
                    // Services are started by this same user, so their handle is always
                    // openable. Access denied on a recorded PID means another (often a
                    // protected system) process reused the number after a reboot. Prove
                    // it with a limited-rights creation time read; only an identical
                    // start time keeps the hard fence.
                    if (LimitedStartUtcTicks(processId) is long limited && limited == expectedStartUtcTicks)
                        throw;
                    process.Dispose();
                    return null;
                }
                if (handle.IsInvalid || handle.IsClosed)
                    throw new InvalidOperationException("The original process handle could not be retained.");
            }
            if (!MatchesStartTime(process, expectedStartUtcTicks))
            {
                process.Dispose();
                return null;
            }
            return process;
        }
        catch { process.Dispose(); throw; } // Handle/permission/identity failure remains a hard fence.
    }

    private const int ErrorAccessDenied = 5;
    private const uint ProcessQueryLimitedInformation = 0x1000;

    // Reads only the creation time with PROCESS_QUERY_LIMITED_INFORMATION; never
    // retains, signals or terminates the process. Null means it could not be read.
    internal static long? LimitedStartUtcTicks(int processId)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!GetProcessTimes(handle, out var creation, out _, out _, out _)) return null;
            return DateTime.FromFileTimeUtc(creation).Ticks;
        }
        finally { WindowsCloseHandle(handle); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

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
