using System.Globalization;
using System.Text;
using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class CharacterAppearancePackets
{
    public const ushort Request = 13726;
    public const ushort StateMessage = 38006;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    // .58 FaceChange 140893D20 -> 1403A1050: one u16-length UTF-8 string, eight decimal fields.
    public static CharacterAppearanceSelection Read(PacketReader reader)
    {
        var length = reader.U16();
        if (length is 0 or > 128) throw new InvalidDataException("appearance-request/string-size");
        string text;
        try { text = StrictUtf8.GetString(reader.Raw(length)); }
        catch (DecoderFallbackException error) { throw new InvalidDataException("appearance-request/utf8", error); }
        reader.End();
        var fields = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 8) throw new InvalidDataException("appearance-request/expected-eight-fields");
        var values = new byte[8];
        for (var i = 0; i < values.Length; i++)
            if (!byte.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i]))
                throw new InvalidDataException($"appearance-request/invalid-field{i + 1}");
        var result = new CharacterAppearanceSelection(values[0], values[1], values[2], values[3],
            values[4], values[5], values[6], values[7]);
        result.ValidateLayout();
        return result;
    }

    // Reader14041EF20 -> bridge140423CF0 -> actor14034DB30. Six flags consume six u32 values
    // in bit order; body bit8 reloads the model, bits16..256 set its style. No spawn/HP replay.
    public static byte[] State(uint actor, CharacterAppearance appearance)
    {
        if (actor == 0) throw new ArgumentOutOfRangeException(nameof(actor));
        return new PacketWriter(StateMessage).U32(actor).Byte(0).U32(0x1F8).U16(6)
            .U32(appearance.BodyType).U32(appearance.Face).U32(appearance.Hair)
            .U32(appearance.HairColor).U32(appearance.SkinColor).U32(appearance.EyeColor).U16(0).Build();
    }
}
