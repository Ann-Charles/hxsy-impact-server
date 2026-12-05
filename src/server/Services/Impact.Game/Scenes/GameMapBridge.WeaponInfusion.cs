using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private ClientWeaponInfusionCatalog? weaponInfusions;

    private CharacterAssetMutation<MapAssetView> PlanWeaponInfusion(CharacterAssetMutationContext context,
        MapGameBusinessRequest source)
    {
        var request = WeaponInfusionPackets.Read(Body(source));
        var facts = source.Facts;
        if (!facts.CharacterProgressAllowed || facts.InCombat || facts.CurrentHp == 0)
            throw new InvalidDataException("weapon-infusion-player-busy");
        var catalog = weaponInfusions ??= new(server.BenefitResources);
        if (!context.State.Quests.Progress.TryGetValue(catalog.OpenMissionId, out var opening)
            || opening.Status != QuestStatus.Completed)
            throw new InvalidDataException($"weapon-infusion-opening-mission/{catalog.OpenMissionId}");
        var before = context.State.Profile;
        catalog.RequireSlot(before, request.Slot, request.Tier);
        var ownedBaseline = ProjectEidolonBaseline(source.Binding.Owner, before);
        if (request.PartnerId != 0)
        {
            var owned = ownedBaseline.Owned
                .SingleOrDefault(p => p.PartnerClientId == request.PartnerId)
                ?? throw new InvalidDataException($"weapon-infusion-partner-not-owned/{request.PartnerId}");
            catalog.RequirePartner(owned.PartnerClientId, owned.Star);
        }
        var selectedChanged = before.WeaponInfusion.Partner(before.ClassMask, request.Slot, request.Tier) != request.PartnerId;
        var next = before.WeaponInfusion.Replace(before.ClassMask, request).WithOwnedStars(ownedBaseline.Owned);
        if (ReferenceEquals(next, before.WeaponInfusion))
            return NoBusinessChange(context, [WeaponInfusionPackets.State(source.Binding.Actor.ActorId, next)]);
        var profile = server.MapWeapons.ProjectSnapshot(before with { WeaponInfusion = next }, context.State.Inventory).Profile;
        var teaching = request.PartnerId == 0 || !selectedChanged ? null : server.MapQuestServices?.ReadStore.WithEnchantFacts(facts.Enchants)
            .PlanTeachingMemory(context with { State = context.State with { Profile = profile } },
                source.Binding.Owner.Key.AccountId, source.Binding.Owner.Key.CharacterId, 26, authoritativeAction: true);
        return GameEquipmentItemBusiness.MapMutation(context,
            new CharacterAssetMutation<bool>(context.State.Inventory, profile, true) { Quests = teaching?.Quests },
            [WeaponInfusionPackets.State(source.Binding.Actor.ActorId, next),
                .. GameQuestBusiness.PrepareChanges(teaching?.Result)]);
    }
}
