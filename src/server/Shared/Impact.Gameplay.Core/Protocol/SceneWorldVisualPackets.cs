using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class SceneWorldVisualPackets
{
    // Impact.58 reader141137F00→1404245D0 world branch→SceneEffect140497090.
    // A nonempty canonical effect.ini key selects XYZ/token world creation;
    // empty key+remove1 deletes that exact token. Actor/effect operands stay0.
    public static byte[] Create(SceneWorldVisualPlay value)
    {
        if (value.Token == 0 || value.ResourceKey.Length is 0 or > 128 || value.ResourceKey.Any(c => !char.IsAsciiLetterOrDigit(c))
            || !float.IsFinite(value.Location.X) || !float.IsFinite(value.Location.Y) || !float.IsFinite(value.Height))
            throw new ArgumentException("Invalid canonical world visual source.", nameof(value));
        return new PacketWriter(ActorPresentationPackets.EffectMessage).U32(BitConverter.SingleToUInt32Bits(value.Location.X))
            .U32(BitConverter.SingleToUInt32Bits(value.Location.Y)).U32(BitConverter.SingleToUInt32Bits(value.Height))
            .U32(0).U32(0).U32(0).String(value.ResourceKey).U32(value.Token).Byte(0).Build();
    }

    public static byte[] Delete(uint token)
    {
        if (token == 0) throw new ArgumentOutOfRangeException(nameof(token));
        return new PacketWriter(ActorPresentationPackets.EffectMessage).U32(0).U32(0).U32(0)
            .U32(0).U32(0).U32(0).String(string.Empty).U32(token).Byte(1).Build();
    }
}
