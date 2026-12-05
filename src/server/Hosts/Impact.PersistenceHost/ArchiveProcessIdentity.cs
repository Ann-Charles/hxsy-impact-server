using System.Security.Cryptography;
using System.Text;

namespace Impact.PersistenceHost;

internal sealed record ArchiveProcessIdentity(Guid InstanceId, string Build, int ProcessId, DateTimeOffset StartedUtc)
{
    public static ArchiveProcessIdentity Create()
    {
        var assemblyPath = typeof(ArchiveProcessIdentity).Assembly.Location;
        if (string.IsNullOrEmpty(assemblyPath))
            throw new InvalidOperationException("Archive requires an identifiable deployed assembly.");
        using var assembly = File.OpenRead(assemblyPath);
        var build = Convert.ToHexString(SHA256.HashData(assembly)).ToLowerInvariant();
        return new ArchiveProcessIdentity(Guid.NewGuid(), build, Environment.ProcessId, DateTimeOffset.UtcNow);
    }
}

/// <summary>An exclusive ignored lock file is held for the entire process, including draining.</summary>
internal sealed class ArchiveProcessLease : IDisposable
{
    private readonly FileStream stream;

    private ArchiveProcessLease(FileStream stream) => this.stream = stream;

    public static ArchiveProcessLease Acquire(string path, ArchiveProcessIdentity identity)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var content = Encoding.UTF8.GetBytes($"archiveInstance={identity.InstanceId:D}\npid={identity.ProcessId}\nbuild={identity.Build}\nstartedUtc={identity.StartedUtc:O}\n");
            stream.SetLength(0);
            stream.Write(content);
            stream.Flush(flushToDisk: true);
            return new ArchiveProcessLease(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public void Dispose() => stream.Dispose();
}
