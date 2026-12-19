using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class ItemUseStore
{
    internal uint? NativeWindowItem(uint template) => plans?.Invoke(template, ItemUseRequestKind.Normal).NativeWindow;

    internal CharacterAssetMutation<uint> PlanNativeWindowMemory(CharacterAssetMutationContext context,
        long character, InventorySlot source, uint template, long now, PlayerRuntimeHealth health)
    {
        RequireTime(now);
        var window = NativeWindowItem(template) ?? throw new ItemUseOperationException(ItemUseError.UnsupportedDefinition);
        var (item, _, _) = RequireMemoryItemSource(context, character, source, template, 1, now, health);
        return new(PlanItemConsumption(context.State.Inventory, character, item, 1), context.State.Profile, window);
    }
}
