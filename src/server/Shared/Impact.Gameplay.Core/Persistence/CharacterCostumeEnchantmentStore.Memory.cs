using Impact.Server.Domain;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

public sealed partial class CharacterCostumeEnchantmentStore
{
    internal CharacterAssetMutation<CostumeEnchantmentCommit> PlanMemory(CharacterAssetMutationContext context,
        Character character, ItemUseRequest request, WeaponAttributePercentages active,
        Func<CharacterInitialProfile, uint> projectHp, PlayerRuntimeHealth health, NativeQuestStore? quests)
    {
        if (health.Level != context.State.Profile.Level || health.CommittedMaxHp != context.State.Profile.MaxHp || health.CurrentHp == 0)
            throw new CharacterAssetUnavailableException("Costume enchantment requires the current live profile.");
        var before = context.State.Inventory;
        var (source, target, changed) = PlanEnchantment(before, context.State.Profile with { CurrentHp = Math.Min(health.CurrentHp, context.State.Profile.MaxHp) }, request);
        if (source.CharacterId != character.Id || target.CharacterId != character.Id)
            throw new InvalidDataException("costume-enchant-owned-instance-mismatch");
        var consumed = InventoryConsumptionStore.PlanInstance(character.Id, source, 1);
        var after = new InventorySnapshot(before.Containers, before.Items
            .Where(i => i.InstanceId != source.InstanceId || consumed.Remaining != 0)
            .Select(i => i.InstanceId == source.InstanceId ? i with { Quantity = consumed.Remaining }
                : i.InstanceId == target.InstanceId ? changed : i).ToArray());
        var rebuilt = weapons.RecalculateSnapshot(context.State.Profile, before, after, active, projectHp);
        var receipt = rebuilt.Receipt with { AttributesChanged = true };
        var result = new CostumeEnchantmentCommit(before, after, receipt.Profile, receipt);
        var proposal = new CharacterAssetMutation<CostumeEnchantmentCommit>(after, rebuilt.PersistentProfile, result);
        if (quests is not null)
        {
            proposal = quests.RefreshReadyMemory(context, character.AccountId, character.Id, proposal, out var credit);
            proposal = proposal with { Result = result with { QuestCredit = credit } };
        }
        return proposal;
    }
}
