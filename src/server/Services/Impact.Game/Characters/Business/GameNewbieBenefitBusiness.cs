using System.Security.Cryptography;
using Impact.Map.Runtime;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
namespace Impact.Server.Hosting;

internal sealed class GameNewbieBenefitBusiness(LocalServer server)
{
    internal CharacterAssetMutation<MapAssetView> Plan(CharacterAssetMutationContext context,
        MapGameBusinessRequest request, PacketReader reader)
    {
        var ids = NewbieBenefitPackets.ReadClaim(reader);
        var catalog = server.MapBenefits;
        var rows = ids.Select(catalog.Get).ToArray();
        if (rows.Select(row => row.Group).Distinct().Count() != 1) throw new InvalidDataException("newbie-benefit-claim-mixed-tabs");
        var state = context.State with { Profile = catalog.ObserveDay(context.State, request.Facts.CapturedUtcMs) };
        if (ids.All(id => state.Profile.NewbieBenefits.Claimed.Contains(id)))
            return GameEquipmentItemBusiness.MapMutation(context,
                new CharacterAssetMutation<bool>(state.Inventory, state.Profile, false) { Changed = state.Profile != context.State.Profile },
                NewbieBenefitPackets.Snapshot(catalog, state));
        // Validate against one pre-claim image: claim-all never jumps to newly unlocked tiers.
        if (rows.Any(row => !catalog.Ready(state, row))) throw new InvalidDataException("newbie-benefit-not-ready-or-already-claimed");
        var items = state.Inventory;
        var factory = new ClientQuestRewardItemCatalog(server.BenefitResources, server.MapInventory.GetDefinition);
        foreach (var reward in rows.SelectMany(row => row.Rewards).Where(value => value.Kind == "RewardItem"))
        {
            var definition = server.MapInventory.GetDefinition(reward.Id) ?? throw new InvalidDataException($"newbie-benefit-item-missing:{reward.Id}");
            items = InventoryDeliveryPlanner.Plan(items, definition, checked((int)reward.Amount),
                factory.Create(reward.Id) with { CharacterId = request.Binding.Owner.Key.CharacterId },
                server.MapInventory.GetDefinition, context.AllocateItem, request.Facts.CapturedUtcMs).After;
        }
        var buffs = rows.SelectMany(row => row.Rewards).Where(value => value.Kind == "RewardBuff").ToArray();
        var tasks = state.Quests;
        MapGameSceneChange? change = null;
        if (buffs.Length != 0)
        {
            var cut = request.Facts.SelfItem ?? throw new InvalidDataException("newbie-benefit-buff-cut-missing");
            var self = new CombatEffectEntity(request.Binding.Actor.ActorId, request.Binding.Actor.LeaseToken);
            if (cut.CutId != request.OperationId || cut.Preview || cut.Diagnostic is not null || cut.Events.Count != 0
                || cut.Applications.Count != buffs.Length || cut.TemplateId != 0 || cut.SourceInstanceId != 0)
                throw new InvalidDataException("newbie-benefit-buff-cut-invalid");
            for (var i = 0; i < buffs.Length; i++)
            {
                var application = cut.Applications[i]; var buff = buffs[i];
                if (application.EffectId != buff.Id || application.DurationTenths != buff.Amount || application.Level != 1
                    || application.StackDelta != 1 || !application.PersistSelfEffect || !application.Accepted
                    || application.Caster != self || application.Target != self)
                    throw new InvalidDataException("newbie-benefit-buff-application-rejected");
            }
            tasks = ItemUseStore.PlanSceneEffectTransitions(tasks, self.ActorId,
                new GameSelfItemBusiness(server).ReconstructEffects(cut), TimeSpan.FromTicks(cut.ElapsedTicks), request.Facts.CapturedUtcMs);
            var hash = Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveJson.ToElement(cut)))).ToLowerInvariant();
            change = new() { SelfItem = new(cut.CutId, hash)
                { QuestStatuses = tasks.Progress.ToDictionary(p => p.Key, p => p.Value.Status), BodyType = state.EquipmentEligibility?.BodyType } };
        }
        var profile = state.Profile with { NewbieBenefits = state.Profile.NewbieBenefits with
            { Claimed = state.Profile.NewbieBenefits.Claimed.Concat(ids).Order().ToArray() } };
        var after = state with { Inventory = items, Profile = profile, Quests = tasks };
        var frames = InventoryStatePublisher.Prepare(state.Inventory, items, server.MapInventory.GetDefinition)
            .Concat(NewbieBenefitPackets.Snapshot(catalog, after)).ToArray();
        return GameEquipmentItemBusiness.MapMutation(context,
            new CharacterAssetMutation<bool>(items, profile, true) { Quests = tasks }, frames, change);
    }
}
