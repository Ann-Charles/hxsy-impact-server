using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record WeaponExpertServices(CharacterWeaponExpertStore Store, ClientWeaponExpertCatalog Catalog,
    ClientWeaponExpertEffectCatalog Effects);
