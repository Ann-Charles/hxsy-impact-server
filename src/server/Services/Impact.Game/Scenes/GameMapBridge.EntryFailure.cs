using Impact.Server.Hosting;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private void MarkEntryCleanupPending(GameZoneEntryRequest request, Guid operation)
    {
        if (routes.TryGetValue(request.Connection, out var route) && route.Request == operation)
            route.RejectionCleanupPending = true;
    }
    private EarlyEntryRejectedException RejectUnownedEntry(GameZoneEntryRequest request, Guid operation,
        GameZoneAuthorizationFailure reason)
    {
        lock (ingress)
        {
            var receipt = earlyEntryRejections.Record(request, operation, reason);
            if (routes.TryGetValue(request.Connection, out var current) && current.Request == operation)
                routes.TryRemove(new KeyValuePair<GatewayConnectionIdentity, RouteEntry>(request.Connection, current));
            return new(receipt);
        }
    }
    private async Task<EarlyEntryRejectedException> RejectPreparationAsync(GameZoneEntryRequest request,
        Guid operation, GameZoneEntryReservation selection, MapEntryPreparation preparation,
        MapActorReservationRejection? mapRejection = null)
    {
        MarkEntryCleanupPending(request, operation);
        CommonGameFenceEvidence? release = null;
        var reason = GameZoneAuthorizationFailure.PreparationRejectedBeforeAssets;
        if (preparation.Owner is { } owner)
        {
            // A successful release includes all already accepted memory work.
            // Failure/unknown here must retain the original entry task/route.
            await server.AbortMapSeedAsync(owner, request.Connection);
            var actual = server.MapAssets.CaptureCommonReleasedOwner(owner)
                ?? throw new InvalidDataException("Failed preparation has no actual Archive release receipt.");
            release = new(owner, CommonGameFenceEvidenceKind.ReleasedByArchive,
                new(ServiceKind.Archive, archiveDeployment, actual.ArchiveInstanceId),
                Stage(operation, "entry-preparation-release"), Hash(actual.Receipt));
            reason = mapRejection is null ? GameZoneAuthorizationFailure.PreparationOwnerReleased
                : GameZoneAuthorizationFailure.MapReservationOwnerReleased;
        }
        else if (preparation.AssetsStarted)
            throw new InvalidDataException("Partial cold acquisition is not proof of an unowned entry.");

        if (preparation.Owner is { } detached) ForgetBusinessOwner(detached);

        GameZoneEntryEarlyRejection rejected;
        lock (ingress)
        {
            rejected = earlyEntryRejections.Record(request, operation, reason, release, mapRejection);
            if (routes.TryGetValue(request.Connection, out var current) && current.Request == operation)
                routes.TryRemove(new KeyValuePair<GatewayConnectionIdentity, RouteEntry>(request.Connection, current));
        }
        if (preparation.Owner is { } retired)
        {
            server.MapAssets.ForgetReleasedEntryOwner(retired);
        }
        await server.MapCharacters.ReturnFailedEntryAsync(selection, request.Connection.ConnectionId,
            request.Connection.ConnectionGeneration, preparation.MapClientId);
        return new(rejected);
    }
}
