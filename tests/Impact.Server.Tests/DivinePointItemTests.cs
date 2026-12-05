using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

// Pending concentrated execution; pure contract cases do not create a PG schema.
internal static class DivinePointItemTests
{
    public static Task Run()
    {
        var resources = new ClientResourceCatalog(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index);
        var items = new ClientItemCatalog(new(ItemRewardContainerTests.Canonical,
            ItemRewardContainerTests.Game, ItemRewardContainerTests.Index), resources);
        var rule = new ClientDivinePointAccumulationCatalog(resources, items).Get();
        var policy = new DivinePointAccumulationPolicy();
        var now = new DateTimeOffset(2026, 10, 31, 23, 59, 59, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
        var before = new DivinePointProgress(202610, rule.Tiers[0].Threshold - 1, 0);
        var threshold = CandidateDivinePointAccumulation.Plan(before, 1, now, rule, policy);
        Require(threshold.After.AwardedTier == 1 && threshold.Rewards.Single() == rule.Tiers[0], "Exact threshold was not awarded once.");
        var all = CandidateDivinePointAccumulation.Plan(DivinePointProgress.Empty, uint.MaxValue, now, rule, policy);
        Require(all.After.Points == rule.Tiers[^1].Threshold && all.Rewards.Count == 5, "Cross-tier gain did not clamp to the fifth role tier.");
        Require(CandidateDivinePointAccumulation.Plan(all.After, 1, now, rule, policy).Rewards.Count == 0, "Capped period awarded tiers again.");
        var reset = CandidateDivinePointAccumulation.Plan(all.After, 1, now + 1000, rule, policy);
        Require(reset.After == new DivinePointProgress(202611, 1, 0), "Beijing month boundary did not reset score and reward progress together.");

        var lp = items.GetItem(40205)!;
        var prototype = InventoryItemFactory.CreateBase(lp, 7);
        var acquired = ItemLifetime.Acquire(prototype, lp, now);
        Require(acquired.ExpiresUtcSeconds == now / 1000 + 7 * 86400
            && ItemLifetime.Acquire(acquired, lp, now + 100000) == acquired, "Acquisition deadline was not fixed for seven days.");
        Require(ItemLifetime.UseIssue(prototype, lp, now) == "item-lifetime-acquisition-deadline-missing"
            && ItemLifetime.UseIssue(acquired, lp, acquired.ExpiresUtcSeconds * 1000L) == "item-instance-expired",
            "Missing acquisition or expiry equality was treated as usable.");
        Require(!InventoryDeliveryPlanner.Compatible(acquired, acquired with { ExpiresUtcSeconds = acquired.ExpiresUtcSeconds + 1 }, items.GetItem),
            "Different deadlines were merged.");
        var timedBag = new InventorySnapshot([new(9, 1)], [acquired with { InstanceId = 1, ContainerId = 9 }]);
        Require(ItemLifetime.RemoveExpiredBags(timedBag, acquired.ExpiresUtcSeconds * 1000L).Items.Count == 0,
            "Expiry equality did not remove the bag instance.");
        var wire = new PacketReader(InventoryPackets.SlotUpdate(new(0, 0, 0), acquired, items.GetItem));
        Require(wire.U16() == InventoryPackets.SlotUpdateMessage, "Slot update message differs.");
        wire.U16(); wire.U16(); wire.U16(); wire.U32(); wire.U16(); wire.U16(); wire.String(); wire.Byte();
        Require((wire.Raw(7)[0] & 0x20) != 0 && wire.U32() == uint.MaxValue && wire.U32() == acquired.ExpiresUtcSeconds,
            "DataItem bit5 absolute deadline is missing or out of optional-field order.");

        var source = new ItemDefinition(990401, 10, 0, null, true, "divine-test") { ItemType = 57 };
        var definitions = rule.Tiers.Select(t => t.Reward).Append(source).ToDictionary(t => t.Id);
        var inventory = new InventoryStore("work/tmp/divine-point-pure-unopened.db", definitions.GetValueOrDefault);
        var currency = new ItemBatchUseDefinition(source.Id, 0, 0, 10,
            [new(11, rule.Tiers[0].Threshold, 200000) { AccumulatesDivinePoints = true }])
        { DivinePointAccumulation = rule, CooldownKey = source.Id | 0x80000000u };
        var use = new ItemUseStore("work/tmp/divine-point-pure-unopened.db", inventory, _ => null, _ => currency);
        var profile = CharacterInitialProfile.Create(4) with { ExtendedProperties = new Dictionary<ushort, ulong> { [11] = 200000 } };
        var item = new InventoryItem(1, 7, 9, 0, source.Id, 1);
        var state = new CharacterAssetSnapshot(new([new(9, 1)], [item]), profile, 0, 0, 0);
        long sequence = 10;
        var context = new CharacterAssetMutationContext(state, () => ++sequence, () => throw new InvalidOperationException(), _ => false, _ => false);
        var health = new PlayerRuntimeHealth(profile.CurrentHp, profile.MaxHp, profile.MaxHp, profile.Level);
        var planned = use.PlanMemoryUse(context, 7, new(9, 0), source.Id, 1, now, ItemUseRequestKind.Normal, health);
        Require(planned.Profile.ExtendedProperties[11] == 200000 && planned.Profile.DivinePoints.Points == rule.Tiers[0].Threshold
            && planned.Inventory.Items.Count == 0 && planned.Profile.Mailbox.Messages.Count == 1
            && planned.Profile.Mailbox.Messages.Single().Attachment is { ExpiresUtcSeconds: 0 } attachment
            && attachment.TemplateId == rule.Tiers[0].Reward.Id
            && planned.Profile.WeaponExpert == profile.WeaponExpert && state.Inventory.Items.Single() == item,
            "Full balance failed score accumulation, fixed mail award or immutable source ownership.");
        var roundTrip = ArchiveDomainJson.Decode<CharacterAssetSnapshot>(ArchiveDomainJson.Encode(
            state with { Inventory = planned.Inventory, Profile = planned.Profile }));
        Require(roundTrip.Profile.DivinePoints == planned.Profile.DivinePoints
            && roundTrip.Profile.Mailbox.Messages.SequenceEqual(planned.Profile.Mailbox.Messages),
            "Archive fixed values lost score or reward mail state.");
        var claimTime = now + 2 * 86400_000L;
        var mailContext = context with { State = state with { Inventory = planned.Inventory, Profile = planned.Profile } };
        var claimed = CharacterMailboxStore.Claim(mailContext, 7, [planned.Profile.Mailbox.Messages.Single().Id], false,
            claimTime, definitions.GetValueOrDefault);
        Require(claimed.Inventory.Items.Single().ExpiresUtcSeconds == claimTime / 1000 + 7 * 86400
            && claimed.Profile.Mailbox.Messages.Single().Attachment is null,
            "LP deadline did not begin at successful bag claim, or the mail attachment survived the same proposal.");
        var full = context with { State = state with { Inventory = state.Inventory with { Items = [item with { Quantity = 2 }] } } };
        var fullAward = use.PlanMemoryUse(full, 7, new(9, 0), source.Id, 1, now, ItemUseRequestKind.Normal, health);
        Require(fullAward.Inventory.Items.Single().Quantity == 1 && fullAward.Profile.Mailbox.Messages.Count == 1,
            "A full bag blocked an earned tier mail.");
        var fullClaim = full with { State = full.State with { Inventory = fullAward.Inventory, Profile = fullAward.Profile } };
        try
        {
            CharacterMailboxStore.Claim(fullClaim, 7, [fullAward.Profile.Mailbox.Messages.Single().Id], false, now,
                definitions.GetValueOrDefault);
            throw new InvalidOperationException("Full bag accepted a mail attachment.");
        }
        catch (InventoryOperationException error) when (error.Error == InventoryError.StackFull) { }
        Require(full.State.Profile.DivinePoints == DivinePointProgress.Empty && full.State.Inventory.Items.Single().Quantity == 2,
            "Detached mail award changed its original score or source quantity.");
        Require(fullClaim.State.Profile.Mailbox.Messages.Single().Attachment is not null,
            "Failed mail claim consumed its attachment.");
        var clock = new PacketReader(ServerClockPackets.Synchronize(DateTimeOffset.FromUnixTimeMilliseconds(now)));
        Require(clock.U16() == 23125 && clock.U32() == now / 1000 && clock.U32() == 0
            && clock.U32() == 0 && clock.U32() == now / 1000 && clock.Byte() == 0, "World clock layout differs.");
        clock.End();
        return Task.CompletedTask;
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
