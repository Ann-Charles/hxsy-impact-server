using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Game;

// Bounded terminal observations before actor admission: no writer granted, or
// actual writer release plus an optional authenticated Map reservation refusal.
internal sealed class GameZoneEntryRejections(ServiceInstanceIdentity game, int maximum = 256)
{
    private sealed record Entry(string Hash, GameZoneEntryEarlyRejection Receipt);
    private readonly object gate = new();
    private readonly Dictionary<GatewayConnectionIdentity, Entry> entries = [];
    private readonly Queue<GatewayConnectionIdentity> order = [];

    internal GameZoneEntryEarlyRejection Record(GameZoneEntryRequest request, Guid original,
        GameZoneAuthorizationFailure reason, CommonGameFenceEvidence? preparationRelease = null,
        MapActorReservationRejection? mapRejection = null)
    {
        var receipt = new GameZoneEntryEarlyRejection(game, request.Connection, original, reason)
            { PreparationRelease = preparationRelease, MapReservationRejection = mapRejection };
        receipt.Validate(game, request.Connection, original);
        if (maximum < 1 || request.ReceiveSequence != 1)
            throw new InvalidDataException("An early entry observation requires a bounded original authorization input.");
        var hash = Hash(request);
        lock (gate)
        {
            if (entries.TryGetValue(request.Connection, out var prior))
            {
                if (prior.Hash != hash || prior.Receipt != receipt)
                    throw new InvalidDataException("An early entry refusal changed its original request or result.");
                return prior.Receipt;
            }
            while (entries.Count >= maximum) entries.Remove(order.Dequeue());
            entries.Add(request.Connection, new(hash, receipt)); order.Enqueue(request.Connection);
            return receipt;
        }
    }

    internal GameZoneEntryEarlyRejection? Replay(GameZoneEntryRequest request, Guid original)
    {
        var hash = Hash(request);
        lock (gate)
        {
            if (!entries.TryGetValue(request.Connection, out var entry)) return null;
            if (entry.Hash != hash || entry.Receipt.EntryOperationId != original)
                throw new InvalidDataException("A refused Zone generation cannot change or reauthorize its original input.");
            return entry.Receipt;
        }
    }

    internal GameZoneEntryEarlyRejection? Observe(GameZoneEntryResolveRequest request)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(request.Connection, out var entry)) return null;
            if (entry.Receipt.EntryOperationId != request.OriginalEntryRequestId)
                throw new InvalidDataException("An early refusal observation changed its original entry root.");
            return entry.Receipt;
        }
    }

    private static string Hash(GameZoneEntryRequest request)
        => Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(request))));
}
