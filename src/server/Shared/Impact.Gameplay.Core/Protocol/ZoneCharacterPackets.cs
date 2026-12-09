using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Protocol;

public static class ZoneCharacterPackets
{
    public const ushort StateMessage = 4038;

    // .58 reader 0x1411308B0; copy 0x141086DC0; player construction 0x1403C3970.
    // Offsets below are relative to the client's packet object, not wire offsets.
    public static byte[] State(Character character)
    {
        ArgumentNullException.ThrowIfNull(character);
        return State(character, CharacterInitialProfile.Create(checked((uint)character.ClassId)));
    }

    public static byte[] State(Character character, CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(profile);
        if (character.Appearance.Length != 32)
            throw new InvalidDataException("Zone character appearance requires exactly 32 bytes.");
        if (character.ClassId <= 0 || character.ClassId > 0x100000 || (character.ClassId & (character.ClassId - 1)) != 0)
            throw new InvalidDataException("Zone character requires a supported local class bit.");
        if (profile.ClassMask != character.ClassId || profile.Level == 0)
            throw new InvalidDataException("Zone character profile has a mismatched class or invalid level.");
        CharacterClassRules.ValidateSecondary(profile.ClassMask, profile.SecondaryClassMask);
        if (profile.HudPanelId == 0)
            throw new InvalidDataException("Zone character requires a nonzero HUD panel resource ID.");

        var packet = new PacketWriter(StateMessage)
            .U32(checked((uint)character.Id)) // +32 identity; first string +40 is the name.
            .String(character.Name).String("").String("")
            .U32(profile.PacketField136Bits).Byte(profile.PacketField140) // +136/+140 semantics pending.
            .U32(profile.ActorFlags & ~ActorStatePackets.InCombatFlag) // Combat belongs to the new Map lease, not saved flags.
            .U16(profile.Level).U32(profile.CurrentHp).U32(profile.MaxHp).U32(profile.EffectiveCharacterStateFlags) // +148/+152/+156/+172.
            .Raw(character.Appearance); // +192, verbatim stored appearance.
        ZeroU64(packet); // +232
        packet.U32((uint)profile.Experience).U32((uint)(profile.Experience >> 32)); // +240 current-level XP.
        ZeroU64(packet); // +256
        packet.U16(0).U16(0) // +320 set<u32>, +336 map<u16, map<u16,u32>>.
            .U16(0).String("").String("").String("").U32(0); // +352, +360/+392/+424, +496.
        EmptyRecord(packet); // +504: fixed 35-byte record, reader 0x141092890.
        packet.U16(0).U16(0).Byte(0).U32(0).Byte(0).U16(0).U16(0) // +552 through +568.
            .U16(5); // +576 has five constructed records; keep the fixed cardinality explicit.
        for (var index = 0; index < 5; index++) EmptyRecord(packet);
        packet.U32(0).U16(0).U16(0) // +600, +604, +608 vector<u16> count.
            .U32(0).U16(0).Byte(0).Byte(0).Byte(0).U16(0); // +648 through +658.
        ZeroU64(packet); // +664
        packet.U32(0); // +672
        ZeroU64(packet); // +680
        packet.U16(0).U16(0).U16(0).U32(0).U32(0).Byte(0) // +688/+690/+692, +728/+732/+736.
            .U16(0).U16(0) // +696/+712 maps<u16,u16>.
            .U16(2).U32(checked((uint)character.ClassId)).U32(profile.SecondaryClassMask) // +740/+744 class masks.
            .U16(profile.PacketField176).U16(profile.SurvivalGhostMode).U32(profile.PacketField180)
            .U32(0).U32(0).U32(0) // +176/+178/+180/+184/+748/+752.
            .U16(0) // +760 map<u16, pair<u32,u32>>.
            .U16(0).U32(0).U32(0).U16(0) // +776/+780/+784, +792 vector<u32> count.
            .U16(profile.ActiveEquipmentGroup).U32(profile.PacketField820).U32(profile.PacketField824)
            .U32(profile.PacketField828).U16(profile.PacketField832).U32(0) // +816 through +836.
            .U16(0).U16(0).U16(profile.HudPanelId).U16(0) // +840/+842/+844 HUD panel, +848 map<u16,pair<u16,u32>> count.
            .U16(0).U16(0) // +864, +872 map<u16,map<u32,u32>> count.
            .U16(0); // .62 reader 0x1411571AD also reads the +888 nested map count.
        return packet.Build();
    }

    // .58 reader 0x141130480: u16 count, then (u16 key, u64 value).
    // Observed initial keys are all zero; their individual business meanings are still unconfirmed.
    public static byte[] ExtendedProperties(CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(profile.ExtendedProperties);
        var packet = new PacketWriter(57005).U16(checked((ushort)profile.ExtendedProperties.Count));
        foreach (var (key, value) in profile.ExtendedProperties.OrderBy(entry => entry.Key))
            packet.U16(key).U32((uint)value).U32((uint)(value >> 32));
        return packet.Build();
    }

    private static void ZeroU64(PacketWriter packet) => packet.U32(0).U32(0);

    // 0x1403BB840 constructs every scalar and all four nested u32/byte entries as zero.
    private static void EmptyRecord(PacketWriter packet)
    {
        packet.U32(0).U16(0);
        ZeroU64(packet);
        packet.Byte(0);
        for (var index = 0; index < 4; index++) packet.U32(0).Byte(0);
    }
}
