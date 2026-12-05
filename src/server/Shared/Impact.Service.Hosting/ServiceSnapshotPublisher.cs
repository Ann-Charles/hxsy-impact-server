using System.Security.Cryptography;
using System.Text.Json;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Service.Hosting;

public enum ServiceSnapshotKind { Runtime, Mall }
public sealed record ServiceSnapshotObservation(string Role, long? LoadedRevision, string? LoadedHash,
    bool Applied, string Message);
public sealed record ServiceSnapshotPublication(long? ExpectedRevision, string? ExpectedHash,
    IReadOnlyList<ServiceSnapshotObservation> Observations)
{
    public bool Applied => Observations.Count != 0 && Observations.All(value => value.Applied);
}

// Explicit operator publication only: Archive is observed/reloaded first,
// then immutable consumers. No timer, SQL, gameplay impersonation or retry of
// the original committed mutation belongs to this port.
public static class ServiceSnapshotPublisher
{
    public static Task<ServiceSnapshotPublication> PublishAsync(string workspace, ServiceSnapshotKind kind,
        long? revision = null, string? hash = null, bool reloadSource = false, bool reloadConsumers = true,
        CancellationToken cancellationToken = default)
        => PublishAsync(kind, revision, hash, reloadSource, reloadConsumers,
            (role, request, token) => CallAsync(workspace, role, request, token), cancellationToken);

    public static async Task<ServiceSnapshotPublication> PublishAsync(ServiceSnapshotKind kind,
        long? revision, string? hash, bool reloadSource, bool reloadConsumers,
        Func<ServiceKind, ServiceManagementRequest, CancellationToken, Task<ServiceManagementResult>> call,
        CancellationToken cancellationToken = default)
    {
        if(!Enum.IsDefined(kind) || (revision is null) != (hash is null)) throw new ArgumentException("Invalid snapshot publication identity.");
        var read = kind == ServiceSnapshotKind.Runtime ? ServiceManagementOperation.ConfigurationRead : ServiceManagementOperation.MallSnapshotRead;
        var reload = kind == ServiceSnapshotKind.Runtime ? ServiceManagementOperation.ConfigurationReload : ServiceManagementOperation.MallSnapshotReload;
        var observations = new List<ServiceSnapshotObservation>();
        foreach(var role in kind == ServiceSnapshotKind.Runtime
            ? new[] { ServiceKind.Archive, ServiceKind.Game, ServiceKind.Map } : new[] { ServiceKind.Archive, ServiceKind.Game })
        {
            try
            {
                var operation = (role == ServiceKind.Archive ? reloadSource : reloadConsumers) ? reload : read;
                var result = await call(role, new(Guid.NewGuid(), operation, JsonSerializer.SerializeToElement(new { })), cancellationToken).ConfigureAwait(false);
                var loaded = result.StatusCode == 200 ? result.Body.GetProperty("revision").GetInt64() : (long?)null;
                var loadedHash = result.StatusCode == 200 ? result.Body.GetProperty("configurationHash").GetString() : null;
                if(role == ServiceKind.Archive && revision is null && loaded is not null && loadedHash is not null)
                { revision = loaded; hash = loadedHash; }
                var applied = loaded is not null && loaded == revision && loadedHash == hash;
                observations.Add(new(role.ToString(), loaded, loadedHash, applied, applied ? "已加载" : "发布未确认，保留已提交结果并显式重载"));
                if(role == ServiceKind.Archive && !applied) break;
            }
            catch(Exception error) when(error is IOException or OperationCanceledException or UnauthorizedAccessException
                or System.Net.Sockets.SocketException or JsonException or InvalidDataException or InvalidOperationException or ArgumentException)
            {
                observations.Add(new(role.ToString(), null, null, false, "发布未确认，保留已提交结果并显式重载"));
                if(role == ServiceKind.Archive) break;
            }
        }
        return new(revision, hash, observations.AsReadOnly());
    }

    private static async Task<ServiceManagementResult> CallAsync(string workspace, ServiceKind role,
        ServiceManagementRequest request, CancellationToken token)
    {
        var options = ServiceHostConfiguration.Load(Path.Combine(workspace, "work", "runtime", "services",
            role.ToString().ToLowerInvariant(), "host.local.json"), role);
        var key = options.LoadManagementKey();
        try
        {
            await using var client = new ServiceControlClient(new()
            {
                Host = options.ManagementAddress, Port = options.ManagementPort,
                ManagementPrincipalId = options.ManagementPrincipalId, AuthenticationKey = key,
                ExpectedKind = role, ExpectedDeploymentId = options.DeploymentId,
                MaximumFrameBytes = options.MaximumControlFrameBytes, RequestTimeoutMilliseconds = 20000
            });
            return await client.ManageAsync(request, token).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
