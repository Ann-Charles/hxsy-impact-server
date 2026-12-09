using Impact.Server.Domain;

namespace Impact.Server.Persistence.ClientData;

public sealed partial class ClientStrengtheningAttributeCatalog
{
    private readonly ClientMountCatalog mounts = new(resources, new CurrentSkillEffectCatalog(resources).Programs);

    private StrengthenedEquipmentDefinition LoadMountDefinition(ItemDefinition item)
    {
        // A mount is an equipped ride source, not strengthened armor. Its use
        // effect is owned by the existing Map mount lifecycle only while riding.
        var mount = mounts.Get(item.Id);
        var source = resources.GetByClientId("C_ItemMall.ini", item.Id).Count > 0 ? "C_ItemMall.ini" : "C_Item.ini";
        var fields = Fields(source, item.Id, 69);
        if (item.EquipmentGroup != 0 || item.EquipmentSlot != 16 || Number(fields[14]) != 0
            || Enumerable.Range(23, 4).Any(index => !string.IsNullOrWhiteSpace(fields[index]))
            || Number(fields[37]) != 0 || Enumerable.Range(40, 11).Any(index => Number(fields[index]) != 0))
            throw new InvalidDataException($"mount-equipment/{item.Id}: permanent-attribute-or-additional-condition-unmapped");
        return new(item.Id, StrengthEquipmentKind.Mount, EquipmentAttributeValues.Zero, [], [],
            $"Impact58 current type41/group0/slot16; zero canonical permanent attributes; ride effect={mount.EffectId} remains Map-owned; {mount.Provenance}");
    }

    private StrengthenedItemContribution BuildMount(CharacterInitialProfile profile, InventoryContainer group, InventoryItem instance)
    {
        var item = items(instance.TemplateId) ?? throw new InvalidDataException("mount-equipment/template-unavailable");
        if (group.Kind != InventoryContainerKind.Equipment
            || (group.GroupId != profile.ActiveEquipmentGroup && group.GroupId != InventoryEquipmentScope.LockedEquipmentGroup)
            || group.Capacity <= 16
            || instance.ContainerId != group.Id || instance.Slot != 16 || instance.Quantity != 1
            || item.ItemType != 41 || item.EquipmentGroup != 0 || !item.AllowsEquipmentSlot(instance.Slot)
            || profile.Level < item.RequiredLevel || item.MaximumLevel != 0 && profile.Level > item.MaximumLevel
            || item.RequiredClassMask != 0 && (item.RequiredClassMask & (profile.ClassMask | profile.SecondaryClassMask)) == 0)
            throw new InvalidDataException($"mount-equipment/{instance.TemplateId}: group-slot-count-or-requirement-invalid");
        ItemDurability.ValidateWire(instance, item);
        if (instance.Enchantments is not null || ReadCombinations(instance).Count != 0
            || instance.StrengthLevel != 0 || instance.StrengthPotential != 0 || instance.StrengthMultiplier != 1f)
            throw new InvalidDataException($"mount-equipment/{instance.TemplateId}: strengthening-or-enchantment-state-unmapped");
        return new(instance, GetDefinition(instance.TemplateId), new(0, 100, 0), EquipmentAttributeValues.Zero, [], true);
    }
}
