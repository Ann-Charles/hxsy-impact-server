using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

namespace Impact.PersistenceHost;

/// <summary>Local deployment policy for the authenticated Archive PG host.</summary>
internal sealed record ArchiveHostOptions
{
    public required string Workspace { get; init; }
    public required string CatalogSha256 { get; init; }
    public required string ResourceIndexSha256 { get; init; }
    public string PolicyVersion { get; init; } = "mmo-foundation-v1";
    public int BackgroundWorkers { get; init; } = 4;
    public int ForegroundWorkers { get; init; } = 8;
    public int MaximumRequests { get; init; } = 256;
    public required string BindAddress { get; init; }
    public required int ControlPort { get; init; }
    public required int DataPort { get; init; }
    public required string ProcessLockFile { get; init; }
    public required string AuthenticationKeyFile { get; init; }
    public required Guid[] AllowedGameInstanceIds { get; init; }
    public required string[] AllowedGameBuilds { get; init; }
    public required ArchiveMessageKind[] AllowedRequestKinds { get; init; }
    public required int MaxControlConnections { get; init; }
    public required int MaxDataConnections { get; init; }
    public required int MaxControlFrameBytes { get; init; }
    public required int MaxDataFrameBytes { get; init; }
    public required int ControlInboundCapacity { get; init; }
    public required int DataInboundCapacity { get; init; }
    public required int ControlOutboundCapacity { get; init; }
    public required int DataOutboundCapacity { get; init; }
    public required int HandshakeTimeoutMilliseconds { get; init; }
    public required int ReadTimeoutMilliseconds { get; init; }
    public required int WriteTimeoutMilliseconds { get; init; }
    public required int DrainTimeoutMilliseconds { get; init; }

    public IPAddress Address => IPAddress.Parse(BindAddress);

    internal byte[] LoadAuthenticationKey()
    {
        if (new FileInfo(AuthenticationKeyFile).Length > 4096)
            throw new InvalidOperationException("Archive authentication material exceeds the permitted size.");
        byte[] key;
        try { key = Convert.FromBase64String(File.ReadAllText(AuthenticationKeyFile).Trim()); }
        catch (FormatException)
        { throw new InvalidOperationException("Archive authentication material must be a local base64 key."); }
        if (key.Length is >= 32 and <= 128) return key;
        CryptographicOperations.ZeroMemory(key);
        throw new InvalidOperationException("Archive authentication material must contain 32 to 128 random bytes.");
    }

    public static ArchiveHostOptions Load(string configPath)
    {
        var absolutePath = Path.GetFullPath(configPath);
        if (!absolutePath.EndsWith(".local.json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Archive configuration must be an explicitly supplied .local.json file.");
        if (new FileInfo(absolutePath).Length > 64 * 1024)
            throw new InvalidOperationException("Archive configuration exceeds the bounded configuration size.");
        var serializer = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        };
        var options = JsonSerializer.Deserialize<ArchiveHostOptions>(File.ReadAllText(absolutePath), serializer)
            ?? throw new InvalidOperationException("Archive configuration is empty.");
        var directory = Path.GetDirectoryName(absolutePath)!;
        options = options with
        {
            Workspace = Path.GetFullPath(options.Workspace,directory),
            ProcessLockFile = Path.GetFullPath(options.ProcessLockFile, directory),
            AuthenticationKeyFile = Path.GetFullPath(options.AuthenticationKeyFile, directory)
        };
        options.Validate();
        if (options.ProcessLockFile.Equals(absolutePath, StringComparison.OrdinalIgnoreCase)
            || options.AuthenticationKeyFile.Equals(absolutePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Archive configuration cannot be overwritten as lock or used as authentication material.");
        return options;
    }

    private void Validate()
    {
        ArchiveValidation.RequireSha256(CatalogSha256);ArchiveValidation.RequireSha256(ResourceIndexSha256);
        ValidateRange(BackgroundWorkers,1,64,nameof(BackgroundWorkers));ValidateRange(ForegroundWorkers,1,64,nameof(ForegroundWorkers));
        ValidateRange(MaximumRequests,16,4096,nameof(MaximumRequests));
        if (!IPAddress.TryParse(BindAddress, out var address) || !IPAddress.IsLoopback(address))
            throw new InvalidOperationException("This implementation stage permits loopback binding only.");
        if (ControlPort is <= 0 or > 65535 || DataPort is <= 0 or > 65535 || ControlPort == DataPort)
            throw new InvalidOperationException("Distinct valid control and data ports are required.");
        if (string.Equals(ProcessLockFile, AuthenticationKeyFile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Process lock and authentication material must be separate files.");
        if (AllowedGameInstanceIds is null || AllowedGameInstanceIds.Length == 0 || AllowedGameInstanceIds.Any(id => id == Guid.Empty) ||
            AllowedGameInstanceIds.Distinct().Count() != AllowedGameInstanceIds.Length)
            throw new InvalidOperationException("Allowed Game instances must contain explicit unique nonempty identities.");
        if (AllowedGameBuilds is null || AllowedGameBuilds.Length == 0 || AllowedGameBuilds.Any(string.IsNullOrWhiteSpace) ||
            AllowedGameBuilds.Any(build => build.Length > 128))
            throw new InvalidOperationException("Allowed Game build identities are required.");
        if (AllowedRequestKinds is null || AllowedRequestKinds.Length == 0 || AllowedRequestKinds.Any(kind => !IsRequestKind(kind)))
            throw new InvalidOperationException("Service permissions must contain only explicit supported request categories.");
        ValidateRange(MaxControlConnections, 1, 64, nameof(MaxControlConnections));
        ValidateRange(MaxDataConnections, 1, 64, nameof(MaxDataConnections));
        ValidateRange(MaxControlFrameBytes, 4096, 1024 * 1024, nameof(MaxControlFrameBytes));
        ValidateRange(MaxDataFrameBytes, 4096, 4 * 1024 * 1024, nameof(MaxDataFrameBytes));
        ValidateRange(ControlInboundCapacity, 1, 256, nameof(ControlInboundCapacity));
        ValidateRange(DataInboundCapacity, 1, 256, nameof(DataInboundCapacity));
        ValidateRange(ControlOutboundCapacity, 1, 256, nameof(ControlOutboundCapacity));
        ValidateRange(DataOutboundCapacity, 1, 256, nameof(DataOutboundCapacity));
        ValidateRange(HandshakeTimeoutMilliseconds, 100, 60_000, nameof(HandshakeTimeoutMilliseconds));
        ValidateRange(ReadTimeoutMilliseconds, 100, 300_000, nameof(ReadTimeoutMilliseconds));
        ValidateRange(WriteTimeoutMilliseconds, 100, 60_000, nameof(WriteTimeoutMilliseconds));
        ValidateRange(DrainTimeoutMilliseconds, 100, 60_000, nameof(DrainTimeoutMilliseconds));
        // Bound retained encoded-frame equivalents; parsed JSON and CLR overhead need measurement.
        var controlBytes = checked((long)MaxControlConnections * MaxControlFrameBytes *
            (ControlInboundCapacity + ControlOutboundCapacity + 3));
        var dataBytes = checked((long)MaxDataConnections * MaxDataFrameBytes *
            (DataInboundCapacity + DataOutboundCapacity + 3));
        if (controlBytes + dataBytes > 128L * 1024 * 1024)
            throw new InvalidOperationException("Combined encoded-frame retention budget must not exceed 128 MiB.");
    }

    private static bool IsRequestKind(ArchiveMessageKind kind) => kind is
        ArchiveMessageKind.HealthRequest or ArchiveMessageKind.SubmitBatch or
        ArchiveMessageKind.ResolveReceipt or ArchiveMessageKind.OwnerRequest or ArchiveMessageKind.ColdRead
        or ArchiveMessageKind.TypedOperation or ArchiveMessageKind.ConfirmReceipt;

    private static void ValidateRange(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
            throw new InvalidOperationException($"Invalid bounded deployment policy: {name}.");
    }
}
