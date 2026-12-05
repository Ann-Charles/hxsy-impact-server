using System.Collections.ObjectModel;
using System.Globalization;
using Impact.Server.Domain;

namespace Impact.Server.Protocol;

public readonly record struct PlayerSkillModifierKey(ushort Kind, ushort Group);

public static class PlayerSkillModifierPackets
{
    public const ushort Message = 19225;

    // Zone650 reader1411431D0 ->140439510 ->1404CA630. An absent group
    // inserts field36; an existing group takes field40. Both carry the same
    // absolute value so repeated publication and zero removal are idempotent.
    public static byte[] Value(PlayerSkillModifierKey key, int value)
    {
        if (key.Kind is not (1 or 8 or 9 or 10 or 11 or 12 or 17) || key.Group == 0)
            throw new InvalidDataException("Unqualified native skill group modifier.");
        return new PacketWriter(Message).U16(key.Kind).U16(key.Group)
            .U32(unchecked((uint)value)).U32(unchecked((uint)value)).Build();
    }

    public static IReadOnlyDictionary<PlayerSkillModifierKey, int> Values(PlayerBattleAttributeSnapshot snapshot)
    {
        var values = new Dictionary<PlayerSkillModifierKey, int>();
        const string prefix = "combat.spell-modifier.";
        foreach (var channel in snapshot.Channels.Values.Where(c => c.Definition.Id.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var parts = channel.Definition.Id[prefix.Length..].Split('.');
            if (parts.Length != 2 || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var kind)
                || !ushort.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var group)
                || channel.Value != Math.Truncate(channel.Value))
                throw new InvalidDataException("Invalid compiled skill group modifier.");
            var key = new PlayerSkillModifierKey(kind, group);
            var value = checked((int)channel.Value);
            _ = Value(key, value);
            if (value != 0) values.Add(key, value);
        }
        return new ReadOnlyDictionary<PlayerSkillModifierKey, int>(values);
    }

    public static IReadOnlyList<byte[]> Changes(IReadOnlyDictionary<PlayerSkillModifierKey, int> current,
        IReadOnlyDictionary<PlayerSkillModifierKey, int> previous)
        => current.Keys.Concat(previous.Keys).Distinct().OrderBy(key => key.Kind).ThenBy(key => key.Group)
            .Where(key => current.GetValueOrDefault(key) != previous.GetValueOrDefault(key))
            .Select(key => Value(key, current.GetValueOrDefault(key))).ToArray();
}
