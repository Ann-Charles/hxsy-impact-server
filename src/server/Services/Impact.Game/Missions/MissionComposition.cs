using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Hosting;

internal static class MissionComposition
{
    internal static (QuestSessionServices Services, ClientCharacterGrowthCatalog Growth) Create(
        BusinessDatabaseTarget databasePath, ClientResourceCatalog resources, InventoryStore inventory, ClientSkillCatalog skills,
        ClientStrengtheningAttributeCatalog equipment, ClientMainWeaponStrengtheningAdapter activeEquipment,
        ServerRuntimeConfiguration configuration)
    {
        var starter = new QuestStarterEffects(resources, inventory, skills);
        var services = new QuestSessionServices(new ClientQuestCatalog(resources),
            NativeQuestStore.CreateCurrent(databasePath, resources, inventory, equipment,
                starterEffects: starter, configuration: configuration),
            activity => NativeQuestStore.CreateCurrent(databasePath, resources, inventory, equipment,
                activeEquipment: activeEquipment, activeAttributeSource: _ => activity,
                starterEffects: starter, configuration: configuration),
            starter.SceneEvents, new QuestSceneEventStore(databasePath));
        return (services, starter.Growth);
    }
}
