using Impact.Service.Contracts;

namespace Impact.Server.Hosting;

internal sealed class MapEntryPreparation
{
    internal bool AssetsStarted;
    internal CharacterOwnerIdentity? Owner;
    internal ushort? MapClientId;
    internal Impact.Server.Domain.EidolonSnapshot? EidolonBaseline;
}
