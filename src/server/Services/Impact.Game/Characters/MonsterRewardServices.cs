using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record MonsterRewardServices(ClientMonsterRewardCatalog Catalog, MonsterRewardStore Store);
