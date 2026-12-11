using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact 18.0.1.58, SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// Local records are generated from the authoritative snapshot and existing C_Item definitions.
public static class InventoryPackets
{
    public const ushort EquipmentStateMessage = 4480;
    public const ushort FinalStateMessage = 8383;
    public const ushort SlotUpdateMessage = 17962;
    public const ushort QuantityUpdateMessage = 52719;
    public const ushort RemoveItemMessage = 8831;

    // Task views may be constructed after the initial bag snapshot or after
    // an item was acquired. Re-publish absolute values after those views exist.
    public static IReadOnlyList<byte[]> HeldItemQuantities(InventorySnapshot snapshot,
        Func<uint, ItemDefinition?> resolve, IReadOnlySet<uint> templates)
    {
        var bags = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).ToDictionary(c => c.Id);
        return snapshot.Items.Where(i => bags.ContainsKey(i.ContainerId) && templates.Contains(i.TemplateId))
            .OrderBy(i => i.ContainerId).ThenBy(i => i.Slot)
            .Select(i => QuantityUpdate(new(0, bags[i.ContainerId].GroupId, i.Slot), i, resolve)).ToArray();
    }
    public const ushort MoveReplyMessage = 45251;
    public const ushort OrganizeReplyMessage = 59616;

    // Local explanatory text through the existing S23855 literal codec. Keep
    // native failure ACK/state recovery first; never expose internal diagnostics.
    public static byte[] RejectionNotice(InventoryOperationException? error)
    {
        var text = error?.Error switch
        {
            InventoryError.RequirementNotMet => error.Requirement switch
            {
                EquipmentRequirementFailure.Class => "无法穿戴：该装备不适用于当前主、副职业。",
                EquipmentRequirementFailure.WeaponClass => "无法穿戴：该武器与当前职业不匹配。",
                EquipmentRequirementFailure.Level => "无法穿戴：角色等级不符合该装备要求。",
                EquipmentRequirementFailure.BodyType => "无法穿戴：该装备不适用于当前角色体型。",
                _ => "无法穿戴：尚未满足该装备的穿戴条件。"
            },
            InventoryError.StackFull => "物品操作失败：背包空间或堆叠容量不足。",
            InventoryError.EquipmentUnverified => "无法穿戴：暂时无法确认该装备的穿戴条件。",
            InventoryError.IncompatibleItems => "物品操作失败：这两件物品不能合并。",
            InventoryError.InvalidQuantity => "物品操作失败：物品数量不符合要求。",
            InventoryError.EmptySource => "物品操作失败：来源格子里已经没有该物品。",
            InventoryError.BagNotEmpty => "请先清空这个扩充背包，再将它卸下。",
            InventoryError.BagShrinkOccupied => "无法换成较小的背包：超出新容量的格子中仍有物品。",
            InventoryError.BagSelfReference => "请先把要更换的背包移到其它背包，再进行换包。",
            InventoryError.AccountStorageForbidden => "该道具带有禁止存入账户银行的限制，物品未移动。",
            InventoryError.StorageCategoryMismatch => "该物品不属于这个银行分页可收纳的类别，物品未移动。",
            InventoryError.UnknownContainer or InventoryError.InvalidSlot => "物品操作失败：目标格子不可用。",
            _ => "物品操作失败，请稍后重试。"
        };
        return ChannelTextPackets.Literal(text);
    }

    // .58 reader1411742A0 -> dispatcher141174390 -> bridge14042DCC0.
    // The native map sorts keys by target slot, then group. Each value is the
    // source address for a sequential local move. Rejected=1 only unlocks the UI.
    public static byte[] OrganizeReply(IReadOnlyList<InventoryMoveRequest> moves, bool rejected = false, ushort kind = 0)
    {
        if (kind is not (0 or 4 or 12)) throw new InvalidDataException("Unsupported organization kind.");
        if (rejected && moves.Count != 0) throw new InvalidDataException("Rejected organization cannot carry moves.");
        var packet = new PacketWriter(OrganizeReplyMessage).U32(checked((uint)moves.Count));
        foreach (var move in moves.OrderBy(m => m.Target.Slot).ThenBy(m => m.Target.Group))
        {
            if (move.Source.Kind != kind || move.Target.Kind != kind)
                throw new InvalidDataException("Organization moves must retain their declared container kind.");
            packet.U16(move.Target.Slot).U16(move.Target.Group).U16(move.Source.Slot).U16(move.Source.Group);
        }
        return packet.U16(kind).Byte(rejected ? (byte)1 : (byte)0).Build();
    }

    // .58 model composition 0x1403CABB0 reads equipment group7 without a null check
    // when costume group1 exists. This is a native display dependency, not a business container.
    private const byte ModelDisplayDependencyGroup = 7;
    // .58 tooltip 0x1404B6CB0/0x1404B6D70 scans slots1..20 of every equipment group.
    // Missing group2 falls back to only11 slots in 0x1404BC3D0. S4480 must declare
    // it so the native reader allocates32, as in the current official initialization.
    private const byte TooltipInspectionDependencyGroup = 2;

    // .58 reader 0x141168AF0: signed-byte group, fixed 32-slot LSB bitmap and DataItem records.
    // The six trailing u16 fields are explicit local zeros; the callback 0x141082B30 copies all six.
    public static byte[] EquipmentState(InventorySnapshot snapshot, Func<uint, ItemDefinition?> resolve,
        IReadOnlyList<InitialPlayerAbility>? abilities = null)
    {
        Validate(snapshot);
        abilities ??= Array.Empty<InitialPlayerAbility>();
        ValidateAbilities(abilities);
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment)
            .OrderBy(c => c.GroupId).ToArray();
        var needsDisplayGroup = groups.Any(c => c.GroupId == 1)
            && groups.All(c => c.GroupId != ModelDisplayDependencyGroup);
        var dependencies = new List<byte>();
        if (groups.All(c => c.GroupId != TooltipInspectionDependencyGroup))
            dependencies.Add(TooltipInspectionDependencyGroup);
        if (needsDisplayGroup) dependencies.Add(ModelDisplayDependencyGroup);
        var packet = new PacketWriter(EquipmentStateMessage)
            .Byte(checked((byte)(groups.Length + dependencies.Count)));
        foreach (var container in groups)
        {
            if (container.GroupId > sbyte.MaxValue || container.Capacity > 32)
                throw new InvalidDataException("Equipment groups require a nonnegative signed-byte ID and at most 32 slots.");
            var items = snapshot.Items.Where(i => i.ContainerId == container.Id).OrderBy(i => i.Slot).ToArray();
            uint bitmap = 0;
            foreach (var item in items)
                bitmap |= 1u << item.Slot;
            packet.Byte((byte)container.GroupId).U32(bitmap);
            foreach (var item in items)
                WriteItem(packet, item, resolve);
        }
        // Reader 0x141168AF0 allocates 32 slots even for a zero bitmap; initialization
        // 0x1404BC3D0 then creates the runtime group. Preserve any explicit real group7 above.
        foreach (var dependency in dependencies)
            packet.Byte(dependency).U32(0);
        // Parallel ID/value vectors in reader 0x141168AF0: wire entries remain interleaved.
        // Player initialization 0x1403C3970 registers IDs and zero-extends RawValue into its value map.
        packet.U16((ushort)abilities.Count);
        foreach (var ability in abilities)
            packet.U16(ability.SkillId).Byte(ability.RawValue);
        packet.U16(6);
        for (var index = 0; index < 6; index++)
            packet.U16(0);
        return packet.Byte(0).Byte(0).Build();
    }

    // .58 reader 0x14116A0C0: capacity, group, byte-counted MSB bitmap and DataItem records.
    // 0x141082E10 activates the player, so this initialization packet must not be reused for mutations.
    public static byte[] FinalState(InventorySnapshot snapshot, Func<uint, ItemDefinition?> resolve)
    {
        Validate(snapshot);
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Bag)
            .OrderBy(c => c.GroupId).ToArray();
        var packet = new PacketWriter(FinalStateMessage).Byte(checked((byte)groups.Length));
        foreach (var container in groups)
        {
            var items = snapshot.Items.Where(i => i.ContainerId == container.Id).OrderBy(i => i.Slot).ToArray();
            var bitmap = new byte[(container.Capacity + 7) / 8];
            foreach (var item in items)
                bitmap[item.Slot / 8] |= (byte)(0x80 >> (item.Slot % 8));
            packet.U16(container.Capacity).U16(container.GroupId).U16(checked((ushort)bitmap.Length)).Raw(bitmap);
            foreach (var item in items)
                WriteItem(packet, item, resolve);
        }
        // Declare the attachment domain and its installed bag instances after child contents.
        return AuxiliaryInventoryPackets.AppendFinalAuxiliary(packet, snapshot, resolve).String(string.Empty).Build();
    }

    // .58 reader 0x1411370D0; handler 0x14116EED0 -> 0x140431670 refreshes InventoryWndV2.
    // Update addresses differ from move requests: kind, group, slot, followed by DataItem.
    public static byte[] SlotUpdate(InventoryAddress address, InventoryItem? item, Func<uint, ItemDefinition?> resolve)
    {
        if (address.Kind is 4 or 12) return BankPackets.Slot(address, item, resolve);
        var packet = new PacketWriter(SlotUpdateMessage).U16(address.Kind).U16(address.Group).U16(address.Slot);
        WriteItem(packet, item, resolve);
        return packet.Build();
    }

    // .58 reader141137060: kind/slot/raw56/raw58/group/u8 refresh.
    // 14116D260 -> bridge+56 -> 1404310B0 installs absolute values and sends
    // QuestTraceWnd event93 with the slot's item template. S17962 only refreshes
    // InventoryWndV2; PMS deltas cannot update item-bound trace rows (PMS=0).
    public static byte[] QuantityUpdate(InventoryAddress address, InventoryItem item, Func<uint, ItemDefinition?> resolve)
    {
        if (address.Kind != 0 || item.TemplateId == 0 || resolve(item.TemplateId) is not { } definition)
            throw new InvalidDataException("Inventory quantity notification requires a current bag item.");
        ItemDurability.ValidateWire(item, definition);
        var raw = WireCount(item, definition);
        return new PacketWriter(QuantityUpdateMessage).U16(address.Kind).U16(address.Slot).U16(raw)
            .U16(item.Field58).U16(address.Group).Byte(1).Build();
    }

    // .58 reader14112D7E0: kind/slot/group/u8 refresh. 14042F050 captures the
    // old template, clears the item, then notifies item-dependent windows.
    public static byte[] RemoveBagItem(InventoryAddress address)
    {
        if (address.Kind != 0) throw new InvalidDataException("Bag removal requires a bag address.");
        return new PacketWriter(RemoveItemMessage).U16(address.Kind).U16(address.Slot).U16(address.Group).Byte(1).Build();
    }

    public static IReadOnlyList<byte[]> Updates(InventorySnapshot before, InventorySnapshot after,
        Func<uint, ItemDefinition?> resolve)
    {
        var oldItems = AddressedItems(before);
        var newItems = AddressedItems(after);
        var addresses = oldItems.Keys.Union(newItems.Keys)
            .Where(a => oldItems.GetValueOrDefault(a) != newItems.GetValueOrDefault(a))
            .OrderBy(a => a.Kind).ThenBy(a => a.Group).ThenBy(a => a.Slot).ToArray();
        var packets = new List<byte[]>();
        // The native removal must still see the old template. An empty/replaced
        // S17962 first would lose the identity needed to invalidate its trace row.
        var liveBags = after.Containers.Where(c => c.Kind == InventoryContainerKind.Bag).ToDictionary(c => c.GroupId, c => c.Capacity);
        foreach (var address in addresses.Where(a => a.Kind == 0
            && liveBags.TryGetValue(a.Group, out var capacity) && a.Slot < capacity))
            if (oldItems.TryGetValue(address, out var oldItem)
                && (!newItems.TryGetValue(address, out var newItem) || newItem.TemplateId != oldItem.TemplateId))
                packets.Add(RemoveBagItem(address));
        foreach (var address in addresses)
        {
            // A successful native bag move already deletes/shrinks the old
            // child cache. Never address a removed group or an out-of-range tail.
            var container = after.Containers.SingleOrDefault(c => (ushort)c.Kind == address.Kind && c.GroupId == address.Group);
            if (container is null || address.Slot >= container.Capacity) continue;
            newItems.TryGetValue(address, out var newItem);
            packets.Add(SlotUpdate(address, newItem, resolve));
        }
        // Install every slot before dependent counts are re-read. These are
        // absolute values, not another item grant or a quantity increment.
        foreach (var address in addresses.Where(a => a.Kind == 0))
            if (newItems.TryGetValue(address, out var item)) packets.Add(QuantityUpdate(address, item, resolve));
        var gemBefore = before.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.WeaponGem);
        var gemAfter = after.Containers.SingleOrDefault(c => c.Kind == InventoryContainerKind.WeaponGem);
        var oldGems = before.Items.Where(i => gemBefore is not null && i.ContainerId == gemBefore.Id).OrderBy(i => i.Slot).ToArray();
        var newGems = after.Items.Where(i => gemAfter is not null && i.ContainerId == gemAfter.Id).OrderBy(i => i.Slot).ToArray();
        if (!oldGems.SequenceEqual(newGems))
        {
            var owner = oldGems.Concat(newGems).Select(i => i.CharacterId).Distinct().Single();
            packets.Add(WeaponGemPackets.State(checked((uint)owner), after, (gemAfter ?? gemBefore)!.Capacity));
        }
        return packets;
    }

    // .58 reader 0x14042EFE0 and handler 0x1404335D0: success != 0 performs a local move/swap
    // and clears pending flags. Send this reply BEFORE authoritative slot updates for a successful move.
    // A zero result clears pending flags without modifying slots; its field is a boolean, not an error code.
    public static byte[] MoveReply(InventoryMoveRequest request, bool success) =>
        new PacketWriter(MoveReplyMessage)
            .U16(request.Source.Kind).U16(request.Source.Slot).U16(request.Source.Group)
            .U16(request.Target.Kind).U16(request.Target.Slot).U16(request.Target.Group)
            .Byte(success ? (byte)1 : (byte)0).Build();

    internal static void WriteItem(PacketWriter packet, InventoryItem? item, Func<uint, ItemDefinition?> resolve)
    {
        // .58 nested reader 0x14031F470: a zero template is the complete four-byte empty record.
        if (item is null)
        {
            packet.U32(0);
            return;
        }
        if (item.TemplateId == 0 || resolve(item.TemplateId) is not { } definition)
            throw new InvalidDataException("Inventory template must exist in the client's C_Item table.");
        ItemDurability.ValidateWire(item, definition);
        var rawCount = WireCount(item, definition);
        packet.U32(item.TemplateId).U16(rawCount).U16(item.Field58).String(string.Empty).Byte(item.BindFlags);

        // Seven LSB-first optional-mask bytes. Explicit local defaults from 0x140320B70:
        // bit 0: field +4 = -1; bit 30: field +130 = 1.
        // Mandatory field +64 maps to runtime +4 (binding flags); optional field +4 is separate.
        var factors = StrengtheningAttributeFactors.FromLocalInstance(item);
        // Old base instances may predate persisted quality. Native slot UIs
        // pass runtime+128 directly, whereas name/tooltip helpers can fall
        // back to template+416. Supply the canonical template only for a
        // missing instance value; explicit generated quality (even zero) wins.
        var qualityCode = item.EffectiveQualityCode(definition);
        byte[] optionalMask = [0x01, 0, 0, 0x40, 0, 0, 0];
        if (item.ExpiresUtcSeconds != 0)
        {
            if (item.ExpiresUtcSeconds <= 10000) throw new InvalidDataException("Invalid absolute item deadline.");
            optionalMask[0] |= 0x20; // bit5 DataItem+60, before enchantment bits6..15.
        }
        if (item.Enchantments is not null) { optionalMask[0] |= 0xc0; optionalMask[1] = 0xff; }
        if (item.StrengthLevel != 0) optionalMask[2] |= 1; // bit16 DataItem+112 -> runtime+144.
        if (item.QualityCombos is not null) { optionalMask[2] |= 0xfc; optionalMask[3] |= 3; } // bits18..25.
        if (qualityCode is not null) optionalMask[3] |= 4; // bit26 +100 -> runtime+128.
        var attributes = item.AttributeQuality ?? (item.StrengthLevel != 0 ? ItemAttributeQuality.Baseline : (ItemAttributeQuality?)null);
        if (attributes is not null) optionalMask[3] |= 8; // bit27 +104 -> runtime+136..141.
        if (item.StrengthPotential != 0) optionalMask[3] |= 0x80; // bit31 +132 -> runtime+356.
        packet.Raw(optionalMask).U32(uint.MaxValue);
        if (item.ExpiresUtcSeconds != 0) packet.U32(item.ExpiresUtcSeconds);
        if (item.Enchantments is { } enchantments)
        {
            foreach (var entry in new[] { enchantments.Slot0, enchantments.Slot1 })
                packet.U32(entry.TemplateId).U32(entry.Combo0.ReferenceId).Byte(entry.Combo0.Ratio)
                    .U32(entry.Combo1.ReferenceId).Byte(entry.Combo1.Ratio);
        }
        if (item.StrengthLevel != 0) packet.U32(factors.PackedState);
        if (item.QualityCombos is { } combos)
        {
            // .58 reader 14031F470: four u32/u8 pairs at bits18..25, no vector count.
            packet.U32(combos.Slot0.ReferenceId).Byte(combos.Slot0.Ratio)
                .U32(combos.Slot1.ReferenceId).Byte(combos.Slot1.Ratio)
                .U32(combos.Slot2.ReferenceId).Byte(combos.Slot2.Ratio)
                .U32(combos.Slot3.ReferenceId).Byte(combos.Slot3.Ratio);
        }
        if (qualityCode is { } quality) packet.U16(quality);
        if (attributes is { } percentages) packet.U32((uint)percentages.Packed).U32((uint)(percentages.Packed >> 32));
        packet.U16(1);
        if (item.StrengthPotential != 0) packet.U32(item.StrengthPotential);
    }

    private static Dictionary<InventoryAddress, InventoryItem> AddressedItems(InventorySnapshot snapshot)
    {
        Validate(snapshot);
        var containers = snapshot.Containers.ToDictionary(c => c.Id);
        return snapshot.Items.Where(i => containers[i.ContainerId].Kind != InventoryContainerKind.WeaponGem).ToDictionary(i =>
        {
            var container = containers[i.ContainerId];
            return new InventoryAddress((ushort)container.Kind, container.GroupId, i.Slot);
        });
    }

    private static ushort WireCount(InventoryItem item, ItemDefinition definition)
    {
        if (definition.ItemType != 56)
            return definition.WireUsesDurability ? item.Durability : checked((ushort)item.Quantity);
        if (item.Quantity != 1 || definition.BagExpansionCapacity == 0)
            throw new InvalidDataException($"Expansion template={item.TemplateId}: native capacity is unavailable.");
        return definition.BagExpansionCapacity;
    }

    private static void Validate(InventorySnapshot snapshot)
    {
        var containers = new Dictionary<ushort, InventoryContainer>();
        var groups = new HashSet<(InventoryContainerKind, ushort)>();
        foreach (var container in snapshot.Containers)
        {
            if (!Enum.IsDefined(container.Kind) || !containers.TryAdd(container.Id, container)
                || !groups.Add((container.Kind, container.GroupId)))
                throw new InvalidDataException("Inventory containers must have unique internal IDs and wire groups.");
        }
        var occupied = new HashSet<InventorySlot>();
        foreach (var item in snapshot.Items)
        {
            if (!containers.TryGetValue(item.ContainerId, out var container) || item.Slot >= container.Capacity
                || item.Quantity <= 0 || !occupied.Add(new(item.ContainerId, item.Slot)))
                throw new InvalidDataException("Inventory item address or quantity is invalid.");
        }
    }

    private static void ValidateAbilities(IReadOnlyList<InitialPlayerAbility> abilities)
    {
        if (abilities.Count > ushort.MaxValue)
            throw new InvalidDataException("Initial ability count exceeds the u16 wire limit.");
        var ids = new HashSet<ushort>();
        foreach (var ability in abilities)
        {
            if (ability.SkillId == 0 || !ids.Add(ability.SkillId))
                throw new InvalidDataException("Initial abilities require nonzero, unique skill IDs.");
        }
    }
}
