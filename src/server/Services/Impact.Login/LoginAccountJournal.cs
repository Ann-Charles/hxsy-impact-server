using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Login;

// A recovery root is metadata only: credential arguments/passwords never
// enter this model or its ignored files, including during unknown completion.
public sealed record LoginAccountRoot(ArchiveBusinessOperation Operation, ServiceInstanceIdentity OriginalProducer,
    string SourceBuildHash, Guid ArchiveDeploymentId, string ScopeHash, Guid OperationId, string CanonicalPayloadHash,
    Guid FrontendRequestId, long CreatedUtcMilliseconds, bool OutcomeConsumed = false)
{
    public ArchiveServiceAccountCall Observation(ArchiveBusinessCallMode mode) => new(Operation, OriginalProducer,
        SourceBuildHash, ScopeHash, OperationId, CanonicalPayloadHash, ArchiveJson.ToElement(new { }), mode);
    public void Validate(Guid deployment, Guid archiveDeployment)
    {
        Observation(ArchiveBusinessCallMode.Resolve).Validate(requireArguments: false);
        if (OriginalProducer.DeploymentId != deployment || ArchiveDeploymentId != archiveDeployment
            || FrontendRequestId == Guid.Empty || CreatedUtcMilliseconds <= 0)
            throw new InvalidDataException("An account recovery root has a different deployment or invalid original request.");
    }
}

public sealed class LoginAccountJournal
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    private readonly string directory;
    private readonly Guid deployment;
    private readonly Guid archiveDeployment;
    private readonly int maximumRoots;
    private readonly object gate = new();
    private readonly HashSet<string> roots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> rootCreated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (SemaphoreSlim Gate, int Users)> scopes = new(StringComparer.Ordinal);
    public int PendingRoots { get { lock (gate) return roots.Count; } }
    public long OldestAgeMilliseconds { get { lock (gate) return rootCreated.Count == 0 ? 0
        : Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - rootCreated.Values.Min()); } }

    public LoginAccountJournal(string directory, Guid deployment, Guid archiveDeployment, int maximumRoots)
    {
        this.directory = directory; this.deployment = deployment; this.archiveDeployment = archiveDeployment; this.maximumRoots = maximumRoots;
        Directory.CreateDirectory(directory);
        foreach (var path in Directory.EnumerateFiles(directory, "*.local.json", SearchOption.TopDirectoryOnly))
        {
            var value = ReadFile(path); value.Validate(deployment, archiveDeployment);
            if (!Path.GetFullPath(path).Equals(FileFor(value.Operation, value.ScopeHash), StringComparison.OrdinalIgnoreCase)
                || !roots.Add(Key(value.Operation, value.ScopeHash)) || roots.Count > maximumRoots)
                throw new InvalidDataException("Account recovery files violate the bounded unique semantic scopes.");
            rootCreated[Key(value.Operation, value.ScopeHash)] = value.CreatedUtcMilliseconds;
        }
    }

    public async Task<IDisposable> EnterScopeAsync(string scope, CancellationToken cancellationToken)
    {
        SemaphoreSlim mutex;
        lock (gate)
        {
            if (scopes.TryGetValue(scope, out var prior)) { mutex = prior.Gate; scopes[scope] = (mutex, prior.Users + 1); }
            else { mutex = new(1, 1); scopes.Add(scope, (mutex, 1)); }
        }
        try { await mutex.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch { ReleaseReference(scope, mutex, entered: false); throw; }
        return new ScopeLease(this, scope, mutex);
    }
    private sealed class ScopeLease(LoginAccountJournal owner, string scope, SemaphoreSlim mutex) : IDisposable
    {
        private int disposed;
        public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) == 0) owner.ReleaseReference(scope, mutex, entered: true); }
    }
    private void ReleaseReference(string scope, SemaphoreSlim mutex, bool entered)
    {
        if (entered) mutex.Release();
        lock (gate)
        {
            var current = scopes[scope];
            if (current.Users == 1) { scopes.Remove(scope); mutex.Dispose(); }
            else scopes[scope] = (mutex, current.Users - 1);
        }
    }

    public LoginAccountRoot? Read(ArchiveBusinessOperation operation, string scope)
    {
        var path = FileFor(operation, scope);
        if (!File.Exists(path)) return null;
        var value = ReadFile(path); value.Validate(deployment, archiveDeployment); return value;
    }
    public IReadOnlyList<LoginAccountRoot> Snapshot()
    {
        string[] keys;
        lock (gate) keys = roots.ToArray();
        return keys.Select(key => ReadFile(Path.Combine(directory, key + ".local.json"))).ToArray();
    }
    public void Save(LoginAccountRoot value)
    {
        value.Validate(deployment, archiveDeployment); var identity = Key(value.Operation, value.ScopeHash); bool added;
        lock (gate)
        {
            added = !roots.Contains(identity);
            if (added && roots.Count >= maximumRoots) throw new InvalidOperationException("Account recovery root capacity is full.");
            roots.Add(identity);
            rootCreated[identity] = value.CreatedUtcMilliseconds;
        }
        var path = FileFor(value.Operation, value.ScopeHash);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, Json)); File.Move(temporary, path, overwrite: true);
        }
        catch { if (added) lock (gate) { roots.Remove(identity); rootCreated.Remove(identity); } throw; }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    public void Remove(LoginAccountRoot value)
    {
        var path = FileFor(value.Operation, value.ScopeHash);
        if (Read(value.Operation, value.ScopeHash) is { } current && current.OperationId != value.OperationId)
            throw new InvalidDataException("Another account root cannot be retired by this result.");
        File.Delete(path); lock (gate) { roots.Remove(Key(value.Operation, value.ScopeHash)); rootCreated.Remove(Key(value.Operation, value.ScopeHash)); }
    }
    private static LoginAccountRoot ReadFile(string path)
    {
        if (new FileInfo(path).Length > 8192 || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("A bounded account metadata file is required.");
        return JsonSerializer.Deserialize<LoginAccountRoot>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("An account recovery root is empty.");
    }
    private string FileFor(ArchiveBusinessOperation operation, string scope) => Path.Combine(directory, Key(operation, scope) + ".local.json");
    private static string Key(ArchiveBusinessOperation operation, string scope)
    { ArchiveValidation.RequireSha256(scope); return operation + "-" + scope; }
}
