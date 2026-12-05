using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record AdventureRoadServices(CharacterAdventureRoadStore Store, ClientAdventureRoadEffectCatalog Effects);
