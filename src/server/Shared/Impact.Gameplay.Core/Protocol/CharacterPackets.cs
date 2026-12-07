using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

public static class CharacterPackets
{
    public const ushort ListMessage = 60647;
    public const ushort CreationResultMessage = 8154;
    public const ushort SelectionAllowanceMessage = 13856;
    // .63 0x14060B99B -> 0x14039CB60 sends C54094 (u32 characterId, u8 flag=0) on Delete button click;
    // S21962 (reader 0x14113ADF0: u8 extraWarning, u8 reserved; handler 0x14041A2C0 -> event 0x115 -> 0x14060EED0)
    // opens the confirmation dialog; confirming sends C44722 (writer 0x140385890: u32 characterId, string confirm).
    public const ushort DeleteCheckRequestMessage = 54094;
    public const ushort DeleteConfirmPromptMessage = 21962;
    public const ushort DeleteRequestMessage = 44722;

    // .58 14037FDD0 reads two u16; 140413960 stores the selection counters.
    // 140600D00 permits another normal creation if counter2 < counter1.
    // Local policy supplies remaining free creations and zero consumed credits;
    // it does not infer official purchased-slot accounting from these counters.
    public static byte[] SelectionAllowance(int characterCount)
    {
        if (characterCount is < 0 or > CharacterSlotPolicy.MaximumCharacters)
            throw new InvalidDataException("Character count exceeds the local account slot policy.");
        return new PacketWriter(SelectionAllowanceMessage)
            .U16(checked((ushort)(CharacterSlotPolicy.MaximumCharacters - characterCount))).U16(0).Build();
    }

    // .58 reader 0x141192620; 0x140608350 reads the first array value at record +148 for class UI.
    public static byte[] List(IReadOnlyList<Character> characters,
        Func<Character, InventorySnapshot>? inventory = null, Func<uint, ItemDefinition?>? resolve = null,
        Func<Character, CharacterListProgress>? progress = null)
    {
        if ((inventory is null) != (resolve is null))
            throw new ArgumentException("Character preview requires both inventory and item definitions.");
        var packet = new PacketWriter(ListMessage).Byte(0).Byte(checked((byte)characters.Count));
        foreach (var character in characters)
        {
            var current = progress?.Invoke(character) ?? CharacterListProgress.Initial;
            if (current.Level is 0 or > (ushort)short.MaxValue)
                throw new InvalidDataException($"Character {character.Id} selection level must be a positive client int16.");
            CharacterClassRules.ValidateSecondary(checked((uint)character.ClassId), current.SecondaryClassMask);
            if (character.Appearance.Length != 32)
                throw new InvalidDataException("Client appearance must contain exactly 32 bytes.");
            packet.U32(checked((uint)character.Id)).String(character.Name)
                // .58 0x140607290 displays record+46; record+44 is a separate resource lookup key.
                .U16(1).U16(current.Level).U32(0).U32(0)
                .Byte(0).Byte(0).Byte(2).U32(checked((uint)character.ClassId)).U32(current.SecondaryClassMask).Raw(character.Appearance)
                .Byte(0);
            WriteEquipmentPreview(packet, character.Id, inventory?.Invoke(character), resolve);
            packet.U16(ushort.MaxValue).U16(0).U16(8);
        }
        return packet.Build();
    }

    // .58 0x14119280F: byte group count, then (signed byte group, byte count,
    // u16 slot + DataItem 0x14031F470). 0x140321FA0 composes group0 equipment and
    // group1 costumes for selection actors; local client preferences still control visibility.
    private static void WriteEquipmentPreview(PacketWriter packet, long characterId, InventorySnapshot? snapshot,
        Func<uint, ItemDefinition?>? resolve)
    {
        if (snapshot is null)
        {
            packet.Byte(0);
            return;
        }
        var groups = snapshot.Containers.Where(c => c.Kind == InventoryContainerKind.Equipment && c.GroupId <= 1)
            .OrderBy(c => c.GroupId).ToArray();
        if (groups.Select(c => c.Id).Distinct().Count() != groups.Length
            || groups.Select(c => c.GroupId).Distinct().Count() != groups.Length)
            throw new InvalidDataException("Character preview equipment groups must be unique.");
        packet.Byte(checked((byte)groups.Length));
        foreach (var group in groups)
        {
            var items = snapshot.Items.Where(i => i.ContainerId == group.Id).OrderBy(i => i.Slot).ToArray();
            if (group.Capacity is 0 or > 32 || items.Select(i => i.Slot).Distinct().Count() != items.Length
                || items.Any(i => i.CharacterId != characterId || i.Slot >= group.Capacity || i.Quantity != 1))
                throw new InvalidDataException("Character preview contains invalid equipped item addresses.");
            packet.Byte((byte)group.GroupId).Byte(checked((byte)items.Length));
            foreach (var item in items)
            {
                packet.U16(item.Slot);
                InventoryPackets.WriteItem(packet, item, resolve!);
            }
        }
    }

    // .58 reader 0x141192620: stage 2, u32 map count, (u16 key, u16 count, u32 values[]).
    // Capability 133=1 constructs Dress/Slot6..10 wrappers in 0x140C706D0.
    // An absent key becomes zero, leaving null wrappers later dereferenced by 0x140C86C07.
    // Key2 enables the main mall button; the separate Zone S34943 gates its window.
    // Share every initial capability, including encyclopedia gates, with S63789.
    public static byte[] Complete() => GlobalPropertyPackets.WriteInitialCapabilities(
        new PacketWriter(ListMessage).Byte(2).Byte(0)).Build();

    public static byte[] CreationResult(ushort error, byte operation) =>
        new PacketWriter(CreationResultMessage).U16(error).Byte(operation).Build();

    public static byte[] DeleteConfirmPrompt(bool extraWarning = false) =>
        new PacketWriter(DeleteConfirmPromptMessage).Byte(extraWarning ? (byte)1 : (byte)0).Byte(0).Build();
}
