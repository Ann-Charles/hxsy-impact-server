using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class InventoryStore
{
    private InventoryMoveResult MoveInMemory(CharacterAssetCoordinator assets, long account, long character,
        Func<InventorySnapshot, (InventorySlot Source, InventorySlot Target)> resolve, bool automaticUnequip,
        int quantity, PlayerWeaponResourceStore? attributes, Func<CharacterInitialProfile, uint>? healthProjection,
        WeaponAttributePercentages? active, bool requireReceipt, Action<CharacterInitialProfile, Action>? commitMemory)
    {
        InventoryMoveResult? proposal = null;
        return assets.Mutate<InventoryMoveResult>(account, character, context =>
        {
            var before = context.State.Inventory;
            var (source, target) = resolve(before);
            var moved = PlanMove(context, character, source, target, quantity, automaticUnequip);
            var profile = context.State.Profile;
            if (ChangesCombatEquipment(before, moved.Snapshot) || requireReceipt)
            {
                if (attributes is null)
                    throw new InventoryOperationException(InventoryError.EquipmentUnverified, "Online equipment requires the common attribute proposal.");
                var rebuilt = attributes.RecalculateSnapshot(profile, before, moved.Snapshot, active, healthProjection);
                if (commitMemory is null)
                    throw new InventoryOperationException(InventoryError.EquipmentUnverified, "Online equipment requires an atomic scene profile commit.");
                profile = rebuilt.PersistentProfile;
                moved = moved with { EquipmentReceipt = rebuilt.Receipt };
            }
            moved = moved with { Before = before };
            proposal = moved;
            return new(moved.Snapshot, profile, moved)
            {
                Changed = !before.Items.SequenceEqual(moved.Snapshot.Items)
                    || !before.Containers.SequenceEqual(moved.Snapshot.Containers) || profile != context.State.Profile
            };
        }, commitMemory: commitMemory is null ? null : accept => commitMemory(proposal!.EquipmentReceipt!.Profile, accept));
    }

    // Reused by other accepted character proposals (for example task equip).
    // Identity allocation is staged by the owning asset context until admission.
    public InventoryMoveResult PlanMove(CharacterAssetMutationContext context, long character,
        InventorySlot source, InventorySlot target, int quantity = 0, bool automaticUnequip = false)
    {
        var before = context.State.Inventory;
        var sourceContainer = before.Containers.SingleOrDefault(c => c.Id == source.ContainerId);
        var targetContainer = automaticUnequip ? null : before.Containers.SingleOrDefault(c => c.Id == target.ContainerId);
        if (sourceContainer?.Kind == InventoryContainerKind.BagExpansion || targetContainer?.Kind == InventoryContainerKind.BagExpansion)
        {
            var personal = (sourceContainer?.Kind == InventoryContainerKind.BagExpansion && sourceContainer.GroupId == 4)
                || (targetContainer?.Kind == InventoryContainerKind.BagExpansion && targetContainer.GroupId == 4);
            return BagExpansionInventory.Move(before, character, source, target, automaticUnequip, quantity, GetDefinition,
                personal ? InventoryContainerKind.Bank : InventoryContainerKind.Bag,
                InventoryContainerKind.BagExpansion, personal ? (ushort)4 : (ushort)0);
        }
        var items = before.Items.ToDictionary(i => i.InstanceId);
        void RelocateMemory(InventoryItem item, InventorySlot destination)
            => items[item.InstanceId] = items[item.InstanceId] with { ContainerId = destination.ContainerId, Slot = destination.Slot };
        void QuantityMemory(InventoryItem item, int amount)
        {
            if (amount == 0) items.Remove(item.InstanceId);
            else items[item.InstanceId] = items[item.InstanceId] with { Quantity = amount };
        }
        InventoryItem InsertMemory(InventoryItem item)
        {
            var inserted = item with { InstanceId = context.AllocateItem() };
            if (inserted.InstanceId <= 0 || !items.TryAdd(inserted.InstanceId, inserted))
                throw new InvalidDataException("Reserved inventory identity is invalid or duplicated.");
            return inserted;
        }
        return MoveCore(before, character, source, target, quantity, automaticUnequip,
            (container, slot, item) => ValidateEquipment(context.State, container, slot, item),
            (container, snapshot, definition) => ResolveEquipmentSlot(container, snapshot, definition,
                context.State.Profile.ClassMask, context.State.Profile.SecondaryClassMask),
            RelocateMemory, QuantityMemory, InsertMemory,
            () => new(before.Containers, Array.AsReadOnly(items.Values.OrderBy(i => i.ContainerId).ThenBy(i => i.Slot).ToArray())));
    }

    internal InventorySnapshot PlanEquipOwnedTemplates(CharacterAssetMutationContext context, long character,
        IReadOnlyList<uint> templates)
        => EquipOwnedTemplatesCore(context.State.Inventory, templates, (current, source, target) =>
            PlanMove(context with { State = context.State with { Inventory = current } }, character, source, target).Snapshot);

    private void ValidateEquipment(CharacterAssetSnapshot state, InventoryContainer container, ushort slot, InventoryItem item)
    {
        if (container.Kind != InventoryContainerKind.Equipment) return;
        var definition = Definition(item.TemplateId);
        ValidateEquipmentDefinition(container, slot, item, definition);
        ValidateEquipmentRequirements(container, slot, definition, state.Profile.ClassMask, state.Profile.SecondaryClassMask,
            state.Profile.Level, state.EquipmentEligibility?.BodyType);
        EquipmentQualificationStore.Validate(definition, state.Profile, state.Inventory, state.EquipmentEligibility, scoreCatalog);
    }

    internal void ValidateEquipmentSnapshot(CharacterAssetSnapshot state)
    {
        foreach (var container in state.Inventory.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment))
            foreach (var item in state.Inventory.Items.Where(i => i.ContainerId == container.Id))
                ValidateEquipment(state, container, item.Slot, item);
    }

    public static bool ChangesCombatEquipment(InventorySnapshot before, InventorySnapshot after)
    {
        var groups = before.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment
                && (c.GroupId == 1 || InventoryEquipmentScope.IsCombatEquipmentGroup(c.GroupId))
                || c.Kind == InventoryContainerKind.WeaponGem)
            .Select(c => c.Id).ToHashSet();
        return !before.Items.Where(i => groups.Contains(i.ContainerId)).OrderBy(i => i.InstanceId)
            .SequenceEqual(after.Items.Where(i => groups.Contains(i.ContainerId)).OrderBy(i => i.InstanceId));
    }

    public static InventorySnapshot PlanDiscard(InventorySnapshot before, long character, InventorySlot source, int quantity)
    {
        if (ValidateSlot(before, source).Kind != InventoryContainerKind.Bag)
            throw new InventoryOperationException(InventoryError.EquipmentUnverified);
        var item = before.Items.SingleOrDefault(i => i.ContainerId == source.ContainerId && i.Slot == source.Slot)
            ?? throw new InventoryOperationException(InventoryError.EmptySource);
        if (item.CharacterId != character) throw new InvalidDataException("Inventory discard owner differs.");
        // Active .58 discard UI callers pass zero for the whole stack.
        var amount = quantity == 0 ? item.Quantity : quantity;
        if (amount < 1 || amount > item.Quantity) throw new InventoryOperationException(InventoryError.InvalidQuantity);
        return new(before.Containers, Array.AsReadOnly(before.Items
            .Where(i => i.InstanceId != item.InstanceId || amount != item.Quantity)
            .Select(i => i.InstanceId == item.InstanceId ? i with { Quantity = i.Quantity - amount } : i).ToArray()));
    }
}
