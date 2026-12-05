using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public static class InitialStatsPackets
{
    public const ushort DerivedStatsMessage = 8825;

    // Impact .58 reader 0x141129FA0, handler 0x14116D350, UI bridge 0x140406150.
    // Object offsets are not wire offsets: the body has 54 bytes in the order below.
    public static byte[] DerivedStats(CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.MaxHp == 0 || profile.ClassMask == 0 || profile.ClassMask > 0x100000
            || (profile.ClassMask & (profile.ClassMask - 1)) != 0)
            throw new InvalidDataException("Derived statistics require a valid character profile.");
        float[] scalars = [profile.DerivedField48,
            profile.DerivedField52,
            profile.DerivedField56,
            profile.DerivedField64,
            profile.DerivedField68];
        if (scalars.Any(value => !float.IsFinite(value) || value < 0f) || profile.DerivedField64 == 0f)
            throw new InvalidDataException("Derived statistics require finite, nonnegative values and a positive base rate.");

        return new PacketWriter(DerivedStatsMessage)
            .U32(profile.DerivedField32) // +32 -> PlayerData+24; Critical (Text492).
            .U32(profile.DerivedField80) // +80 -> PlayerData+28; Speed (Text493), not an attack duration.
            .U32(profile.MaxHp) // +44 -> PlayerData+32, proved max-HP getter 0x140477DC0.
            .U32(profile.DerivedField36).U32(profile.DerivedField40) // -> PlayerData+36/+40.
            .U32(BitConverter.SingleToUInt32Bits(profile.DerivedField48)) // -> PlayerData+44; CriticalDamage percent.
            .U32(BitConverter.SingleToUInt32Bits(profile.DerivedField52)) // -> PlayerData+48; HitRate percent.
            .U32(BitConverter.SingleToUInt32Bits(profile.DerivedField56)) // -> PlayerData+52; Healing percent.
            .U16(profile.DerivedField60) // -> PlayerData+56, scaled by 0.1.
            .U32(BitConverter.SingleToUInt32Bits(profile.DerivedField64)) // -> PlayerData+16, scaled by 0.01.
            .U32(BitConverter.SingleToUInt32Bits(profile.DerivedField68)) // -> PlayerData+20.
            .U32(profile.DerivedField72).U32(profile.DerivedField76) // -> PlayerData+68/+72; WeaponValue1/2 damage.
            .U32(profile.PacketField180) // +84 -> PlayerData+80; current equipment score.
            .Build();
    }
}
