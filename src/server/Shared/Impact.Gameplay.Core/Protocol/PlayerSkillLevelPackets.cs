using System.Buffers.Binary;
using Impact.Server.Domain;

namespace Impact.Server.Protocol;

// A client view of the same compiled modifiers used by skill formulas. The
// authoritative learned values remain base levels, including zero tombstones.
public static class PlayerSkillLevelPackets
{
    public static bool RewritesValues(byte[] frame) => frame.Length >= 2
        && BinaryPrimitives.ReadUInt16LittleEndian(frame) is PlayerSkillRegistrationPackets.Message
            or PlayerSkillRegistrationPackets.ValuesMessage or PlayerSkillRegistrationPackets.ReplacementMessage
            or PlayerSkillRegistrationPackets.LearnedSetMessage;

    public static IReadOnlyDictionary<ushort, ushort> Values(PlayerBattleAttributeSnapshot attributes,
        IReadOnlyDictionary<ushort, ushort> registered, Func<ushort, uint> weaponMask,
        Func<ushort, ushort?>? spellGroup = null)
        => registered.Where(pair => pair.Value != 0).ToDictionary(pair => pair.Key, pair =>
        {
            var mask = weaponMask(pair.Key);
            // Group-level contributions apply only to weapon skills. Common
            // registrations (including movement) need no weapon group source;
            // asking eagerly can fault a committed Road result unnecessarily.
            var group = mask == 0 || attributes.Skills.GroupLevels.Count == 0 ? (ushort)0
                : spellGroup?.Invoke(pair.Key)
                    ?? throw new InvalidDataException($"effective-skill-level-current-group-unavailable/{pair.Key}");
            return attributes.Skills.EffectiveLevel(pair.Value, mask, group);
        });

    public static IReadOnlyList<byte[]> Changes(IReadOnlyDictionary<ushort, ushort> values,
        IReadOnlyDictionary<ushort, ushort> published, bool restoreAfterRegistration = false)
    {
        var changed = values.Where(pair => restoreAfterRegistration
            || !published.TryGetValue(pair.Key, out var previous) || previous != pair.Value)
            .OrderBy(pair => pair.Key).ToArray();
        return changed.Length == 0 ? [] : [PlayerSkillRegistrationPackets.UpdateEffectiveValues(changed)];
    }
}
