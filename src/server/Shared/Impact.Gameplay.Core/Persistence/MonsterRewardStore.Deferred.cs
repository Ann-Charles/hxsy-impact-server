using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class MonsterRewardStore
{
    internal bool TrySettleDeferred(long account, long character, SceneInstanceKey scene,
        IReadOnlyList<MonsterRewardEntry> entries, long now, ServerConfigurationSnapshot? policy,
        out MonsterRewardBatchReceipt? receipt,
        Func<CharacterAssetMutationContext, CharacterAssetMutation<MonsterRewardBatchReceipt>, CharacterAssetMutation<MonsterRewardBatchReceipt>>? integrate = null)
    {
        receipt = null;
        if (databasePath.Assets is not { } assets || !assets.TryRead(account, character, out _)) return false;
        policy ??= CapturePolicy();
        if (entries.Count == 0 || entries.Count > policy.Runtime.DeathSettlementBatchSize)
            throw new ArgumentOutOfRangeException(nameof(entries));
        foreach (var entry in entries) ValidateDeath(character, entry.Death, entry.Definition);
        IReadOnlyList<GroundTreasure> acceptedGround = [];
        receipt = assets.Mutate<MonsterRewardBatchReceipt>(account, character, context =>
        {
            var mutation = PlanDeferred(context, character, scene, entries, now, policy);
            if (integrate is not null) mutation = integrate(context, mutation);
            acceptedGround = mutation.GroundAdded;
            return mutation;
        }, result => databasePath.GroundTreasures.Commit(acceptedGround, [], () => { }, pending: true));
        return true;
    }

    // The same fixed reward algorithm serves the Game/Map common proposal.
    // Allocation remains reserved until the caller's actual Commit install.
    internal CharacterAssetMutation<MonsterRewardBatchReceipt> PlanDeferred(
        CharacterAssetMutationContext context, long character, SceneInstanceKey scene,
        IReadOnlyList<MonsterRewardEntry> entries, long now, ServerConfigurationSnapshot? policy,
        MonsterRewardDeathReadiness readiness = MonsterRewardDeathReadiness.ClientNotificationReady)
    {
        policy ??= CapturePolicy();
        foreach (var entry in entries) ValidateDeath(character, entry.Death, entry.Definition, readiness);
        var before = context.State.Inventory;
        var after = before; var profile = context.State.Profile;
        var settlements = new List<MonsterRewardSettlement>();
        var receipts = new List<DeferredMonsterReward>(); var ground = new List<GroundTreasure>();
        foreach (var entry in entries)
        {
            var original = after;
            if (context.HasDeath(entry.Death.Incarnation) || receipts.Any(d => d.Incarnation == entry.Death.Incarnation))
            {
                settlements.Add(new(entry, new(true, profile, null, after, after, [])));
                continue;
            }
            var reward = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Monster,
                entry.Definition.BaseExperience, policy.Runtime.MonsterExperienceBasisPoints,
                entry.Death.RewardExperienceBonus);
            var expert = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.WeaponExpert, ExperienceRewardSource.Monster,
                entry.Definition.BaseExperience, policy.Runtime.MonsterExperienceBasisPoints,
                entry.Death.RewardWeaponExpertExperienceBonus);
            var amount = reward.ExpectedExperience;
            CharacterExperienceReceipt? xp = null;
            if (amount != 0 || expert.ExpectedExperience != 0)
            {
                var planned = experience.PreviewReward(profile, after, amount, runtimeDetached: true, weaponExpertReward: true,
                    weaponExpertExperience: expert.ExpectedExperience);
                profile = planned.Durable; xp = planned.Receipt.WithRewards(reward, expert);
            }
            if (entry.Definition.IsLifeGathering)
                profile = profile with { Gathering = profile.Gathering.Gain(policy.Runtime.GatheringExperiencePerHarvest,
                    entry.Definition.GatheringRanks) };
            var overflow = new List<GroundTreasure>();
            foreach (var item in entry.PreparedDrops ?? throw new InvalidDataException("Deferred death needs frozen reward rolls."))
            {
                try
                {
                    after = InventoryDeliveryPlanner.Plan(after,
                        inventory.GetDefinition(item.TemplateId) ?? throw new InvalidDataException("Missing reward item definition."),
                        item.Quantity, item with { CharacterId = character }, inventory.GetDefinition, context.AllocateItem).After;
                }
                catch (InventoryOperationException error) when (error.Error is InventoryError.StackFull or InventoryError.UnknownContainer)
                {
                    overflow.Add(GroundTreasureTransaction.Prepare(character, scene, entry.Death.FinalActor.Position,
                        item, now, policy.Runtime, context.AllocateGround()));
                }
            }
            ground.AddRange(overflow);
            receipts.Add(new(entry.Death.Incarnation, entry.Definition.BiologyId, entry.Definition.BaseExperience, amount, now, policy.Revision));
            settlements.Add(new(entry, new(false, profile, xp, original, after, overflow)));
        }
        var result = new MonsterRewardBatchReceipt(profile, before, after, settlements)
            { AssetSequence = context.State.LocalSequence + (receipts.Count == 0 ? 0 : 1) };
        var mutation = new CharacterAssetMutation<MonsterRewardBatchReceipt>(after, profile, result)
            { Changed = receipts.Count != 0, Deaths = receipts, GroundAdded = ground };
        return mutation;
    }

    private (InventorySnapshot Before, InventorySnapshot After, GroundTreasure Treasure)? PickUpDeferred(
        CharacterAssetCoordinator assets, long account, long character, SceneInstanceKey scene, ScenePoint position, uint actor, long now)
    {
        using var claim = databasePath.GroundTreasures.TryClaimPickup(scene, actor, character, now);
        if (claim is null) return null;
        var result = assets.Mutate<(InventorySnapshot Before, InventorySnapshot After, GroundTreasure Treasure)?>(account, character, context =>
        {
            var state = context.State;
            var treasure = claim.Treasure;
            if (context.HasGroundRemoval(actor) || treasure.OwnerCharacterId != character
                || treasure.ExpiresUtcMs <= now || LocalScenePatrolPosition.DistanceSquared(position, treasure.Position) > 3.6 * 3.6)
                return new(state.Inventory, state.Profile, null) { Changed = false };
            return PlanClaimedGroundPickup(context, character, treasure, now);
        }, accepted => { if (accepted is not null) databasePath.GroundTreasures.Commit([], [(scene, actor)], () => { }, pending: true); });
        return result;
    }

    // The actual scene authority has already reserved and validated distance
    // against the real actor. Both old pickup and Game/Map use this same pure
    // owner/item/capacity/ID delivery algorithm; Game does not create a second
    // ground claim or query PG while preparing the role result.
    public CharacterAssetMutation<(InventorySnapshot Before, InventorySnapshot After, GroundTreasure Treasure)?>
        PlanClaimedGroundPickup(CharacterAssetMutationContext context, long character, GroundTreasure treasure, long nowUtcMs)
    {
        var state = context.State;
        if (context.HasGroundRemoval(treasure.ActorId) || treasure.OwnerCharacterId != character || treasure.ExpiresUtcMs <= nowUtcMs)
            throw new InvalidDataException("The original claimed ground item owner/lifetime/removal state no longer qualifies pickup.");
        var after = InventoryDeliveryPlanner.Plan(state.Inventory,
            inventory.GetDefinition(treasure.Item.TemplateId) ?? throw new InvalidDataException("Missing ground item definition."),
            treasure.Item.Quantity, treasure.Item with { CharacterId = character }, inventory.GetDefinition, context.AllocateItem).After;
        return new(after, state.Profile, (state.Inventory, after, treasure)) { GroundRemoved = [treasure] };
    }
}
