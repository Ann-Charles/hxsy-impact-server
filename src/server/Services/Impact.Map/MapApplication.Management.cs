using Impact.Persistence.Contracts;
using Impact.Server.Persistence;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

namespace Impact.Map;

internal sealed partial class MapApplication : IServiceManagementApplication
{
    private ServerRuntimeConfiguration? operatingConfiguration;
    private async Task InitializeManagementConfigurationAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // Only the constructor's first read is a startup dependency.
                // Later reloads retain the independent business lifetime.
                var firstRead = 1;
                operatingConfiguration = new(() => ReadGameConfiguration(
                    Interlocked.Exchange(ref firstRead, 0) == 1 ? cancellationToken : lifetime.Token), Console.WriteLine);
                return;
            }
            catch (ServiceRpcException) { await Task.Delay(250, cancellationToken).ConfigureAwait(false); }
        }
    }
    private ServerConfigurationSnapshot ReadGameConfiguration(CancellationToken cancellationToken)
        => game!.InvokeAsync<object, ServerConfigurationSnapshot>(ServiceRpcOperation.GameConfigurationRead,
            Guid.NewGuid(), new { }, cancellationToken).GetAwaiter().GetResult();

    public ValueTask<ServiceManagementResult> ManageAsync(ServiceManagementRequest request)
    {
        if (ready == 0 || closed != 0 || operatingConfiguration is null)
            return ValueTask.FromResult(new ServiceManagementResult(503, ArchiveJson.ToElement(new { message = "Map 尚未就绪或正在排空。" })));
        if (request.Operation == ServiceManagementOperation.ConfigurationReload)
        {
            operatingConfiguration.Reload();
            // This is the same host-owned scene activity catalog used by all
            // scene policies. File edits are applied only by explicit reload;
            // changed placement/source membership still requires restart.
            activities?.Reload();
        }
        else if (request.Operation != ServiceManagementOperation.ConfigurationRead)
            throw new InvalidDataException("Map operator port accepts only snapshot observation/reload; Game owns online commands.");
        var current = operatingConfiguration.Current;
        return ValueTask.FromResult(new ServiceManagementResult(200, ArchiveJson.ToElement(new
        { current.Revision, configurationHash = ServerRuntimeConfiguration.ContentHash(current) })));
    }
}
