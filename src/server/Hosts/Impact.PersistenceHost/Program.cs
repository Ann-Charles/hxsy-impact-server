using System.Security.Cryptography;
using Impact.PersistenceHost;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

if (args.Length > 0 && args[0] == "--service-config")
{
    var serviceArgs = (string[])args.Clone();
    serviceArgs[0] = "--config";
    return await ServiceHostRunner.RunAsync(ServiceKind.Archive, serviceArgs, new ArchiveServiceApplicationFactory());
}

if (args.Length == 2 && args[0] == "--health")
    return await Impact.Server.Persistence.Archive.ArchiveHealthCommand.RunAsync(Path.GetFullPath(args[1]));

if (args.Length is <2 or >3 || args[0] != "--config" || args.Length==3 && args[2]!="--upgrade-schema")
{
    Console.Error.WriteLine("Usage: Impact.PersistenceHost --service-config <ignored Archive service .local.json> [--validate-config]; legacy: --config <native .local.json> [--upgrade-schema], --health <workspace>");
    return 2;
}

byte[]? key = null;
try
{
    var options = ArchiveHostOptions.Load(args[1]);
    if(args.Length==3)
    {
        await using var databases=Impact.Server.Persistence.BusinessRuntimeSettings.Load(options.Workspace);
        ArchivePersistenceSchema.Install(databases.Business.ForArchiveExecution());
        ArchivePersistenceSchema.InstallOperations(databases.Mall.ForArchiveExecution());
        Console.WriteLine("Explicit Archive receipt/owner schema upgrade completed.");return 0;
    }
    key = options.LoadAuthenticationKey();
    var identity = ArchiveProcessIdentity.Create();
    using var processLease = ArchiveProcessLease.Acquire(options.ProcessLockFile, identity);
    using var shutdown = new CancellationTokenSource();
    using var stopSignal=new ArchiveShutdownSignal(shutdown);
    ConsoleCancelEventHandler onCancel = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        shutdown.Cancel();
    };
    Console.CancelKeyPress += onCancel;
    try
    {
        await using var composition=new ArchiveComposition(options);
        await using var host = new ArchiveFoundationHost(options, identity, key,composition.Dispatcher);
        await host.RunAsync(shutdown.Token);
    }
    finally
    {
        Console.CancelKeyPress -= onCancel;
    }
    return 0;
}
catch (Exception error)
{
    // Exception text can include local material or untrusted frame values. Do not echo it.
    Console.Error.WriteLine($"Archive startup/runtime failed ({error.GetType().Name}); check the ignored configuration and endpoint ownership.");
    return 1;
}
finally
{
    if (key is not null)
        CryptographicOperations.ZeroMemory(key);
}
