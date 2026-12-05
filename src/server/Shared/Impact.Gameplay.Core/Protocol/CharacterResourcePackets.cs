namespace Impact.Server.Protocol;

// Current Impact .58 / 21b311448cd9. This is a self-only class-resource
// notification, independent of S53742 actor property deltas and S57191.
public static class CharacterResourcePackets
{
    public const ushort ClassResourceMessage = 8034;
    // Current .58 Zone784:141135D20 ->140492B50 WORD count/DWORD IDs,
    // then141022C30 raw DWORD float.14097D270 forwards+56 to14097D330.
    // Four is the confirmed UI bound; fill policy remains a local candidate.
    public static byte[] DualPistol(IReadOnlyList<uint> bullets, float fillElapsedSeconds)
    {
        if (bullets.Count > 4 || bullets.Any(id => id == 0) || !float.IsFinite(fillElapsedSeconds) || fillElapsedSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(bullets));
        var writer = new PacketWriter(49261).U16(checked((ushort)bullets.Count));
        foreach (var bullet in bullets) writer.U32(bullet);
        return writer.U32(BitConverter.SingleToUInt32Bits(fillElapsedSeconds)).Build();
    }
    // Current141140CF0 reads a WORD count followed by that many WORD notes;
    // 14042A540 installs the vector on actor+3240 and raises Guitar event1004.
    public static byte[] Resonance(IReadOnlyList<byte> notes)
    {
        if (notes.Count > 3 || notes.Any(note => note is < 1 or > 3))
            throw new ArgumentOutOfRangeException(nameof(notes));
        var writer = new PacketWriter(51698).U16(checked((ushort)notes.Count));
        foreach (var note in notes) writer.U16(note);
        return writer.Build();
    }
    // Current141135D60 reads WORD wing-count, BYTE wing entries, then
    // PinkEnergy and BlueEnergy BYTEs (wire order differs from actor offsets).
    public static byte[] DragonPuppet(IReadOnlyList<byte> wings, int pinkEnergy, int blueEnergy)
    {
        if (wings.Count > 2 || wings.Any(wing => wing is < 1 or > 2)
            || pinkEnergy < 0 || blueEnergy < 0 || (long)pinkEnergy + blueEnergy > 100)
            throw new ArgumentOutOfRangeException(nameof(wings));
        var writer = new PacketWriter(39648).U16(checked((ushort)wings.Count));
        foreach (var wing in wings) writer.Byte(wing);
        return writer.Byte(checked((byte)pinkEnergy)).Byte(checked((byte)blueEnergy)).Build();
    }
    // Zone783 S37227 -> 14112C070 -> DWORD energy + 140492B50
    // (WORD count, DWORD skill IDs), then 14041E5D0 / BookTacticWnd event1080.
    public static byte[] BookVoid(int energy, IReadOnlyList<ushort> skills)
    {
        if (energy < 0 || skills.Count > 3 || skills.Any(skill => skill == 0))
            throw new ArgumentOutOfRangeException(nameof(energy));
        var writer = new PacketWriter(37227).U32((uint)energy).U16(checked((ushort)skills.Count));
        foreach (var skill in skills) writer.U32(skill);
        return writer.Build();
    }
    public const uint AxeClassMask = 4;
    // Impact58 14041DD07/DD25: mask0x80000 -> actor float+3136 -> PlanetaryWnd event1078.
    public static byte[] Destiny(int value)
    {
        if (value is < 0 or > 12) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ClassResourceMessage).U32(0x80000).U32((uint)value).Build();
    }
    // .58 Zone848 factory1410EC820 -> reader141022BE0 -> callback141175D50
    // ->140427600 WORD+32 -> ShurikenTacticWnd event1179.
    public const ushort ShurikenEnergyMessage = 37551;
    public static byte[] Shuriken(ushort value)
    {
        if (value > 5) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ShurikenEnergyMessage).U16(value).Build();
    }

    // Zone:782 registration1411561EE -> reader141129850 (two dwords)
    // -> callback141175120 -> 14041DC20 mask4 -> AxeTacticWnd event1078
    // -> 1409793B0 signed low16 -> 140979450 tooltip + value*0.01 bar.
    // V15 OnCast/timer decide when to publish; this encoder changes no state.
    public static byte[] Fury(int currentValue) => new PacketWriter(ClassResourceMessage)
        .U32(AxeClassMask).U32(unchecked((uint)currentValue)).Build();

    // Impact14041DC20 mask0x400 -> TachiTacticWnd event1078.
    public static byte[] Grudge(int value)
    {
        if (value is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ClassResourceMessage).U32(1024).U32((uint)value).Build();
    }

    // Current14041DC20 mask0x40000 consumes the signed DWORD at+36,
    // writes player+3132 and dispatches the Dragon Staff window event1078.
    // Capacity and balance policy are separate current-source candidate rules.
    public static byte[] DragonPower(int value) => new PacketWriter(ClassResourceMessage)
        .U32(262144).U32(unchecked((uint)value)).Build();

    // Current14041DC31/DC96: mask0x20000, signed value; nonnegative
    // writes UI float+3128, negative sends the consumption/reset event only.
    public static byte[] BloodEnergy(int value)
    {
        if (value is < -1 or > 10) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ClassResourceMessage).U32(131072).U32(unchecked((uint)value)).Build();
    }

    // Current14041DC20 mask4096 writes the Holy Sword UI float+3120.
    public static byte[] HolySword(int value)
    {
        if (value is < 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(value));
        return new PacketWriter(ClassResourceMessage).U32(4096).U32((uint)value).Build();
    }
}
