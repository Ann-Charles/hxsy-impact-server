using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Current .58 ChannelWnd filter bits; these are notification categories, not
// player-selectable broadcast channels. See notification-routing-20261011.md.
public enum PlayerNotificationCategory : byte
{
    Experience = 12,
    Money = 13,
    Item = 14,
    DamageDealt = 15,
    DamageReceived = 16
}

public enum DamageNotificationSource { OrdinaryMelee, SkillResult, EffectResult }

public static class PlayerNotificationPackets
{
    // Local recovery text uses the existing received-combat filter (16),
    // matching self-target native combat result routing; no new wire category.
    public static byte[]? Recovery(string effectName, uint actualHealing)
    {
        if (actualHealing == 0) return null;
        if (string.IsNullOrWhiteSpace(effectName))
            throw new ArgumentException("A canonical Buff display name is required.", nameof(effectName));
        return Positive(PlayerNotificationCategory.DamageReceived, actualHealing,
            FormattableString.Invariant($"【{effectName}】恢复了 {actualHealing} 点生命值。"));
    }

    public static byte[] Experience(ulong credited) => Positive(PlayerNotificationCategory.Experience,
        credited, FormattableString.Invariant($"获得了 {credited} 点经验值。"));

    public static byte[] Experience(ExperienceRewardBreakdown reward)
    {
        if (!Enum.IsDefined(reward.Kind) || !Enum.IsDefined(reward.Source)
            || reward.CreditedExperience > reward.ExpectedExperience || reward.RuntimeBasisPoints is < 0 or > 1000000
            || reward.AttributeBonusBasisPoints is < -10000 or > 990000)
            throw new InvalidDataException("Invalid frozen experience notification.");
        var name = reward.Kind == ExperienceRewardKind.WeaponExpert ? "专精经验"
            : reward.Source == ExperienceRewardSource.Quest ? "任务经验" : "角色经验";
        var difference = (decimal)reward.ExpectedExperience - reward.BaseExperience;
        var split = difference >= 0 ? FormattableString.Invariant($"基础 {reward.BaseExperience}＋加成 {difference}")
            : FormattableString.Invariant($"基础 {reward.BaseExperience}－减益 {-difference}");
        var rates = FormattableString.Invariant($"总加成{(reward.TotalMultiplier - 1) * 100:+0.######;-0.######;0}%，服务器加成{reward.RuntimeBasisPoints / 100m - 100:+0.##;-0.##;0}%，属性加成{reward.AttributeBonusBasisPoints / 100m:+0.##;-0.##;0}%");
        if (reward.BaseExperience * reward.TotalMultiplier != reward.ExpectedExperience) rates += "，分阶段取整";
        var detail = reward.DiscardedExperience == 0 ? $"{split}；{rates}"
            : FormattableString.Invariant($"应得 {reward.ExpectedExperience}：{split}；{rates}；上限未入账 {reward.DiscardedExperience}");
        return Positive(PlayerNotificationCategory.Experience, reward.CreditedExperience,
            FormattableString.Invariant($"获得{name} {reward.CreditedExperience}（{detail}）。"));
    }

    // Gold is the smallest stored coin1 unit. Do not label it as a gold-piece denomination.
    public static byte[] Money(ulong credited) => Positive(PlayerNotificationCategory.Money,
        credited, FormattableString.Invariant($"获得金钱：{credited}。"));

    public static IReadOnlyList<byte[]> Items(InventorySnapshot before, InventorySnapshot after,
        Func<uint, ItemDefinition?> definitions, bool includePickupUi = false)
    {
        var oldCounts = before.Items.GroupBy(item => item.TemplateId)
            .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Quantity));
        var previous = includePickupUi ? before.Items.ToDictionary(item => item.InstanceId) : null;
        var bags = includePickupUi ? after.Containers.Where(c => c.Kind == InventoryContainerKind.Bag)
            .ToDictionary(c => c.Id) : null;
        var packets = new List<byte[]>();
        foreach (var group in after.Items.GroupBy(item => item.TemplateId).OrderBy(group => group.Key))
        {
            var added = group.Sum(item => (long)item.Quantity) - oldCounts.GetValueOrDefault(group.Key);
            if (added <= 0) continue;
            var definition = definitions(group.Key)
                ?? throw new InvalidDataException($"Notification item definition missing: client_id={group.Key}.");
            if (string.IsNullOrWhiteSpace(definition.Name))
                throw new InvalidDataException($"Notification item name missing: client_id={group.Key}.");
            packets.Add(Positive(PlayerNotificationCategory.Item, checked((ulong)added),
                FormattableString.Invariant($"获得了 {definition.Name} × {added}。")));
            if (!includePickupUi) continue;
            // One native toast per net-gained template, after its slot updates.
            // A move/split has no net gain. Full-bag ground drops have no new bag
            // item and do not report acquisition before the actual pickup.
            var received = group.Where(item => bags!.ContainsKey(item.ContainerId)
                && item.Quantity > (previous!.GetValueOrDefault(item.InstanceId)?.Quantity ?? 0))
                .OrderBy(item => item.ContainerId).ThenBy(item => item.Slot).FirstOrDefault();
            if (received is null) continue;
            if (received.CharacterId is <= 0 or > uint.MaxValue)
                throw new InvalidDataException($"Pickup notification actor unavailable: character_id={received.CharacterId}, client_id={group.Key}.");
            var container = bags![received.ContainerId];
            // Current Zone player actor identity is its character ID. S31688
            // uses u32 template ID, instance quality and real bag group/slot.
            packets.Add(GroundTreasurePackets.PickedUp(checked((uint)received.CharacterId),
                received with { QualityCode = received.EffectiveQualityCode(definition) },
                container.GroupId, received.Slot));
        }
        return packets;
    }

    // S8941 and S45144 synthesize ChannelWnd event22 themselves. S219 FFFF
    // with recovery source0 omits native damage chat; ordinary committed cuts
    // and explicit recovery receipts use separate server texts.
    public static byte[]? Damage(DamageNotificationSource source, PlayerNotificationCategory direction,
        SceneOrdinaryCombatEventKind kind, uint actualDamage)
    {
        if (direction is not (PlayerNotificationCategory.DamageDealt or PlayerNotificationCategory.DamageReceived))
            throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Enum.IsDefined(source)) throw new ArgumentOutOfRangeException(nameof(source));
        if (source != DamageNotificationSource.OrdinaryMelee
            || kind != SceneOrdinaryCombatEventKind.CutCommitted || actualDamage == 0) return null;
        return Positive(direction, actualDamage, FormattableString.Invariant(
            $"{(direction == PlayerNotificationCategory.DamageDealt ? "造成" : "受到")}了 {actualDamage} 点伤害。"));
    }

    private static byte[] Positive(PlayerNotificationCategory category, ulong amount, string text)
    {
        if (amount == 0) throw new ArgumentOutOfRangeException(nameof(amount));
        return ChannelTextPackets.Literal(text, (byte)category);
    }
}
