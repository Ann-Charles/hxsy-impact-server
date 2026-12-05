using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Game;

internal sealed partial class GameMapBridge
{
    private readonly Dictionary<(long Account, uint Partner), EidolonState> eidolonGrowth = new();
    private readonly Dictionary<(long Account, uint Partner), (CharacterOwnerIdentity Owner, Guid Pending)> eidolonGrowthClaims = new();
    private ClientEidolonFeedCatalog? eidolonFoods;

    private EidolonSnapshot ProjectEidolonBaseline(CharacterOwnerIdentity owner, CharacterInitialProfile profile)
    {
        if (!eidolonBaselines.TryGetValue(owner, out var baseline)) throw new InvalidDataException("Missing original account Eidolon baseline.");
        lock (ingress)
            baseline = baseline with { Owned = baseline.Owned.Select(p => eidolonGrowth.TryGetValue((owner.Key.AccountId, p.PartnerClientId), out var current)
                && current.GrowthVersion > p.GrowthVersion ? current : p).ToArray() };
        return QuestEidolonRewards.Project(baseline, profile);
    }

    private CharacterAssetMutation<MapAssetView> PlanEidolonFeed(CharacterAssetMutationContext context, MapGameBusinessRequest source)
    {
        var request = EidolonRequests.ParseGeneric(Body(source));
        if (request.Operation != 112 || request.Parameter0 != 0 || request.Parameter1 != 0 || request.Parameter2 >= 4
            || request.WordVectors.Any(v => v.Length != 1) || request.DwordVectors.Any(v => v.Length != 0)
            || request.WordVectors[0][0] != 0 || request.WordVectors[3][0] == 0)
            throw new InvalidDataException("Unsupported Eidolon feed mode, bank source or vector family.");
        if (source.Facts.Eidolon is not null || source.Facts.InCombat || source.Facts.CurrentHp == 0)
            throw new InvalidDataException("Recall the Eidolon and leave combat before feeding.");
        var owner = source.Binding.Owner;
        var snapshot = ProjectEidolonBaseline(owner, context.State.Profile);
        var team = snapshot.Team.SingleOrDefault(p => p.Slot == request.Parameter2)
            ?? throw new InvalidDataException("Feed requires an actual team member.");
        var owned = snapshot.Owned.Single(p => p.PartnerClientId == team.PartnerClientId);
        if (snapshot.Active.Any(p => p.PartnerClientId == team.PartnerClientId && p.ExpiresUtcMs > source.Facts.CapturedUtcMs))
            throw new InvalidDataException("Recall the earlier session's partner before feeding.");
        var slot = GameInventoryBusiness.Address(context.State.Inventory, new(0, request.WordVectors[1][0], request.WordVectors[2][0]));
        var item = context.State.Inventory.Items.SingleOrDefault(i => i.ContainerId == slot.ContainerId && i.Slot == slot.Slot)
            ?? throw new InvalidDataException("Feed source inventory instance is absent.");
        var quantity = request.WordVectors[3][0];
        var consumption = InventoryConsumptionStore.PlanInstance(owner.Key.CharacterId, item, quantity);
        if (item.ExpiresUtcSeconds != 0 && item.ExpiresUtcSeconds <= source.Facts.CapturedUtcMs / 1000)
            throw new InvalidDataException("Eidolon food has expired.");
        var result = (eidolonFoods ??= new(server.BenefitResources)).Plan(item.TemplateId, quantity, owned, context.State.Profile.Level);
        lock (ingress)
        {
            var key = (owner.Key.AccountId, owned.PartnerClientId);
            if (eidolonClaims.TryGetValue(key, out var prior) && prior.Owner != owner
                || eidolonGrowthClaims.TryGetValue(key, out var growthClaim) && growthClaim.Owner != owner)
                throw new InvalidDataException("Another live character owns this partner's growth turn.");
            if (!eidolonGrowthClaims.ContainsKey(key)) eidolonGrowthClaims.Add(key, (owner, source.OperationId));
        }
        var rewards = context.State.Profile.EidolonGrowthRewards.ToDictionary();
        var previous = rewards.GetValueOrDefault(owned.PartnerClientId);
        var epoch = context.State.OwnerEpoch;
        rewards[owned.PartnerClientId] = new(epoch, previous?.OwnerEpoch == epoch ? previous.BaseVersion : owned.GrowthVersion,
            checked(owned.GrowthVersion + 1), result.Level, result.Experience);
        var profile = context.State.Profile with { EidolonGrowthRewards = rewards };
        var after = new InventorySnapshot(context.State.Inventory.Containers, context.State.Inventory.Items
            .Where(i => i.InstanceId != item.InstanceId).Concat(consumption.Remaining == 0 ? [] : new[] { item with { Quantity = consumption.Remaining } }).ToArray());
        var growth = owned with { Level = result.Level, Experience = result.Experience };
        byte[][] frames = [.. InventoryStatePublisher.Prepare(context.State.Inventory, after, server.MapInventory.GetDefinition),
            EidolonPackets.Level(team.Slot, result.Level), EidolonPackets.Experience(team.Slot, result.Experience),
            .. EidolonPackets.BaseAttributes(team.Slot, server.ReadEidolonBaseAttributes(growth)),
            EidolonPackets.Feed(team.Slot, item.TemplateId, result.Granted, quantity, result.Experience)];
        var teaching = server.MapQuestServices?.ReadStore.WithEnchantFacts(source.Facts.Enchants)
            .PlanTeachingMemory(context with { State = context.State with { Inventory = after, Profile = profile } },
                owner.Key.AccountId, owner.Key.CharacterId, 6, authoritativeAction: true);
        return GameEquipmentItemBusiness.MapMutation(context,
            new CharacterAssetMutation<bool>(after, profile, true) { Quests = teaching?.Quests },
            [.. frames, .. GameQuestBusiness.PrepareChanges(teaching?.Result)]);
    }

    private void CompleteEidolonGrowth(MapGameBusinessRequest source)
    {
        if (source.Kind != MapGameBusinessSourceKind.NativeInput || source.Plaintext.Length < 2
            || new PacketReader(source.Plaintext).U16() != EidolonRequests.GenericMessage) return;
        if (!server.MapAssets.TryRead(source.Binding.Owner.Key.AccountId, source.Binding.Owner.Key.CharacterId, out var state))
            throw new InvalidDataException("Completed partner growth lost its installed Game source.");
        var snapshot = ProjectEidolonBaseline(source.Binding.Owner, state!.Profile);
        lock (ingress)
            foreach (var partner in snapshot.Owned)
            {
                var key = (source.Binding.Owner.Key.AccountId, partner.PartnerClientId);
                if (eidolonGrowthClaims.TryGetValue(key, out var claim) && claim.Owner == source.Binding.Owner)
                {
                    if (!eidolonGrowth.TryGetValue(key, out var old) || partner.GrowthVersion > old.GrowthVersion) eidolonGrowth[key] = partner;
                    if (claim.Pending == source.OperationId) eidolonGrowthClaims[key] = (claim.Owner, Guid.Empty);
                }
            }
    }
}
