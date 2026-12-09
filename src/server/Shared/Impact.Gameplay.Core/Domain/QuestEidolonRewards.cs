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
            var created = owned.TryAdd(partner, new(partner, 1, 1, new Dictionary<byte, uint>()));
            // Seed a team slot when the grant creates ownership, or when this
            // character has no team yet while another character on the same
            // account already unlocked the partner.
            if (!created && team.Count != 0) continue;
            if (team.Any(p => p.PartnerClientId == partner)) continue;
            var slot = Enumerable.Range(0, 4).FirstOrDefault(s => team.All(p => p.Slot != s), -1);
            if (slot >= 0) team.Add(new((byte)slot, partner));
        }
        // Account-shared Eidolons: if this character has no team rows yet but
        // the account already owns Eidolons (e.g. unlocked by another character
        // on the same account), project up to 4 owned partners into slots 0..3
        // so all characters share the account's Eidolon roster immediately.
        if (team.Count == 0 && owned.Count > 0)
        {
            byte nextSlot = 0;
            foreach (var partner in owned.Values.OrderBy(p => p.PartnerClientId).Take(4))
                team.Add(new(nextSlot++, partner.PartnerClientId));
        }
        foreach (var (partner, growth) in profile.EidolonGrowthRewards)
            if (owned.TryGetValue(partner, out var state) && growth.Version > state.GrowthVersion)
                owned[partner] = state with { Level = growth.Level, Experience = growth.Experience, GrowthVersion = growth.Version };
        return baseline with { Owned = owned.Values.Select(p => p with
            { Level = Math.Max(p.Level, profile.QuestEidolonMinimumLevel) }).OrderBy(p => p.PartnerClientId).ToArray(),
            Team = team.OrderBy(p => p.Slot).ToArray() };
    }
}
