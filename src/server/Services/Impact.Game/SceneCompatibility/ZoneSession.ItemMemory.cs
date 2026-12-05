using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private bool IsMemoryItemUseRequest(ushort message) => progress.DatabasePath.Assets is not null
        && (itemUse is not null || costumes is not null)
        && message is ItemUseRequests.NormalMessage or ItemUseRequests.BatchMessage;

    // A rejected memory request must not fall back to SQL when its owner is
    // paused, retired or quarantined. Retain the last published slot view.
    private InventorySnapshot ReadItemResponseInventory()
    {
        if (progress.DatabasePath.Assets is not { } assets) return inventory.Get(character.AccountId, character.Id);
        return assets.TryRead(character.AccountId, character.Id, out var current) ? current!.Inventory : snapshot;
    }

    // These item families have no attribute change. Replacing the whole host
    // profile with a durable baseline would discard live Fury/Buff inputs.
    private CharacterInitialProfile AdoptMemoryItemRuntimeProfile(CharacterInitialProfile assetProfile)
    {
        var current = profile with { ExtendedProperties = assetProfile.ExtendedProperties };
        if (sharedScene.TryReadGmPlayer(sceneLease, out var actor))
            current = current with { CurrentHp = actor!.CurrentHp, MaxHp = actor.MaxHp };
        return current;
    }

    private ItemUseExecutionResult ExecuteMemoryItemUse(InventoryAddress address, uint template, uint quantity,
        long now, ItemUseRequestKind request, string parameter)
    {
        var assets = progress.DatabasePath.Assets
            ?? throw new CharacterAssetUnavailableException("Item memory owner is unavailable.");
        if (!sharedScene.TryCommitPlayerMemoryAssets(sceneLease, (actor, acceptScene) =>
        {
            if (!actor.IsAlive) throw new ItemUseOperationException(ItemUseError.Dead);
            var observedQuests = questServices is null ? null : QuestObservedStore();
            return assets.Mutate(character.AccountId, character.Id, context =>
                itemUse!.PlanMemoryUse(context, character.Id, Map(context.State.Inventory, address), template,
                    quantity, now, request, PlayerRuntimeHealth.FromActor(actor), parameter: parameter,
                    quests: observedQuests, account: character.AccountId), commitMemory: acceptScene);
        }, out var accepted))
            throw new CharacterAssetUnavailableException("The current item scene owner is unavailable.");
        return accepted with { Profile = AdoptMemoryItemRuntimeProfile(accepted.Profile) };
    }
}
