namespace Impact.Server.Protocol;

// Impact18.0.1.58 only. S18972 reader141137F00/consumer1404245D0;
// S39132 reader141138050/consumer140412830. See gm-presentation.18.0.1.58.md.
public static class GmPresentationPackets
{
    public const ushort EffectMessage = ActorPresentationPackets.EffectMessage;
    public const ushort SoundMessage = 39132;
    // Local preview channel in the client's sound-token map, not a game resource ID.
    public const uint SoundToken = 0x474D0001;

    public static byte[] ActorEffect(uint actorId, int effectId, int seconds = 3, int actionId = 0)
    {
        if (actorId == 0 || effectId <= 0 || seconds is < 1 or > 30 || actionId is < 0 or > 0x7FFFFF)
            throw new ArgumentOutOfRangeException(nameof(effectId));
        // Six DWORDs become object+32..+52. Attached mode0 uses +32*0.1
        // seconds, +36 as rounded float action ID, +44 as signed integer effect
        // ID, +48 actor ID and +52 bone selector (zero means native L04).
        // Empty name/key0/remove0 excludes the separate world-effect branch.
        return ActorPresentationPackets.AttachedEffect(actorId, effectId, seconds * 10f, actionId);
    }

    public static bool IsSoundStem(string value) => value.Length is > 0 and <= 64
        && value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-');

    public static byte[] Sound(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        if (!IsSoundStem(stem)) throw new ArgumentException("A sound resource basename is required.", nameof(stem));
        // Native bridge supplies sound\ and .ogg; zero XYZ selects nonspatial playback.
        return new PacketWriter(SoundMessage).String(stem)
            .U32(0).U32(0).U32(0).Byte(0).Byte(0).U32(SoundToken).Build();
    }

    public static byte[] StopSound() => new PacketWriter(SoundMessage).String(string.Empty)
        .U32(0).U32(0).U32(0).Byte(0).Byte(1).U32(SoundToken).Build();
}
