using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

namespace Impact.Server.Persistence;

// One whole-class rule for main-bar skill shortcuts: every current-profession
// main-weapon skill the profile already qualifies for, ordered by source skill id
// and encoded with the same UI reference the client uses. Creation-time seeding and
// the spell_on reward path share this planner, so the selection and the encoding
// cannot drift apart and no per-skill exception exists anywhere in the chain.
public static class SkillHotbarPlanner
{
    public static ulong SkillReference(ushort skillId) => (6UL << 56) | ((ulong)skillId << 28) | skillId;

    public static IReadOnlyList<IReadOnlyList<ulong>> EmptyBars() => Array.AsReadOnly(
        Enumerable.Range(0, HotbarPackets.BarCount).Select(_ => (IReadOnlyList<ulong>)Array.AsReadOnly(
            Enumerable.Repeat(HotbarPackets.EmptySlot, HotbarPackets.SlotsPerBar).ToArray())).ToArray());

    public static IReadOnlyList<ulong> MainBarValues(ClientSkillCatalog skills, CharacterInitialProfile profile)
    {
        var profession = skills.Classes.SingleOrDefault(c => c.ClassMask == profile.ClassMask)
            ?? throw new InvalidDataException("Unknown current profession for skill shortcuts.");
        var registered = skills.GetLevelAbilities(profile).Where(a => a.RawValue != 0).Select(a => a.SkillId).ToHashSet();
        return profession.Skills.Where(s => s.Kind == 2 && registered.Contains(s.SkillId) && s.MainRequiredLevel <= profile.Level)
            .OrderBy(s => s.SkillId).Select(s => SkillReference(s.SkillId)).ToArray();
    }

    // Only free main-bar slots are seeded: custom slots and the other bars are preserved.
    public static IReadOnlyList<HotbarSlotRequest> Plan(IReadOnlyList<IReadOnlyList<ulong>> bars, IReadOnlyList<ulong> values)
    {
        if (bars.Count != HotbarPackets.BarCount || bars.Any(b => b.Count != HotbarPackets.SlotsPerBar))
            throw new InvalidDataException("Hotbar layout differs from the current client bar and slot counts.");
        var occupied = bars.SelectMany(b => b).ToHashSet();
        var free = Enumerable.Range(0, HotbarPackets.SlotsPerBar).Where(slot => bars[0][slot] == HotbarPackets.EmptySlot).ToArray();
        var requests = new List<HotbarSlotRequest>();
        foreach (var value in values)
        {
            if (occupied.Contains(value)) continue;
            if (requests.Count == free.Length) break;
            occupied.Add(value);
            requests.Add(new HotbarSlotRequest(0, checked((ushort)free[requests.Count]), value));
        }
        return requests;
    }
}
