using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// Impact .58 S57191: primary bridge140415A50 writes own PlayerData rates.
// Basic EquipmentWnd uses these in its normal calculation, independently of S8825.
public static class PlayerPanelAttributePackets
{
    public const ushort FirstAttributeRateKey = 1337;
    public const ushort FirstAttributeFlatKey = 1343;

    // Impact140415A50 stores keys1337..1348 at PlayerData+4*key-3724.
    // 140C7FE00's native formulas add +1648..+1668 after the six-axis rates.
    public static IReadOnlyList<byte[]> DerivedAttributeFlats(uint actorId, CharacterInitialProfile profile)
    {
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (profile.NativePanelFlatAdjustments is not { } values) return [];
        int[] axes = [values.Attack, values.Critical, values.Speed, values.MaxHp, values.Defence, values.Dodge];
        return Array.AsReadOnly(axes.Select((value, index) => new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage)
            .U32(actorId).U16(checked((ushort)(FirstAttributeFlatKey + index)))
            .U32(BitConverter.SingleToUInt32Bits(value)).Byte(0).Build()).ToArray());
    }

    public static IReadOnlyList<byte[]> ConditionalAttributes(uint actorId, PlayerBattleAttributeSnapshot snapshot)
        => Array.AsReadOnly(ConditionalAttributeValues(actorId, snapshot).Select(pair =>
            ConditionalAttribute(actorId, pair.Key, pair.Value)).ToArray());

    public static byte[] ConditionalAttribute(uint actorId, ushort key, float value)
    {
        if (actorId == 0 || (key != 1022 && key is < 1072 or > 1336) || !float.IsFinite(value))
            throw new InvalidDataException("Invalid qualified panel attribute value.");
        return new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actorId)
            .U16(key).U32(BitConverter.SingleToUInt32Bits(value)).Byte(0).Build();
    }

    public static IReadOnlyDictionary<ushort, float> ConditionalAttributeValues(uint actorId, PlayerBattleAttributeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (actorId == 0 || snapshot.ActorId != actorId)
            throw new InvalidDataException("Panel snapshot actor mismatch.");
        // Publish complete absolute channels, including zero after removal.
        // Basic rates use their existing profile exit; unknown panel rows do
        // not acquire a value merely because the client can display them.
        return new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, float>(
            snapshot.Definitions.Values.Where(d => PlayerBattleAttributeSnapshot.IsQualified(d)
                && (d.NativeKey == 1022 || d.NativeKey is >= 1072 and <= 1336))
            .GroupBy(d => checked((ushort)d.NativeKey!.Value)).OrderBy(g => g.Key).ToDictionary(group => group.Key, group =>
            {
                float value = 0;
                foreach (var definition in group)
                    value += (float)(snapshot.Channels.GetValueOrDefault(definition.Id)?.Value ?? 0);
                // The common2086 bucket is in tenths; current native key1022
                // stores an integer in hundredths. It is not a speed rating.
                if (group.Key == 1022) value *= 10;
                if (!float.IsFinite(value)) throw new InvalidDataException("Nonfinite panel attribute.");
                return value;
            }));
    }

    // Absolute, complete equipment + active-effect snapshot. Null is unknown,
    // while six explicit zeros clear previously published contributions.
    public static IReadOnlyList<byte[]> DerivedAttributeRates(uint actorId, CharacterInitialProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (actorId == 0) throw new ArgumentOutOfRangeException(nameof(actorId));
        if (profile.DerivedAttributePercentages is not { } rates) return [];
        float[] values = [rates.Attack, rates.Critical, rates.Speed, rates.MaxHp, rates.Defence, rates.Dodge];
        if (values.Any(value => !float.IsFinite(value)))
            throw new InvalidDataException("Player panel rates require a complete finite attribute snapshot.");

        return Array.AsReadOnly(values.Select((value, index) =>
            new PacketWriter(ActorStatePackets.PropertyAbsoluteMessage).U32(actorId)
                .U16(checked((ushort)(FirstAttributeRateKey + index)))
                .U32(BitConverter.SingleToUInt32Bits(value)).Byte(0).Build()).ToArray());
    }
}
