using System.Text.Json;

namespace Impact.Service.Hosting;

public sealed record ServiceProcessState(int ProcessId, long ProcessStartUtcTicks,
    Impact.Service.Contracts.ServiceInstanceIdentity Identity, string BuildHash, DateTimeOffset StartedUtc,
    string Lifecycle, bool SafelyStopped, string StandardOutputLogPath, string StandardErrorLogPath);

internal sealed class ServiceProcessLease : IDisposable
{
    private readonly FileStream stream;
    private ServiceProcessLease(FileStream stream) => this.stream = stream;
    internal static ServiceProcessLease Acquire(ServiceHostContext context)
    {
        var path = context.Options.ProcessLockFile;
        ServiceHostConfiguration.RequireContained(Path.Combine(context.Options.Workspace, "work", "runtime"), path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { context.Identity, context.BuildHash,
                context.ProcessId, context.ProcessStartUtcTicks, context.StartedUtc });
            stream.SetLength(0); stream.Write(bytes); stream.Flush();
            return new(stream);
        }
        catch { stream.Dispose(); throw; }
    }
    internal static void WriteState(ServiceHostContext context, string lifecycle, bool safelyStopped)
    {
        var target = context.Options.StateFile;
        ServiceHostConfiguration.RequireContained(Path.Combine(context.Options.Workspace, "work", "runtime"), target);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(new ServiceProcessState(
                context.ProcessId, context.ProcessStartUtcTicks, context.Identity, context.BuildHash, context.StartedUtc,
                lifecycle, safelyStopped, context.StandardOutputLogPath, context.StandardErrorLogPath)));
            File.Move(temporary, target, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        // This is local process metadata, not an authenticated health/Ready
        // receipt, and is never used to authorize a replacement role writer.
    }
    public void Dispose() => stream.Dispose();
}
