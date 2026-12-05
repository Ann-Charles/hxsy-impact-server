using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

public sealed record CostumeServices(CharacterFashionAbilityStore Fashion, ClientFashionAbilityCatalog Catalog,
    CharacterCostumeEnchantmentStore Enchantments, ClientCostumeEnchantmentCatalog EnchantmentCatalog);
