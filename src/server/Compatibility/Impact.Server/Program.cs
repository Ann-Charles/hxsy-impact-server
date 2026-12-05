using System.Diagnostics;
using Impact.Server.Hosting;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

var workspace = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
if (!File.Exists(Path.Combine(workspace, "AGENTS.md")))
    throw new DirectoryNotFoundException("Run from the workspace root or pass its absolute path.");
if(args.Length>1 && args[1]=="archive-health")
{
    Environment.ExitCode=await Impact.Server.Persistence.Archive.ArchiveHealthCommand.RunAsync(workspace);return;
}
// Hold the unique runtime authority through the final database/Archive drain.
// The administrative command does not start a gameplay authority.
using var authority = args.Length > 1 && args[1] == "strengthening-config" ? null : LegacyGameAuthorityLease.Acquire(workspace);
await using var databases = await BusinessRuntimeSettings.LoadForGameAsync(workspace);
Console.WriteLine($"Business storage ready: provider={databases.Provider}, business={databases.Business}, mall={databases.Mall}.");
if (args.Length > 1 && args[1] == "strengthening-config")
{
    var database = new CharacterStore(databases.Business);
    database.Initialize();
    await StrengtheningConfigurationCommand.RunAsync(database.DatabasePath, args[2..]);
    if(args.Length>2 && args[2]!="show")
    {
        var snapshot=ServerRuntimeConfiguration.Read(database.DatabasePath);
        var publication=await Impact.Service.Hosting.ServiceSnapshotPublisher.PublishAsync(workspace,
            Impact.Service.Hosting.ServiceSnapshotKind.Runtime,snapshot.Revision,ServerRuntimeConfiguration.ContentHash(snapshot));
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {committed=true,publication}));
    }
    return;
}
using var shutdown = new CancellationTokenSource();
using var shutdownSignal = new LocalServerShutdownSignal(shutdown);
Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; shutdown.Cancel(); };
await WorldComposition.RunAsync(new ServerOptions(workspace), databases, _ => { }, shutdown.Token);
