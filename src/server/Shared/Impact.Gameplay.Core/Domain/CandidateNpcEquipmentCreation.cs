namespace Impact.Server.Domain;

// NPC qualification stays source-specific; random equipment generation is shared.
// V15 reference addresses and current mappings: equipment-generation-rules-20261010.md.
public static class CandidateNpcEquipmentCreation
{
    public static InventoryItem Create(InventoryItem prototype, NpcShopEquipmentCreationPolicy policy,
        Func<int, int>? randomBelow = null)
        => CandidateEquipmentGeneration.Create(prototype, EquipmentGenerationPolicy.FromNpcShop(policy), randomBelow);
}
