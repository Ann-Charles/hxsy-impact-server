using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

internal sealed class GameFashionAbilityBusiness(LocalServer server)
{
    internal CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context, Character character,
        MapGameBusinessRequest source, PacketReader reader)
    {
        var (operation, wash, choice, preset) = FashionAbilityPackets.ReadCommand(reader);
        var facts = source.Facts;
        if (server.MapCostumes is not { } costumes || !facts.CharacterProgressAllowed || facts.InCombat || facts.CurrentHp == 0)
            throw new InvalidDataException("fashion-player-busy-or-unavailable");
        _ = new PlayerRuntimeHealth(facts.CurrentHp, facts.MaxHp, facts.CommittedMaxHp, facts.Level).Project(context.State.Profile);
        var mutation = costumes.Fashion.PlanMemory(context, character, operation, wash, choice, preset,
            facts.CapturedUtcMs, GameEquipmentProjection.Percentages(facts.FuryPercent));
        var result = mutation.Result;
        var frames = InventoryStatePublisher.Prepare(result.Before, result.After, server.MapInventory.GetDefinition).ToList();
        if (result.GoldAfter is { } gold) frames.AddRange(CurrencyStatePublisher.PrepareBalance(1, gold));
        if (result.Ability is { } ability)
        {
            if (operation == 17) frames.Add(FashionAbilityPackets.Active(ability.Part, ability.Tier, ability.ComboId));
            frames.Add(FashionAbilityPackets.Pending(ability.Part, ability.Tier, ability.PendingComboId));
        }
        else
        {
            frames.Add(FashionAbilityPackets.State(result.Profile.FashionAbilities, costumes.Catalog.Effect));
            if (operation == 26) frames.Add(FashionAbilityPackets.PresetSwitched(result.Profile.FashionAbilities.SelectedPreset));
        }
        return GameEquipmentItemBusiness.MapMutation(context, mutation, frames.ToArray(), new() { RequireOutOfCombat = true });
    }
}
