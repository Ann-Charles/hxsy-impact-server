using System.Diagnostics;
using System.Text.Json;

namespace Impact.Server.Hosting;

// The compatibility executable and migrated Game composition cannot own the
// same live role/scene runtime. This is a process lifetime lease, not a gameplay lock.
public sealed class LegacyGameAuthorityLease : IDisposable
{
    private readonly FileStream lease;
    private LegacyGameAuthorityLease(FileStream lease) => this.lease = lease;
    public static LegacyGameAuthorityLease Acquire(string workspace, bool requireRecordedCombinedRetired = false)
    {
        var runtime = Path.Combine(Path.GetFullPath(workspace), "work", "runtime");
        Directory.CreateDirectory(runtime);
        var path = Path.Combine(runtime, "game-authority.local.lock");
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The game authority lease cannot be a reparse alias.");
        var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (requireRecordedCombinedRetired) RequireRecordedCombinedRetired(runtime);
            return new(held);
        }
        catch { held.Dispose(); throw; }
    }
    private static void RequireRecordedCombinedRetired(string runtime)
    {
        // Old deployed binaries predate this lease. Inspect their explicit
        // local process record, never mistake Gateway's native ports for Game.
        var state = Path.Combine(runtime, "local-server.json");
        if (!File.Exists(state)) return;
        var file = new FileInfo(state);
        if (file.Length > 65536 || (file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The recorded combined runtime identity is invalid.");
        using var value = JsonDocument.Parse(File.ReadAllText(state).TrimStart('\uFEFF'));
        if (!value.RootElement.TryGetProperty("processId", out var id) || !id.TryGetInt32(out var pid) || pid <= 0
            || !value.RootElement.TryGetProperty("dll", out var dll) || dll.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("The recorded combined runtime requires its exact process/artifact identity.");
        if (!string.Equals(Path.GetFileName(dll.GetString()), "Impact.Server.dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The recorded combined runtime artifact is not the legacy entry.");
        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { return; }
        using (process)
        {
            if (process.HasExited) return;
            // A reused PID has a later start than the original launcher record.
            if (process.StartTime.ToUniversalTime() > file.LastWriteTimeUtc) return;
            throw new InvalidOperationException("The recorded legacy combined Game must complete its normal retirement before the new Game authority starts.");
        }
    }
    public void Dispose() => lease.Dispose();
}
