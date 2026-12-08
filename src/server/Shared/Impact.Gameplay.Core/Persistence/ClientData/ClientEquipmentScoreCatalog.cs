using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

// V15 ZoneServer 988530 candidate, adapted to current type/level/quality fields.
// Slots are current group0; this instance model has no socketed stones.
public sealed class ClientEquipmentScoreCatalog(ClientResourceCatalog resources, Func<uint, ItemDefinition?> definitions)
{
    public uint Calculate(CharacterInitialProfile profile, InventorySnapshot snapshot)
    {
        float total = 0;
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment
            && (c.GroupId == profile.ActiveEquipmentGroup || c.GroupId == InventoryEquipmentScope.LockedEquipmentGroup))
            .Select(c => c.Id).ToHashSet();
        foreach (var item in snapshot.Items.Where(i => groups.Contains(i.ContainerId)))
        {
            var definition = definitions(item.TemplateId)
                ?? throw new InvalidDataException($"Equipment score: missing client_id={item.TemplateId}.");
            // Current1404BA1C0 stores static required level in ordinary instance+380;
            // 140481EA0 returns that level when no feature190 addition is present.
            if (definition.HasUnmappedGrowthLevel)
                throw new InvalidDataException($"Equipment score: client_id={item.TemplateId} needs normalized level mapping.");
            int level = definition.RequiredLevel;
            ushort quality = item.QualityCode is > 0 ? item.QualityCode.Value : definition.QualityCode;
            level += quality switch { 2 => 3, 3 or 5 => 7, 6 => 5, _ => 0 };
            float basis = level > 0 ? MathF.Pow(level, 1.3f) + 100f : 100f;
            float rate = definition.ItemType switch
            {
                >= 1 and <= 6 => (item.AttributeQuality?.Defence ?? 100) / 100f,
                >= 7 and <= 27 => (item.AttributeQuality?.Attack ?? 100) / 100f,
                _ => 1f
            };
            if (rate == 0) rate = 1;
            float strengthen = item.StrengthLevel == 0 ? 1 : (item.StrengthLevel * item.StrengthLevel + 100f) / 100f;
            total += basis * rate * strengthen;
        }
        float actor = profile.Level == 0 ? 0 : MathF.Pow(profile.Level, 1.1f) + 100f;
        float score = actor * total / 10f;
        if (!float.IsFinite(score) || score is < 0 or >= uint.MaxValue)
            throw new InvalidDataException("Equipment score exceeds the native unsigned value.");
        return (uint)score;
    }

    public bool ContainsPartner(uint id)
    {
        if (resources.GetSourceInfo("C_Partner.ini") is not { ColumnCount: 137 } source
            || source.Sha256 != "b78f0aab54698202f61e33dad43bb8670c9d9a812be073666e0e4055b1eb2629")
            throw new InvalidDataException("Score qualification requires the current C_Partner.ini source.");
        return resources.GetByClientId("C_Partner.ini", id).Count == 1;
    }
}
