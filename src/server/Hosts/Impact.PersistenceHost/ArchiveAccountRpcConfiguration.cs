using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.PersistenceHost;

// Modern Login -> Archive permission/key policy. This is never a PG target or
// an operator/native Game-v2 authentication file.
internal sealed record ArchiveAccountRpcConfiguration
{
    public required string BindAddress {get;init;}
    public required int Port {get;init;}
    public required string AuthenticationKeyFile {get;init;}
    public required ServicePeerAuthorization[] AllowedLoginPeers {get;init;}
    public int MaximumConnections {get;init;}=16;
    public int MaximumPendingRequests {get;init;}=256;
    public long MaximumRetainedBytes {get;init;}=16L*1024*1024;
    public int HandshakeTimeoutMilliseconds {get;init;}=5000;
    public int WriteTimeoutMilliseconds {get;init;}=10000;

    internal static ArchiveAccountRpcConfiguration Load(ServiceHostContext context,ArchiveHostOptions native)
    {
        var path=context.Options.ApplicationConfigurationFile
            ?? throw new InvalidDataException("Archive account RPC requires its separate ignored application configuration.");
        var options=new JsonSerializerOptions {PropertyNameCaseInsensitive=true,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            Converters={new JsonStringEnumConverter(allowIntegerValues:false)}};
        var value=JsonSerializer.Deserialize<ArchiveAccountRpcConfiguration>(File.ReadAllText(path),options)
            ?? throw new InvalidDataException("Archive account RPC configuration is empty.");
        if(!IPAddress.TryParse(value.BindAddress,out var address) || !IPAddress.IsLoopback(address)
            || value.Port is <=0 or >65535 || value.Port==context.Options.ManagementPort
            || value.Port==native.ControlPort || value.Port==native.DataPort
            || value.MaximumConnections is <1 or >64 || value.MaximumPendingRequests is <16 or >4096
            || value.MaximumRetainedBytes is <65536 or >128L*1024*1024
            || value.HandshakeTimeoutMilliseconds is <100 or >60000 || value.WriteTimeoutMilliseconds is <100 or >60000
            || value.AllowedLoginPeers is not {Length:>0 and <=64})
            throw new InvalidDataException("Archive account RPC requires a distinct bounded loopback endpoint and Login ACL.");
        foreach(var peer in value.AllowedLoginPeers)
        {
            if(peer is null || peer.Kind!=ServiceKind.Login || peer.DeploymentId==Guid.Empty || peer.InstanceId==Guid.Empty
                || string.IsNullOrEmpty(peer.BuildHash))
                throw new InvalidDataException("Archive account RPC ACL requires a real Login deployment and explicit source build.");
            ArchiveValidation.RequireSha256(peer.BuildHash);
        }
        var keyPath=Path.GetFullPath(value.AuthenticationKeyFile,Path.GetDirectoryName(path)!);
        RequireRuntimePath(Path.Combine(context.Options.Workspace,"work","runtime"),keyPath);
        if(new[]{path,context.Options.ConfigurationFile,context.Options.ManagementAuthenticationKeyFile,
            context.Options.NativeArchiveConfigurationFile!,
            native.AuthenticationKeyFile,native.ProcessLockFile,context.Options.ProcessLockFile,context.Options.StateFile}
            .Any(existing=>keyPath.Equals(existing,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Archive account RPC service material must remain separate from configuration, operator, v2 and lease files.");
        return value with {AuthenticationKeyFile=keyPath};
    }

    internal byte[] LoadKey()
    {
        var file=new FileInfo(AuthenticationKeyFile);
        if(!file.Exists || file.Length>4096)throw new InvalidDataException("Archive account RPC authentication material is missing or exceeds its limit.");
        byte[] key;
        try {key=Convert.FromBase64String(File.ReadAllText(AuthenticationKeyFile).Trim());}
        catch(FormatException) {throw new InvalidDataException("Archive account RPC authentication material must be local base64 data.");}
        if(key.Length is >=32 and <=128)return key;
        CryptographicOperations.ZeroMemory(key);
        throw new InvalidDataException("Archive account RPC authentication material must contain 32 to 128 bytes.");
    }

    private static void RequireRuntimePath(string root,string path)
    {
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));path=Path.GetFullPath(path);
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Archive account RPC key must remain in ignored work/runtime.");
        for(string? current=path;current is not null;current=Path.GetDirectoryName(current))
            if((File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Archive account RPC key cannot follow a reparse alias.");
    }
}
