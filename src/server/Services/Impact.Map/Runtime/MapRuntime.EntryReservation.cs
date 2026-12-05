using Impact.Persistence.Contracts;
using Impact.Service.Contracts;
using Impact.Server.Persistence;
using System.Security.Cryptography;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    public MapActorReservationResult ReserveActorForEntry(Guid operation, MapActorSeed seed)
    {
        seed.Owner.Validate(); seed.Connection.Validate();
        if (operation == Guid.Empty || seed.Owner.Authority != game)
            throw new InvalidDataException("Reservation requires its real original Game operation and owner.");
        var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(seed)))).ToLowerInvariant();
        try { return new(PrepareActor(operation, seed), null); }
        catch (Exception error) when (EntryQualificationFailures.IsCertain(error) || error is IOException)
        {
            lock (admissionGate)
            {
                // A partial factory or another reservation for this owner is
                // still real responsibility. Never turn it into 'no actor'.
                if (preparations.ContainsKey(operation) || admittedOwners.ContainsKey(seed.Owner.Key)
                    || actors.Values.Any(actor => actor.Operation == operation || actor.Seed.Owner == seed.Owner)) throw;
                retiredOwnerEpochs.AddOrUpdate(seed.Owner.Key, seed.Owner.Epoch,
                    (_, previous) => Math.Max(previous, seed.Owner.Epoch));
            }
            return new(null, new(identity, seed.Owner, operation, hash));
        }
    }
}
