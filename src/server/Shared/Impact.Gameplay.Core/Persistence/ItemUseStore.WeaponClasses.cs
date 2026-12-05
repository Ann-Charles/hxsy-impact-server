using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed record WeaponClassResetResult(InventorySnapshot Before, InventorySnapshot After, WeaponClassCommit ClassChange)
{
    public QuestEventCommit? QuestCredit { get; init; }
}

public sealed partial class ItemUseStore
{
    public WeaponClassResetDefinition? WeaponClassReset(uint id) => plans?.Invoke(id, ItemUseRequestKind.Normal).WeaponClassReset;

    public WeaponClassResetResult UseWeaponClassReset(Character character, InventorySlot source, uint templateId,
        long nowUtcMs, CharacterProgressStore progress, ClientSkillCatalog skills,
        PlayerWeaponResourceStore? attributes = null, WeaponAttributePercentages? activeAttributePercentages = null,
        ClientAdventureRoadEffectCatalog? roads = null)
    {
        RequireTime(nowUtcMs);
        progress.RequireWeaponClassDatabase(inventory, attributes);
        if (!databasePath.SameDatabase(progress.DatabasePath))
            throw new InvalidDataException("Item reset and class progress databases differ.");
        var definition = WeaponClassReset(templateId) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition,
            plans?.Invoke(templateId, ItemUseRequestKind.Normal).Diagnostic);
        using var db = BusinessDatabase.OpenForCharacter(databasePath, character.Id); using var tx = db.BeginTransaction(deferred: false);
        var profile = CharacterProgressStore.ReadWeaponClassProfile(db, tx, character);
        var before = InventoryStore.ReadSnapshot(db, tx, character.Id);
        var container = before.Containers.SingleOrDefault(c => c.Id == source.ContainerId)
            ?? throw new ItemUseOperationException(ItemUseError.UnknownContainer);
        if (container.Kind != InventoryContainerKind.Bag) Reject(ItemUseError.NotBag);
        if (source.Slot >= container.Capacity) Reject(ItemUseError.InvalidSlot);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new ItemUseOperationException(ItemUseError.EmptySource);
        if (item.TemplateId != templateId) Reject(ItemUseError.TemplateMismatch);
        var itemDefinition = inventory.GetDefinition(templateId) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        ValidateClassReset(item, itemDefinition, profile, definition, skills);
        // Reset vouchers consume one even when static bit1 is set. The generic
        // reusable-HP candidate policy is not proof that a class voucher is reusable.
        InventoryConsumptionStore.ConsumeInstance(db, tx, character.Id, item, 1);
        var changed = CharacterProgressStore.ApplyWeaponClassInTransaction(db, tx, character, profile,
            profile.ClassMask, 0, 0, inventory, attributes, activeAttributePercentages, roads);
        var after = InventoryStore.ReadSnapshot(db, tx, character.Id);
        tx.Commit();
        return new(before, after, changed);
    }

    private static void ValidateClassReset(InventoryItem item, ItemDefinition itemDefinition,
        CharacterInitialProfile profile, WeaponClassResetDefinition definition, ClientSkillCatalog skills)
    {
        if (definition.ItemId != item.TemplateId || itemDefinition.Id != item.TemplateId || itemDefinition.WireUsesDurability
            || definition.MaximumStack != itemDefinition.MaxStack || definition.MaximumStack is < 1 or > ushort.MaxValue
            || item.Quantity < 1 || item.Quantity > definition.MaximumStack) Reject(ItemUseError.MalformedDefinition);
        if (profile.CurrentHp == 0) Reject(ItemUseError.Dead);
        if (!profile.HasQualifiedEudemonStage || profile.SurvivalGhostMode != ushort.MaxValue
            || profile.Level < skills.WeaponClassPolicy().MinimumLevel || profile.Level < definition.RequiredLevel
            || profile.Level < itemDefinition.RequiredLevel
            || definition.MaximumLevel > 0 && profile.Level > definition.MaximumLevel
            || itemDefinition.MaximumLevel > 0 && profile.Level > itemDefinition.MaximumLevel
            || !ClassAllowed(profile.ClassMask, definition.ClassMask) || !ClassAllowed(profile.ClassMask, itemDefinition.ClassMask)
            || (profile.EffectiveCharacterStateFlags & 1) == 0 || profile.SecondaryClassMask == 0)
            Reject(ItemUseError.RequirementNotMet, "secondary-reset-level/state/qualification-or-empty-class");
        if (!skills.Classes.Any(c => c.ClassMask == profile.ClassMask)
            || !skills.Classes.Any(c => c.ClassMask == profile.SecondaryClassMask))
            Reject(ItemUseError.InvalidProfile, "missing-current-weapon-class-definition");
    }
}
