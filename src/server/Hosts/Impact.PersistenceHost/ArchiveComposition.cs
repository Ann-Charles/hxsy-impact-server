using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Domain;

namespace Impact.PersistenceHost;

internal sealed class ArchiveComposition : IAsyncDisposable
{
    private readonly BusinessRuntimeSettings databases;
    private readonly ServerRuntimeConfiguration? configuration;
    private readonly ItemMallManagementStore? mallManagement;
    internal ArchivePersistenceDispatcher Dispatcher { get; }
    internal ArchiveComposition(ArchiveHostOptions options)
    {
        databases = BusinessRuntimeSettings.Load(options.Workspace);
        var business = databases.Business.ForArchiveExecution(); var mall = databases.Mall.ForArchiveExecution();
        try
        {
            ArchivePersistenceSchema.RequireReady(business); ArchivePersistenceSchema.RequireOperationsReady(mall);
            var resources = ClientResourceCatalog.OpenDirectory(ClientResourceIdentity.DataDirectory(options.Workspace),
                options.CatalogSha256, options.ResourceIndexSha256);
            _ = resources.GetPackageResources(); // Validate the actual canonical source before advertising readiness.
            var items = new ClientItemCatalog(new ClientDataCatalog(resources), resources);
            var runtimeConfiguration = new ServerRuntimeConfiguration(business);
            configuration = runtimeConfiguration;
            var management = new ItemMallManagementStore(mall);
            mallManagement = management;
            var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new ClientMainWeaponCatalog(resources));
            ArchiveCharacterOperations.Configure(items.GetItem, target => NativeQuestStore.CreateCurrent(target, resources,
                new(target, items.GetItem), equipment, configuration: runtimeConfiguration));
            ArchiveAssetBusinessOperations.Configure(resources, items, target => new ItemMallStore(target,
                new(target, items.GetItem), management, runtimeConfiguration));
            var executor = new ArchiveBusinessExecutor(business, mall, runtimeConfiguration, management);
            Dispatcher = new(business, executor.ExecuteAsync, options.BackgroundWorkers, options.ForegroundWorkers,
                options.MaximumRequests, catalogSha256: options.CatalogSha256, resourceIndexSha256: options.ResourceIndexSha256,
                policyVersion: options.PolicyVersion, serviceAccounts: (carrier, service) =>
                    executor.ExecuteServiceAccountAsync(carrier, service.Call, service.Source, service.Target));
        }
        catch
        {
            mallManagement?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            configuration?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            databases.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }
    internal ServerConfigurationSnapshot ReadConfiguration(bool reload)
    {
        if (reload) configuration!.Reload();
        return configuration!.Current;
    }
    internal ManagedMallSnapshot ReadMall(bool reload)
    {
        if (reload) mallManagement!.Reload();
        return mallManagement!.Snapshot();
    }
    public async ValueTask DisposeAsync()
    {
        await Dispatcher.DisposeAsync();
        if (mallManagement is not null) await mallManagement.DisposeAsync();
        if (configuration is not null) await configuration.DisposeAsync();
        await databases.DisposeAsync();
    }
}
