namespace Impact.Server.Protocol;

// Impact 18.0.1.58 / SHA-256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2.
public static class ActorStatePackets
{
    public const ushort ControlFlagsMessage = 63709;
    // .63 0x14114A320 -> 0x14117F7A0 -> 0x140426A90 -> 0x1404ED780:
    // Clears self CharacterActor+1448 pending mask 0x30000 (sit/stand lock bit 0x10000).
    public const ushort ActionAckMessage = 25108;
    public const ushort PropertyDeltaMessage = 53742;
    public const ushort CurrentHpProperty = 0;
    // Current biology data+32: S36124 constructor14045AEA9 and getter140477DC0.
    // The current generic integer delta1403ECF60 writes data+8+4*key;
    // key6 is neither the independent speed2 nor model-scale12 branch.
    public const ushort MaximumHpProperty = 6;
    public const ushort PropertyAbsoluteMessage = 57191;
    public const ushort MovementSpeedProperty = 2;
    public const uint LoadingInputBlockedFlag = 0x10000;
    public const uint DeadActorFlag = 1;
    // .63 0x140350230 / 0x1404EAFA0: CharacterActor+120 bit 0x200 marks riding state.
    // Sending S63709 with 0x200 before S38006 lets ChangeRideModel resolve mount run action 101.
    public const uint RidingFlag = 0x200;
    // .63 0x1404EFD00 / 0x140478FB0: CharacterActor+120 bit 0x8000 marks sitting state.
    // Client X-key toggles C51826 Kind=4 (sit) / Kind=5 (stand) based on this bit.
    public const uint SittingFlag = 0x8000;
    // .58 own override1403C7760: mask18 edge -> NotifyWnd text165/166,
    // OptionMenuUI1004 and DPSWnd419. Getter140472530 reads the same bit.
    public const uint InCombatFlag = 0x40000;

    // Reader 0x141133270: u32 actor ID, raw four-byte flags, byte (11 bytes including ID).
    // The actor-specific bridge looks up an existing actor and replaces its flags via virtual slot +144.
    // Field4 is a separate observed byte; its complete business meaning is not established.
    public static byte[] ControlFlags(uint actorId, uint flags, byte field4 = 4) =>
        new PacketWriter(ControlFlagsMessage).U32(actorId).U32(flags).Byte(field4).Build();

    public static byte[] ActionAck(uint actorId, byte actionKind) =>
        new PacketWriter(ActionAckMessage).U32(actorId).Byte(actionKind)
            .U32(0).Byte(0).Byte(0).U32(0).Byte(0).U16(0).Build();

    // Reader 0x141136F60: actor ID, u16 property key, u32 delta (12 bytes including ID).
    // Key 0 adds to current HP via 0x1403ECF60; zero preserves HP. For the self actor,
    // bridge 0x1404100C0 also emits MiniInfoCharacter event 1004 after the HUD exists.
    public static byte[] RefreshOwnDisplay(uint actorId) =>
        CurrentHpDelta(actorId, 0);

    public static byte[] CurrentHpDelta(uint actorId, int delta) =>
        new PacketWriter(PropertyDeltaMessage).U32(actorId).U16(CurrentHpProperty).U32(unchecked((uint)delta)).Build();

    public static byte[] MaximumHpDelta(uint actorId, int delta) =>
        new PacketWriter(PropertyDeltaMessage).U32(actorId).U16(MaximumHpProperty).U32(unchecked((uint)delta)).Build();

    // Impact1403C1AE0 reads required-form bits from actor data+60.
    // 1403F2090 ->1403F1E90 stores key13 at data+4*13+8=60.
    public static byte[] FormFlags(uint actorId, ushort forms) => new PacketWriter(PropertyAbsoluteMessage)
        .U32(actorId).U16(13).U32(BitConverter.SingleToUInt32Bits(forms)).Byte(0).Build();

    // .58 0x140415AE0 passes raw field40 in XMM2 to virtual +352, 0x1403F2090.
    // Current key2 is float*0.01, independent of the V15 integer key3.
    public static byte[] MovementSpeed(uint actorId, float worldUnitsPerSecond)
    {
        var scaled = worldUnitsPerSecond * 100;
        if (actorId == 0 || !float.IsFinite(scaled) || scaled < 0)
            throw new ArgumentOutOfRangeException(nameof(worldUnitsPerSecond));
        return new PacketWriter(PropertyAbsoluteMessage).U32(actorId).U16(MovementSpeedProperty)
            .U32(BitConverter.SingleToUInt32Bits(scaled)).Byte(0).Build();
    }
}
