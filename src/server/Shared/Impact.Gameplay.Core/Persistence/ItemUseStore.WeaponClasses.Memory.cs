using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    internal CharacterAssetMutation<WeaponClassResetResult> PlanWeaponClassResetMemory(
        CharacterAssetMutationContext context, Character character, InventorySlot source, uint templateId,
        long now, CharacterProgressStore progress, ClientSkillCatalog skills, PlayerWeaponResourceStore attributes,
        WeaponAttributePercentages active, Func<CharacterInitialProfile, uint> projectHp,
        PlayerRuntimeHealth health, ClientAdventureRoadEffectCatalog? roads, NativeQuestStore? quests)
    {
        RequireTime(now); progress.RequireWeaponClassDatabase(inventory, attributes);
        if (!databasePath.SameDatabase(progress.DatabasePath)) throw new InvalidDataException("Item reset and class progress databases differ.");
        var (item, itemDefinition, live) = RequireMemoryItemSource(context, character.Id, source, templateId, 1, now, health);
        var definition = WeaponClassReset(templateId) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition,
            plans?.Invoke(templateId, ItemUseRequestKind.Normal).Diagnostic);
        if (live.ClassMask != character.ClassId) Reject(ItemUseError.InvalidProfile, "secondary-reset-owner-class-mismatch");
        ValidateClassReset(item, itemDefinition, live, definition, skills);
        var consumption = InventoryConsumptionStore.PlanInstance(character.Id, item, 1);
        var before = context.State.Inventory;
        var after = new InventorySnapshot(before.Containers, before.Items.Where(i => i.InstanceId != item.InstanceId)
            .Concat(consumption.Remaining == 0 ? [] : new[] { item with { Quantity = consumption.Remaining } }).ToArray());
        var changed = CharacterProgressStore.PlanWeaponClassProfile(context.State.Profile, live.ClassMask, 0, 0, roads);
        inventory.ValidateEquipmentSnapshot(context.State with { Inventory = after, Profile = changed });
        var rebuilt = attributes.RecalculateSnapshot(changed, before, after, active, projectHp);
        var receipt = rebuilt.Receipt with { AttributesChanged = true };
        var result = new WeaponClassResetResult(before, after,
            new(character with { ClassId = checked((int)changed.ClassMask) }, receipt.Profile, receipt));
        var proposal = new CharacterAssetMutation<WeaponClassResetResult>(after, rebuilt.PersistentProfile, result);
        if (quests is not null)
        {
            proposal = quests.RefreshReadyMemory(context, character.AccountId, character.Id, proposal, out var credit);
            proposal = proposal with { Result = result with { QuestCredit = credit } };
        }
        return proposal;
    }
}
