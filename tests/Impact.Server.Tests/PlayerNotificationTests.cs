using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static class PlayerNotificationTests
{
    internal static async Task Run()
    {
        using var stream = new GameConnectionFailureTests.FaultingDuplexStream();
        await using var connection = new GameConnection(stream);
        await connection.HandshakeAsync(default);
        var cipher = new Rc4([1, 2, 3, 4, 5]);
        var position = 0;
        async Task<List<byte[]>> Drain()
        {
            await connection.FlushAsync();
            var packets = new List<byte[]>();
            foreach (var frame in stream.PacketWrites.Skip(position))
            {
                var packet = frame[2..]; cipher.Transform(packet); packets.Add(packet);
            }
            position = stream.PacketWrites.Count;
            return packets;
        }
        await PlayerNotificationPublisher.ExperienceAsync(connection, 0, default);
        Require(PlayerNotificationPackets.Recovery("生命恢复", 0) is null,
            "Full HP recovery must not fabricate a combat notification");
        Require(Text(PlayerNotificationPackets.Recovery("生命恢复", 23)!, PlayerNotificationCategory.DamageReceived)
            == "【生命恢复】恢复了 23 点生命值。", "Buff recovery name or committed amount differs");
        await PlayerNotificationPublisher.RecoveryAsync(connection, 35001, 23, _ => "生命恢复", default);
        Require(await Drain() is [var recovered]
            && Text(recovered, PlayerNotificationCategory.DamageReceived).Contains("23"),
            "Recovery must publish one received-combat text per committed receipt");
        await PlayerNotificationPublisher.ExperienceAsync(connection, 543, default);
        Require(await Drain() is [var xp] && Text(xp, PlayerNotificationCategory.Experience).Contains("543"), "XP category/zero suppression failed.");
        var boosted = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.Character, ExperienceRewardSource.Monster, 199, 100000, 60);
        Require(Text(PlayerNotificationPackets.Experience(boosted), PlayerNotificationCategory.Experience)
            == "获得角色经验 3184（基础 199＋加成 2985；总加成+1500%，服务器加成+900%，属性加成+60%）。",
            "XP notification lost the original base, multiplicative percentages or actual grant.");
        var capped = Text(PlayerNotificationPackets.Experience(boosted.Credit(10)), PlayerNotificationCategory.Experience);
        Require(capped.StartsWith("获得角色经验 10（应得 3184：", StringComparison.Ordinal)
            && capped.Contains("上限未入账 3174", StringComparison.Ordinal), "Capped XP was reported as fully credited.");
        var expert = PlayerRewardMacroBonuses.Describe(ExperienceRewardKind.WeaponExpert, ExperienceRewardSource.Monster, 199, 100000, 15);
        Require(Text(PlayerNotificationPackets.Experience(expert), PlayerNotificationCategory.Experience)
            .Contains("获得专精经验 2288（基础 199＋加成 2089；总加成+1050%", StringComparison.Ordinal),
            "Expertise notification inherited the character multiplier.");
        await PlayerNotificationPublisher.ExperienceAsync(connection, [boosted.Credit(0), expert], default);
        Require(await Drain() is [var expertOnly] && Text(expertOnly, PlayerNotificationCategory.Experience).Contains("专精经验"),
            "Zero actual character credit suppressed or duplicated a distinct expertise grant.");
        await CurrencyStatePublisher.PublishChangesAsync(connection,
            new Dictionary<ushort, ulong> { [1] = 10 }, new Dictionary<ushort, ulong> { [1] = 17 }, default);
        var gold = await Drain();
        Require(gold.Count == 2 && Id(gold[0]) == CurrencyPackets.BalanceMessage
            && Text(gold[1], PlayerNotificationCategory.Money).Contains("7"), "Gold must send state then actual gain once.");
        await CurrencyStatePublisher.PublishBalanceAsync(connection, 1, 50, default);
        await CurrencyStatePublisher.PublishChangesAsync(connection,
            new Dictionary<ushort, ulong> { [1] = 50 }, new Dictionary<ushort, ulong> { [1] = 40 }, default);
        Require((await Drain()).All(packet => Id(packet) == CurrencyPackets.BalanceMessage), "Snapshot or spending fabricated a gain.");

        ItemDefinition Definition(uint id) => new(id, 999, 0, null, false, $"物品{id}");
        InventorySnapshot before = new([new(0, 10), new(1, 10, InventoryContainerKind.Equipment)],
            [new(1, 1, 0, 0, 700001, 10)]);
        var moved = before with { Items = [new(1, 1, 1, 0, 700001, 6), new(2, 1, 0, 1, 700001, 4)] };
        Require(PlayerNotificationPackets.Items(before, moved, Definition).Count == 0, "Moving/splitting/equipping fabricated a gain.");
        var gained = moved with { Items = [moved.Items[0], moved.Items[1] with { Quantity = 7 }, new(3, 1, 0, 2, 700001, 2)] };
        await InventoryStatePublisher.PublishAsync(connection, moved, gained, Definition, default);
        var items = await Drain();
        Require(items.Count(packet => Id(packet) == ChannelTextPackets.Message) == 1
            && Text(items.Single(packet => Id(packet) == ChannelTextPackets.Message), PlayerNotificationCategory.Item).Contains("700001 × 5"),
            "Item gain did not aggregate committed stacks after state.");
        Require(items.Count(packet => Id(packet) == GroundTreasurePackets.PickUpOkMessage) == 1
            && Id(items[^1]) == GroundTreasurePackets.PickUpOkMessage,
            "Automatic receipt must publish one native pickup UI after inventory and channel state.");
        var automaticPickup = new PacketReader(items[^1]);
        Require(automaticPickup.U16() == GroundTreasurePackets.PickUpOkMessage && automaticPickup.U32() == 1
            && automaticPickup.U32() == 700001 && automaticPickup.U32() == 0
            && automaticPickup.U16() == 0 && automaticPickup.U16() == 0 && automaticPickup.U16() == 1,
            "Native receipt must retain u32 high template ID and locate the first increased bag stack.");
        automaticPickup.End();
        Require(!InventoryStatePublisher.Prepare(before, moved, Definition).Any(packet => Id(packet) is
            ChannelTextPackets.Message or GroundTreasurePackets.PickUpOkMessage), "Moves/splits fabricated an acquisition UI.");
        Require(InventoryStatePublisher.Prepare(gained, gained, Definition).Count == 0,
            "An already published absolute inventory replayed its gain UI.");
        var grouped = new InventorySnapshot([new(7, 10, InventoryContainerKind.Bag, 3)],
            [new(10, 47, 7, 8, 700001, 2) { QualityCode = 4 }]);
        var groupedPickup = new PacketReader(InventoryStatePublisher.Prepare(grouped with { Items = [] }, grouped, Definition)
            .Single(packet => Id(packet) == GroundTreasurePackets.PickUpOkMessage));
        Require(groupedPickup.U16() == GroundTreasurePackets.PickUpOkMessage && groupedPickup.U32() == 47
            && groupedPickup.U32() == 700001 && groupedPickup.U32() == 0 && groupedPickup.U16() == 4
            && groupedPickup.U16() == 3 && groupedPickup.U16() == 8,
            "Receipt UI confused container ID with bag group or lost instance quality.");
        groupedPickup.End();
        Require(PlayerNotificationPackets.Items(gained, moved, Definition).Count == 0, "Consumption fabricated a gain.");
        try { PlayerNotificationPackets.Items(moved, gained, _ => null); throw new Exception("Missing definition accepted."); }
        catch (InvalidDataException) { }
        foreach (var direction in new[] { PlayerNotificationCategory.DamageDealt, PlayerNotificationCategory.DamageReceived })
        {
            Require(PlayerNotificationPackets.Damage(DamageNotificationSource.SkillResult, direction, SceneOrdinaryCombatEventKind.CutCommitted, 10) is null
                && PlayerNotificationPackets.Damage(DamageNotificationSource.EffectResult, direction, SceneOrdinaryCombatEventKind.CutCommitted, 10) is null,
                "Native skill/effect logs would duplicate.");
            Require(PlayerNotificationPackets.Damage(DamageNotificationSource.OrdinaryMelee, direction, SceneOrdinaryCombatEventKind.Started, 10) is null
                && PlayerNotificationPackets.Damage(DamageNotificationSource.OrdinaryMelee, direction, SceneOrdinaryCombatEventKind.CutCommitted, 0) is null,
                "Start/miss generated a damage gain.");
            Require(Text(PlayerNotificationPackets.Damage(DamageNotificationSource.OrdinaryMelee, direction,
                SceneOrdinaryCombatEventKind.CutCommitted, 7)!, direction).Contains("7"), "Ordinary cut direction/actual loss wrong.");
        }
        var pickup = new PacketReader(GroundTreasurePackets.PickedUp(1,
            new InventoryItem(1, 1, 0, 8, 700001, 999) { QualityCode = 4 }, 0, 8));
        Require(pickup.U16() == GroundTreasurePackets.PickUpOkMessage && pickup.U32() == 1 && pickup.U32() == 700001
            && pickup.U32() == 0 && pickup.U16() == 4 && pickup.U16() == 0 && pickup.U16() == 8,
            "Pickup quantity was serialized as quality or destination was lost.");
        pickup.End();
    }

    private static ushort Id(byte[] packet) => BinaryPrimitives.ReadUInt16LittleEndian(packet);
    private static string Text(byte[] packet, PlayerNotificationCategory category)
    {
        var reader = new PacketReader(packet);
        Require(reader.U16() == ChannelTextPackets.Message && reader.Byte() == (byte)category, "Notification misclassified.");
        var text = reader.String();
        Require(reader.Byte() == 0 && reader.Byte() == 0 && reader.U32() == 0, "Literal tail changed."); reader.End();
        return text;
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
