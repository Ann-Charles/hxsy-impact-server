using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Service.Transport;

namespace Impact.Map;

internal sealed partial class MapCommonRpcHandler
{
    private void SignalTransfer(MapRouteBinding binding, MapGameTransferIntent transfer)
    {
        var route = FindRoute(binding);
        lock (route.Gate)
        {
            if (route.Transfer is { } previous && previous != transfer)
                throw new InvalidDataException("Original route changed its completed transfer root.");
            route.Transfer = transfer; route.PendingMenuExitAt = null;
            // Stop at this original FIFO. CloseRoute waits for the native turn
            // and any background event/recovery turn to unwind before capture.
            route.Connection?.EndInput();
        }
        if (route.Session.IsCompletedSuccessfully) _ = ObserveMenuRetirementAsync(route);
    }

    private async Task<MapGameBusinessResult> SubmitGameBusinessAsync(MapGameBusinessRequest source)
    {
        var originalHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            ArchiveJson.Canonicalize(ArchiveJson.ToElement(source)))).ToLowerInvariant();
        var requestId = source.OperationId;
        var resolve = false;
        while (true)
        {
            if (game.TargetIdentity != originalGame)
                throw new InvalidDataException("Original Game business cannot move to another authority instance.");
            try
            {
                if (!resolve)
                    return await game.InvokeAsync<MapGameBusinessRequest, MapGameBusinessResult>(ServiceRpcOperation.GameZoneBusiness,
                        requestId, source, CancellationToken.None).ConfigureAwait(false);
                var observed = await game.InvokeAsync<MapGameBusinessResolveRequest, MapGameBusinessResult?>(
                    ServiceRpcOperation.GameZoneBusinessResolve, Guid.NewGuid(),
                    new(source.Binding, source.OperationId, source.SourceSequence, originalHash), CancellationToken.None).ConfigureAwait(false);
                if (observed is not null) return observed;
                // Only the same semantic root may be re-observed. Unknown is
                // retained; no timeout causes a new purchase or random roll.
            }
            catch (ServiceRpcException error)
            {
                if (error.MayHaveExecuted && error.InnerException is not OperationCanceledException) resolve = true;
                else if (!error.MayHaveExecuted) requestId = Guid.NewGuid();
            }
            catch (System.Net.Sockets.SocketException) { }
            await Task.Delay(250).ConfigureAwait(false);
        }
    }
}
