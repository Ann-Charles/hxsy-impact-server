using Impact.Server.Persistence.ClientData;

internal static class RetainedSkillAcceptanceRoutingTests
{
    // Pure current SQLite/Catalog resolution. No credential journal, PG,
    // account preparation, service, native request or fixture is involved.
    internal static void Run(ClientResourceCatalog resources)
    {
        var routes = RetainedSkillAcceptanceRosterCatalog.All(resources);
        var groups = routes.GroupBy(route => route.JournalName).ToDictionary(group => group.Key, group => group.Count());
        Require(routes.Count == 21 && groups.Count == 3
            && groups[PersistentCombatRoster.FourProfessionJournalName] == 4
            && groups[RetainedSkillAcceptanceRosterCatalog.SixProfessionJournalName] == 6
            && groups[FiveServiceLiveProtocolTests.RemainingProfessionJournalName] == 11,
            "Retained21 routing changed the original complete4/6/11 journal boundaries.");
        foreach (var route in routes)
        {
            var named = RetainedSkillAcceptanceRosterCatalog.Resolve(routes, route.CanonicalName);
            var filtered = RetainedSkillAcceptanceRosterCatalog.Resolve(routes, route.Filter);
            Require(named.ClassMask == route.ClassMask && filtered.ClassMask == route.ClassMask
                && named.JournalName == route.JournalName && filtered.JournalName == route.JournalName
                && named.Filter == route.Filter && filtered.CanonicalName == route.CanonicalName
                && named.Professions.Count == groups[route.JournalName]
                && named.Professions.Count(member => member.Mask == route.ClassMask && member.Key == route.Filter) == 1,
                "A single selected profession lost its original complete roster group: " + route.Filter);
        }
        foreach (var invalid in new string?[] { null, "", " ", "remg", "not-a-current-profession", "remi,remj", "all" })
        {
            var refused = false;
            try { _ = RetainedSkillAcceptanceRosterCatalog.Resolve(routes, invalid); }
            catch (InvalidDataException) { refused = true; }
            Require(refused, "Missing, unknown or multiple-profession input was admitted: " + invalid);
        }
        Require(RetainedSkillAcceptanceRosterCatalog.Resolve(routes, "remi").CanonicalName == "拳刃"
            && RetainedSkillAcceptanceRosterCatalog.Resolve(routes, "holy").CanonicalName == "圣剑"
            && RetainedSkillAcceptanceRosterCatalog.Resolve(routes, "dual").CanonicalName == "双刀",
            "Existing filters changed their canonical roster identities.");
        Console.WriteLine("RETAINED21 ROUTING:21 current professions, original4/6/11 complete groups, both selectors and strict single-selection refusals; no journal or PG access.");
    }

    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
