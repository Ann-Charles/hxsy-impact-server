using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed record ItemContainerUseResult(InventorySnapshot Before, InventorySnapshot After,
    CharacterInitialProfile Profile, uint TemplateId, uint Quantity, int AwardedInstances, string Source)
{
    public long AwardedQuantity { get; init; }
}

public sealed partial class ItemUseStore
{
    // Parameter admission is scoped to qualified type104 selectors. Currency,
    // recovery and target-tool requests retain their empty-parameter contract.
    public bool SupportsSelectionParameter(uint itemId, ItemUseRequestKind request, string parameter) =>
        plans?.Invoke(itemId, request).RewardContainer is { RequiresSelection: true }
        && TrySelection(parameter, out _, out _);

    public ItemContainerUseResult UseContainer(long accountId, long characterId, InventorySlot source,
        uint expectedTemplateId, uint quantity, long nowUtcMs, ItemRewardContainerDefinition definition,
        string parameter, Func<long, long>? randomBelow = null, Func<int, int>? equipmentRandomBelow = null,
        PlayerRuntimeHealth? runtimeHealth = null)
    {
        RequireTime(nowUtcMs);
        if (databasePath.Assets is { } assets)
            return assets.Mutate(accountId, characterId, context =>
            {
                var proposal = PlanContainerUseMemory(context, characterId, source, expectedTemplateId, quantity,
                    nowUtcMs, definition, parameter, runtimeHealth, null, false, randomBelow, equipmentRandomBelow);
                return new CharacterAssetMutation<ItemContainerUseResult>(proposal.Inventory, proposal.Profile, proposal.Result.Container!);
            });
        var selection = QualifyContainerDefinition(expectedTemplateId, definition, parameter);
        using var connection = BusinessDatabase.OpenForCharacter(databasePath, characterId);
        using var transaction = connection.BeginTransaction(deferred: false);
        BusinessDatabase.RequireOwner(connection, transaction, accountId, characterId);
        var before = InventoryStore.ReadSnapshot(connection, transaction, characterId);
        var persistent = ReadProfile(connection, transaction, characterId);
        var qualified = RequireItemSource(before, persistent, characterId, source, expectedTemplateId, quantity,
            nowUtcMs, runtimeHealth?.Project(persistent));
        var creation = QualifyContainerRewards(expectedTemplateId, definition);
        InventoryConsumptionStore.ConsumeInstance(connection, transaction, characterId, qualified.Item, checked((int)quantity));
        var delivery = inventory.BeginRewardBatch(connection, transaction, characterId);
        var total = ApplyContainerAwards(characterId, qualified.Item, quantity, expectedTemplateId,
            definition, selection, creation, randomBelow, equipmentRandomBelow, delivery.AddItems);
        var after = delivery.Snapshot;
        var originalIds = before.Items.Select(i => i.InstanceId).ToHashSet();
        var instances = after.Items.Count(i => !originalIds.Contains(i.InstanceId));
        transaction.Commit();
        return new(before, after, qualified.Profile, expectedTemplateId, quantity, instances, definition.Source)
            { AwardedQuantity = total };
    }

    private static bool TrySelection(string parameter, out uint id, out uint property)
    {
        id = property = 0;
        var parts = parameter.Split(',');
        return parts.Length == 2 && uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out id)
            && id != 0 && uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out property);
    }
}
