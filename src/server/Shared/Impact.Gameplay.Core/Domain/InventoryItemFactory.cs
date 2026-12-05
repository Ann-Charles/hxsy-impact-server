namespace Impact.Server.Domain;

// The resource definition owns base state. Business sources apply their qualified quality
// policy afterwards; shop random quality and neutral drop quality are deliberately distinct.
public static class InventoryItemFactory
{
    // Call after the business source has resolved binding/expiry and reward eligibility.
    public static InventoryItem CreateEquipment(ItemDefinition definition, EquipmentGenerationDefinition generation,
        long characterId = 0, Func<int, int>? randomBelow = null)
    {
        if (definition.Id != generation.TemplateId || definition.ItemType != generation.ItemType ||
            definition.RequiredLevel != generation.RequiredLevel || !definition.EffectIds.SequenceEqual(generation.FixedEffectIds))
            throw new InvalidDataException("Equipment generation template differs from the item definition.");
        return CandidateEquipmentGeneration.Create(CreateBase(definition, characterId), generation.Policy, randomBelow);
    }

    public static InventoryItem CreateBase(ItemDefinition definition, long characterId = 0)
    {
        if (definition.Id == 0 || definition.MaxStack < 1)
            throw new InvalidDataException("Invalid item creation definition.");
        if (definition.ItemType == 56 && definition.BagExpansionCapacity == 0)
            throw new InvalidDataException($"Expansion template={definition.Id}: missing unique capacity or mixed unsupported parameters.");
        ItemLifetime.RequireCreation(definition);
        return new(0, characterId, 0, 0, definition.Id, 1, definition.InitialDurability, 0,
            definition.WireUsesDurability ? ItemDurability.InitialMaximum(definition) : (ushort)1)
        {
            // Nonwhite static families (including costumes) still need their
            // instance quality for native slot icons. A qualified source can
            // override this afterwards; this does not generate any affixes.
            QualityCode = definition.QualityCode == 0 ? null : definition.QualityCode
        };
    }
}
