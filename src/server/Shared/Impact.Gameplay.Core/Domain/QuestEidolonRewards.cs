namespace Impact.Server.Domain;

// Current mission operands supply direct partner keys. Minimum level is a
// monotonic reward floor; neither a retest nor a replay downgrades owned growth.
public static class QuestEidolonRewards
{
    public static EidolonSnapshot Project(EidolonSnapshot baseline, CharacterInitialProfile profile)
    {
        var owned = baseline.Owned.ToDictionary(p => p.PartnerClientId);
        var team = baseline.Team.ToList();
        foreach (var partner in profile.QuestEidolonRewards)
        {
            // Seed a team slot only when the grant first creates ownership.
            // Reprojection must preserve a later deliberate team removal.
            if (!owned.TryAdd(partner, new(partner, 1, 1, new Dictionary<byte, uint>()))) continue;
            var slot = Enumerable.Range(0, 4).FirstOrDefault(s => team.All(p => p.Slot != s), -1);
            if (slot >= 0) team.Add(new((byte)slot, partner));
        }
        foreach (var (partner, growth) in profile.EidolonGrowthRewards)
            if (owned.TryGetValue(partner, out var state) && growth.Version > state.GrowthVersion)
                owned[partner] = state with { Level = growth.Level, Experience = growth.Experience, GrowthVersion = growth.Version };
        return baseline with { Owned = owned.Values.Select(p => p with
            { Level = Math.Max(p.Level, profile.QuestEidolonMinimumLevel) }).OrderBy(p => p.PartnerClientId).ToArray(),
            Team = team.OrderBy(p => p.Slot).ToArray() };
    }
}
