namespace Impact.Server.Protocol;

// Evidence: Impact 18.0.1.58, SHA-256 798360b01a81bb1dd5b38d5b05488cbb6282e9ff70926ea626ad2cab46c247b4.
// These are locally generated empty collections and explicit neutral scalar policies, not captured payloads.
// Wire layouts are confirmed; whether every neutral value is valid during scene creation still needs a client run.
public static class ZoneInitializationPackets
{
    public const ushort ScenePreparationMessage = 28745;

    // .58 queue builder 0x141085850; every request has an empty body.
    public static IReadOnlyList<ushort> RequestSequence { get; } = Array.AsReadOnly<ushort>(
        [49132, 17065, 44875, 34542, 2202, 18883, 32821, 55902, 16957, 58694, 46055, 42145]);

    // .58 reader 0x140407F00. +32 is the map ID (used by 0x14040E7B0 to load the map).
    // Other names refer to packet-object offsets, not inferred semantics. In particular the factory
    // 0x1410D8CA0 does not initialize these fields. Map 2 / field36=1 are explicit local choices.
    public static byte[] ScenePreparation(
        ushort mapId = 2, ushort field36 = 1, byte field34 = 0,
        uint field40 = 0, uint field44 = 0, uint field48 = 0, uint field52 = 0,
        ushort field56 = 0, ushort field58 = 0, ushort field60 = 0) =>
        new PacketWriter(ScenePreparationMessage)
            .U16(mapId).U16(field36).Byte(field34)
            .U32(field40).U32(field44).U32(field48).U32(field52)
            .U16(field56).U16(field58).U16(field60).Build();

    public static ushort ResponseMessage(ushort requestMessage) => requestMessage switch
    {
        49132 => 4038,
        17065 => 42300,
        44875 => 57005,
        34542 => 4480,
        2202 => 57168,
        18883 => 54013,
        32821 => 42299,
        55902 => 54920,
        16957 => 62507,
        58694 => 11560,
        46055 => 7429,
        42145 => 8383,
        _ => throw new ArgumentOutOfRangeException(nameof(requestMessage), requestMessage,
            "Unknown scene initialization request.")
    };

    public static byte[] ForRequest(ushort requestMessage) => requestMessage switch
    {
        49132 => throw new InvalidOperationException("S2C 4038 requires the selected local character's player state."),
        17065 => EmptyProperties(),
        44875 => EmptyExtendedProperties(),
        34542 => EmptyItemGroups(),
        2202 => EmptyItemUpdates(),
        18883 => CompletedItemGroups(),
        32821 => EmptyHotbars(),
        55902 => EmptyCounters(),
        16957 => NeutralExtendedState(),
        58694 => NeutralFixedState(),
        46055 => EmptyAdditionalItems(),
        42145 => EmptyFinalState(),
        _ => throw new ArgumentOutOfRangeException(nameof(requestMessage), requestMessage,
            "Unknown scene initialization request.")
    };

    // .58 reader 0x141130630: u16 count, followed by (u16, u16, u16) entries.
    // Registration 0x141158AC0 asks for 42299; 0x14114B7A0 resolves the earlier collision to 42300.
    private static byte[] EmptyProperties() => new PacketWriter(42300).U16(0).Build();

    // .58 reader 0x141130480: u16 count, followed by (u16 key, u64 value) entries.
    private static byte[] EmptyExtendedProperties() => new PacketWriter(57005).U16(0).Build();

    // .58 reader 0x141168AF0: u8 groups, u16 paired-vector count, u16 fixed-array count,
    // fixed u16 values, then two u8 additional-group counts.
    // Explicitly write all six values copied by 0x141082B30; the factory does not zero that array.
    private static byte[] EmptyItemGroups()
    {
        var packet = new PacketWriter(4480).Byte(0).U16(0).U16(6);
        for (var index = 0; index < 6; index++)
            packet.U16(0);
        return packet.Byte(0).Byte(0).Build();
    }

    // .58 reader 0x141169580: two u16-counted item-group sections. Empty sections preserve empty maps.
    private static byte[] EmptyItemUpdates() => new PacketWriter(57168).U16(0).U16(0).Build();

    // .58 reader 0x141169250: u8 group count, then u8 completion flag (packet object +48).
    // 0x141082D20 advances the queue only when this flag is nonzero; send a completed empty section.
    private static byte[] CompletedItemGroups() => new PacketWriter(54013).Byte(0).Byte(1).Build();

    // .58 readers 0x141092D60/0x141090590: u16 outer count, then u16 count + u64 entries per bar.
    // 0x141084DC0 fills missing bars up to four bars of eight entries, each value -1.
    private static byte[] EmptyHotbars() => new PacketWriter(42299).U16(0).Build();

    // .58 reader 0x141090E40: u16 count, followed by (u16 key, u32 value) entries.
    private static byte[] EmptyCounters() => new PacketWriter(54920).U16(0).Build();

    // .58 reader 0x14116BA40; fixed scalars are explicit local zeros, not proven game semantics.
    // Empty strings use u16 byte length (0x141022C80). The three collection counts are also u16.
    private static byte[] NeutralExtendedState()
    {
        var packet = new PacketWriter(62507).Byte(0);
        for (var index = 0; index < 7; index++)
            packet.U32(0);
        return packet.U16(0).U16(0).U32(0).String(string.Empty)
            .U16(0).U16(0).U32(0).U16(0).U16(0)
            .U16(0).U16(0).U16(0).U16(0).Build();
    }

    // .58 reader 0x1411307C0: twelve u16 fields, string at object +96, thirteenth u16,
    // string at +64, and one byte. This order differs from object-memory order. Neutral fields are local policy.
    private static byte[] NeutralFixedState()
    {
        var packet = new PacketWriter(11560);
        for (var index = 0; index < 12; index++)
            packet.U16(0);
        return packet.String(string.Empty).U16(0).String(string.Empty).Byte(0).Build();
    }

    // .58 reader 0x14116AAD0: two u16-counted item-group sections; all associated maps remain empty.
    private static byte[] EmptyAdditionalItems() => new PacketWriter(7429).U16(0).U16(0).Build();

    // .58 reader 0x14116A0C0: u8 item-group count, u8 additional-group count, u16-length string.
    // This response activates 0x141082E10 -> UI bridge +360 with the earlier 4038 player state.
    // It is not an empty acknowledgement and must not precede the selected-character state.
    // This builder proves the empty wire form only; the scene's ability to use empty collections is pending validation.
    private static byte[] EmptyFinalState() => new PacketWriter(8383).Byte(0).Byte(0).String(string.Empty).Build();
}
