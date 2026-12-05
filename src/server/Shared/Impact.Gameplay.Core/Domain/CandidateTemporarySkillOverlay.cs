namespace Impact.Server.Domain;

// A temporary source overlays the permanent learned snapshot; zero is an
// explicit withdrawal in this overlay only, never a persisted level-zero row.
public static class CandidateTemporarySkillOverlay
{
    public static IReadOnlyDictionary<ushort, ushort> Create(IReadOnlyDictionary<ushort, ushort> permanent,
        IReadOnlyDictionary<ushort, ushort> grants, IReadOnlyDictionary<ushort, ushort> replacements)
    {
        var effective = permanent.Where(value => value.Value != 0).ToDictionary();
        foreach (var (skill, rank) in grants.Where(value => value.Value != 0))
            effective[skill] = Math.Max(rank, effective.GetValueOrDefault(skill));
        var pending = replacements.ToDictionary();
        if (pending.Any(value => value.Key == 0 || value.Value == 0 || value.Key == value.Value))
            throw new InvalidDataException("temporary-skill-replacement-identity-unqualified");
        while (pending.Count != 0)
        {
            var ready = pending.Where(value => !pending.Values.Contains(value.Key)).OrderBy(value => value.Key).ToArray();
            if (ready.Length == 0) throw new InvalidDataException("temporary-skill-replacement-cycle");
            foreach (var (from, to) in ready)
            {
                if (effective.Remove(from, out var rank)) effective[to] = Math.Max(rank, effective.GetValueOrDefault(to));
                pending.Remove(from);
            }
        }
        var overlay = effective.Where(value => permanent.GetValueOrDefault(value.Key) != value.Value).ToDictionary();
        foreach (var key in permanent.Where(value => value.Value != 0 && !effective.ContainsKey(value.Key)).Select(value => value.Key)) overlay[key] = 0;
        return overlay;
    }

    public static IReadOnlyDictionary<ushort, ushort> Apply(IReadOnlyDictionary<ushort, ushort> permanent,
        IReadOnlyDictionary<ushort, ushort> overlay)
    {
        var effective = permanent.Where(value => value.Value != 0).ToDictionary();
        foreach (var (skill, rank) in overlay)
            if (rank == 0) effective.Remove(skill);
            else effective[skill] = Math.Max(rank, effective.GetValueOrDefault(skill));
        return effective;
    }
}
