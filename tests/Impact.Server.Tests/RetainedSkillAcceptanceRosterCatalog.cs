using Impact.Server.Persistence.ClientData;

// Current Catalog labels and the three original complete roster definitions
// only. Resolving a route never opens a journal, authenticates or accesses PG.
internal static class RetainedSkillAcceptanceRosterCatalog
{
    internal const string SixProfessionJournalName = "six-profession-party-experts60";
    internal sealed record Route(string JournalName,
        IReadOnlyList<(uint Mask, string Key, string Name)> Professions,
        uint ClassMask, string Filter, string CanonicalName);

    internal static (uint Mask, string Key, string Name)[] OriginalSix(ClientResourceCatalog resources)
    {
        var classes = new ClientSkillCatalog(resources).Classes;
        (string Name, string Key)[] requested = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        return requested.Select(request =>
        {
            var current = classes.Where(current => current.Name == request.Name).ToArray();
            if (current.Length != 1) throw new InvalidDataException("Retained six-profession label is not unique in the current Catalog: " + request.Name);
            return (Mask: current[0].ClassMask, request.Key, Name: "组测" + current[0].Name);
        }).ToArray();
    }

    internal static Route Resolve(ClientResourceCatalog resources, string? selector)
    {
        var original = Resolve(All(resources), selector);
        var journal = Environment.GetEnvironmentVariable("HXSY_RETAINED_ACCEPTANCE_JOURNAL");
        return journal is null ? original : Supplemental(original, journal);
    }

    // Explicit supplemental real identities share every existing native,
    // owner/Confirmed and Catalog gate. Original21 routing remains unchanged.
    internal static Route Supplemental(Route original, string journal)
    {
        if (!journal.StartsWith("retained-skill-tier-", StringComparison.Ordinal)
            || journal.Length is < 20 or > 100
            || journal.Any(c => c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-'))
            throw new InvalidDataException("Supplemental skill-tier journals require an explicit safe retained-skill-tier-* basename.");
        return original with { JournalName = journal,
            Professions = Array.AsReadOnly(new[] { original.Professions.Single(p => p.Mask == original.ClassMask) }) };
    }

    internal static Route Resolve(IReadOnlyList<Route> routes, string? selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
            throw new InvalidDataException("Release acceptance requires one explicit current profession name or existing retained filter.");
        var matches = routes.Where(route => route.Filter == selector || route.CanonicalName == selector).ToArray();
        return matches.Length == 1 ? matches[0]
            : throw new InvalidDataException("Release acceptance profession/filter is not unique in the current retained21 Catalog: " + selector);
    }

    internal static IReadOnlyList<Route> All(ClientResourceCatalog resources)
    {
        var classes = new ClientSkillCatalog(resources).Classes;
        if (classes.Count != 21 || classes.Select(current => current.ClassMask).Distinct().Count() != 21
            || classes.Select(current => current.Name).Distinct(StringComparer.Ordinal).Count() != 21)
            throw new InvalidDataException("Retained release routing requires the current21 distinct canonical professions.");
        var groups = new (string Journal, IReadOnlyList<(uint Mask, string Key, string Name)> Professions)[]
        {
            (PersistentCombatRoster.FourProfessionJournalName, PersistentCombatRoster.FourProfessionSelections),
            (SixProfessionJournalName, Array.AsReadOnly(OriginalSix(resources))),
            (FiveServiceLiveProtocolTests.RemainingProfessionJournalName,
                Array.AsReadOnly(FiveServiceLiveProtocolTests.GetRemainingProfessionSelections(resources)))
        };
        var rows = new List<Route>();
        foreach (var group in groups)
            foreach (var profession in group.Professions)
            {
                var current = classes.Where(current => current.ClassMask == profession.Mask
                    && profession.Name == "组测" + current.Name).ToArray();
                if (current.Length != 1)
                    throw new InvalidDataException("Original retained profession definition differs from the current Catalog: " + profession.Key);
                rows.Add(new(group.Journal, group.Professions, current[0].ClassMask, profession.Key, current[0].Name));
            }
        if (rows.Count != 21 || rows.Select(route => route.ClassMask).Distinct().Count() != 21
            || rows.Select(route => route.Filter).Distinct(StringComparer.Ordinal).Count() != 21
            || !rows.Select(route => route.ClassMask).Order().SequenceEqual(classes.Select(current => current.ClassMask).Order())
            || rows.Any(route => rows.Count(other => other.Filter == route.CanonicalName || other.CanonicalName == route.Filter) != 0))
            throw new InvalidDataException("The original4/6/11 retained groups do not cover exactly the current21 unambiguous professions.");
        return rows.AsReadOnly();
    }
}
