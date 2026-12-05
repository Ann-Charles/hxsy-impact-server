using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameWeaponGemBusiness(InventoryStore inventory, PlayerWeaponResourceStore weapons,
    ClientWeaponGemCatalog gems)
{
    internal CharacterAssetMutation<MapAssetView> Plan(ushort message, PacketReader reader,
        CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var before = context.State.Inventory;
        if (!source.Facts.ItemsAllowed || source.Facts.CurrentHp == 0)
            throw new InvalidDataException("weapon-gem-player-control-unavailable");
        var container = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.WeaponGem)
            ?? throw new InvalidDataException("weapon-gem-owned-container-unavailable");
        InventorySlot from, to;
        if (message == WeaponGemPackets.EquipRequest)
        {
            var request = WeaponGemPackets.ReadEquip(reader);
            gems.RequireSlot(context.State.Profile, request.GemSlot);
            var bag = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.Bag && c.GroupId == request.Group)
                ?? throw new InventoryOperationException(InventoryError.UnknownContainer);
            from = new(bag.Id, request.Slot); to = new(container.Id, request.GemSlot);
            var item = before.Items.SingleOrDefault(i => i.ContainerId == from.ContainerId && i.Slot == from.Slot)
                ?? throw new InventoryOperationException(InventoryError.EmptySource);
            gems.RequireItem(context.State.Profile, item);
            var definition = gems.Get(item.TemplateId);
            if ((definition.Flags & (1UL << 32)) != 0 && before.Items.Any(i => i.ContainerId == container.Id
                && i.Slot != request.GemSlot && i.TemplateId == item.TemplateId))
                throw new InvalidDataException("weapon-gem-unique-template-already-equipped");
        }
        else if (message == WeaponGemPackets.UnequipRequest)
        {
            var slot = WeaponGemPackets.ReadUnequip(reader);
            if (slot >= container.Capacity) throw new InventoryOperationException(InventoryError.InvalidSlot);
            from = new(container.Id, slot);
            var occupied = before.Items.Select(i => new InventorySlot(i.ContainerId, i.Slot)).ToHashSet();
            to = before.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).OrderBy(c => c.GroupId)
                .SelectMany(c => Enumerable.Range(0, c.Capacity).Select(slot => new InventorySlot(c.Id, checked((ushort)slot))))
                .Cast<InventorySlot?>().FirstOrDefault(slot => !occupied.Contains(slot!.Value))
                ?? throw new InventoryOperationException(InventoryError.StackFull);
        }
        else throw new InvalidDataException("Unknown weapon gem request.");
        var moved = inventory.PlanMove(context, source.Binding.Owner.Key.CharacterId, from, to);
        // Binding is applied to the same fixed instance, after complete qualification.
        var after = moved.Snapshot;
        if (message == WeaponGemPackets.EquipRequest)
            after = after with { Items = after.Items.Select(i => i.ContainerId == to.ContainerId && i.Slot == to.Slot
                && (gems.Get(i.TemplateId).Flags & 0x200) != 0
                ? i with { BindFlags = (byte)(i.BindFlags | 0x10) } : i).ToArray() };
        var rebuilt = GameEquipmentProjection.Recalculate(weapons, context.State.Profile, before, after,
            source.Facts.CurrentHp, source.Facts.MaxHp, source.Facts.CommittedMaxHp, source.Facts.FuryPercent);
        var mutation = new CharacterAssetMutation<bool>(after, rebuilt.PersistentProfile, true);
        return GameEquipmentItemBusiness.MapMutation(context, mutation,
            InventoryStatePublisher.Prepare(before, after, inventory.GetDefinition).ToArray());
    }

    internal byte[][] Rejected(ushort message, CharacterAssetSnapshot state, uint actor, Exception error) =>
        [RequestFailurePackets.Failure(message), WeaponGemPackets.State(actor, state.Inventory, gems.Capacity),
            ChannelTextPackets.Literal(error is InventoryOperationException { Error: InventoryError.StackFull }
                ? "背包空间不足，无法卸下宝玉。" : !CharacterFeatures.Has(state.Profile, CharacterFeatures.WeaponGems)
                    ? "请先完成奖励宝玉的任务，开启武器宝玉功能。" : "宝玉操作未完成，请确认等级、开放槽位和物品状态。")];
}
