using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence.Archive;

public sealed record GameArchiveConfiguration
{
    public required string Host {get;init;}
    public required int ControlPort {get;init;}
    public required int DataPort {get;init;}
    public required Guid GameInstanceId {get;init;}
    public required string GameBuild {get;init;}
    public required string AuthenticationKeyFile {get;init;}
    public required string CatalogSha256 {get;init;}
    public required string ResourceIndexSha256 {get;init;}
    public string PolicyVersion {get;init;}="mmo-foundation-v1";
    public int PersistenceWorkers {get;init;}=4;
    public int ForegroundCapacity {get;init;}=8;
    public int MaximumQueued {get;init;}=256;
    public string PendingJournalDirectory {get;init;}="archive-pending";
    internal static async Task<ArchiveBusinessGateway> ConnectAsync(string workspace,CancellationToken cancellationToken,string clientRole="game",
        Impact.Service.Contracts.ServiceInstanceIdentity? serviceIdentity=null, string? serviceBuildHash=null)
    {
        var path=Path.Combine(workspace,"work/runtime/game-archive.local.json");
        if(!File.Exists(path))throw new InvalidDataException("Game requires game-archive.local.json; local business PG fallback is forbidden.");
        if(new FileInfo(path).Length>65536)throw new InvalidDataException("Game Archive configuration exceeds its bound.");
        var config=JsonSerializer.Deserialize<GameArchiveConfiguration>(File.ReadAllText(path),new JsonSerializerOptions{
            PropertyNameCaseInsensitive=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow})??throw new InvalidDataException("Empty Game Archive configuration.");
        ArchiveValidation.RequireSha256(config.CatalogSha256);ArchiveValidation.RequireSha256(config.ResourceIndexSha256);
        if(config.PersistenceWorkers is <1 or >64 || config.ForegroundCapacity is <1 or >64 || config.MaximumQueued is <16 or >4096)
            throw new InvalidDataException("Game Archive work budgets are invalid.");
        var keyPath=Path.GetFullPath(config.AuthenticationKeyFile,Path.GetDirectoryName(path)!);
        if(new FileInfo(keyPath).Length>4096)throw new InvalidDataException("Archive key size exceeds its bound.");
        var key=Convert.FromBase64String(File.ReadAllText(keyPath).Trim());ArchiveClient? client=null;
        try
        {
            if(serviceIdentity is { } identity)
            {
                identity.RequireKind(Impact.Service.Contracts.ServiceKind.Game);
                if(identity.DeploymentId!=config.GameInstanceId)
                    throw new InvalidDataException("Game Archive deployment differs from the actual Game host.");
                ArchiveValidation.RequireSha256(serviceBuildHash!);
            }
            client=new(new ArchiveClientOptions(config.Host,config.ControlPort,config.DataPort,serviceIdentity?.InstanceId??Guid.NewGuid(),serviceBuildHash??config.GameBuild,
                CharacterStore.SchemaVersion,config.CatalogSha256,config.ResourceIndexSha256,config.PolicyVersion){DeploymentId=config.GameInstanceId},key);
            var accepted=await client.ConnectAsync(cancellationToken);
            if(!accepted.PersistenceReady || !accepted.Capabilities.Contains(ArchiveCapability.TypedOperations)
                || !accepted.Capabilities.Contains(ArchiveCapability.SaveBatch) || !accepted.Capabilities.Contains(ArchiveCapability.ConfirmReceipts))
                throw new InvalidDataException("Archive lacks the installed persistent execution capabilities.");
            if(clientRole is not ("game" or "gm" or "health"))throw new ArgumentException("Unknown Archive client role.");
            var journal=new ArchiveBusinessJournal(Path.GetFullPath(Path.Combine(config.PendingJournalDirectory,clientRole),Path.GetDirectoryName(path)!),key);
            return new(client,config.Host+":"+config.ControlPort+":"+config.DataPort,journal,config.PersistenceWorkers,config.ForegroundCapacity,config.MaximumQueued);
        }
        catch {if(client is not null)await client.DisposeAsync();throw;}
        finally{CryptographicOperations.ZeroMemory(key);}
    }
}
