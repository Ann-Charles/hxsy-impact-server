using System.Buffers.Binary;

namespace Impact.Server.Domain;

// Impact .58 ModelModifier: preserve its three equipment words and all non-style bits.
public sealed record CharacterAppearance(ulong Word0, ulong Word1, ulong Word2, ulong Modifier)
{
    public uint BodyType => (uint)((Modifier >> 36) & 3);
    public byte Face => (byte)((Modifier >> 6) & 63);
    public byte Hair => (byte)((Modifier >> 12) & 63);
    public byte HairColor => (byte)((Modifier >> 18) & 63);
    public byte SkinColor => (byte)((Modifier >> 24) & 63);
    public byte EyeColor => (byte)((Modifier >> 30) & 63);

    public static CharacterAppearance Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 32) throw new InvalidDataException("appearance-size/expected-32");
        return new(BinaryPrimitives.ReadUInt64LittleEndian(bytes), BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt64LittleEndian(bytes[16..]), BinaryPrimitives.ReadUInt64LittleEndian(bytes[24..]));
    }

    public byte[] ToBytes()
    {
        var bytes = new byte[32];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, Word0);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(8), Word1);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(16), Word2);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(24), Modifier);
        return bytes;
    }

    public CharacterAppearance Apply(CharacterAppearanceSelection selection)
    {
        selection.ValidateLayout();
        const ulong styleMask = 0x3FFFFFFFC0;
        var style = ((ulong)selection.BodyType << 36) | ((ulong)selection.Face << 6) | ((ulong)selection.Hair << 12)
            | ((ulong)selection.HairColor << 18) | ((ulong)selection.SkinColor << 24) | ((ulong)selection.EyeColor << 30);
        return this with { Modifier = (Modifier & ~styleMask) | style };
    }
}

public sealed record CharacterAppearanceSelection(byte BodyType, byte Face, byte Hair, byte HairColor,
    byte SkinColor, byte EyeColor, byte Field7, byte Field8)
{
    public void ValidateLayout()
    {
        if (BodyType > 3 || Face > 63 || Hair > 63 || HairColor > 63 || SkinColor > 63 || EyeColor > 63)
            throw new InvalidDataException("appearance-selection/outside-model-modifier-layout");
        // Current panel echoes unchecked((byte)(PlayerData+0xd0 - 1)) in Field7 (255 when PlayerData+0xd0==0,
        // 0 when PlayerData+0xd0==1) and literal 0 in Field8 (.63 0x140894e0c / 0x140895887).
        if (Field7 is not (0 or byte.MaxValue) || Field8 != 0)
            throw new InvalidDataException("appearance-selection/unmapped-field7-or-field8");
    }
}
