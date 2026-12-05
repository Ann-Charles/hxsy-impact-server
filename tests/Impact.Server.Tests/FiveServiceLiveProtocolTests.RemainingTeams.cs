using System.Globalization;
using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // Ordered canonical selections partition the eleven retained professions
    // into4/4/3. IDs and masks continue to come from the current catalog.
    private static BossTeamDefinition[] GetRemainingBossTeams(ClientResourceCatalog resources)
    {
        var skills = new ClientSkillCatalog(resources);
        var selected = GetRemainingProfessionSelections(resources);
        string[] names = ["C", "D", "E"];
        var groups = selected.Chunk(4).Select((members, index) => new BossTeamDefinition(names[index],
            members.Select(member => skills.Classes.Single(current => current.ClassMask == member.Mask).Name).ToArray(),
            members.Length)).ToArray();
        Require(groups.Length == 3 && groups.Select(group => group.ExpectedMemberCount).SequenceEqual([4, 4, 3])
            && groups.SelectMany(group => group.Professions).Distinct(StringComparer.Ordinal).Count() == selected.Length,
            "Remaining Boss teams must cover the eleven canonical professions exactly once in4/4/3 retained teams.");
        return groups;
    }

    internal static async Task RemainingBossTeams()
    {
        var resources = Resources();
        var selected = GetRemainingProfessionSelections(resources);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, selected,
            RemainingProfessionJournalName, readExistingOnly: true);
        var members = roster.LoadExisting().Select(member => new BossRosterMember(roster, member)).ToArray();
        await RunBossTeams(resources, members, GetRemainingBossTeams(resources),
            "work/logs/20261019/remaining-boss-teams-");
    }

    internal static async Task PrepareRemainingProfessionLoadouts()
    {
        var resources = Resources();
        var selected = GetRemainingProfessionSelections(resources);
        // Fix all eleven indices/pools before looking at a team or profession
        // filter. Loading a smaller roster would renumber later assignments.
        var plan = BuildRemainingProfessionLoadoutPlan(resources);
        Require(plan.Qualified, "Remaining pure Catalog loadout plan is incomplete; inspect the plan CLI before preparation.");
        var team = Environment.GetEnvironmentVariable("HXSY_REMAINING_LOADOUT_TEAM")?.Trim();
        var profession = Environment.GetEnvironmentVariable("HXSY_REMAINING_LOADOUT_PROFESSION")?.Trim();
        Require(string.IsNullOrEmpty(team) || plan.Assignments.Any(row => string.Equals(row.Selection.Team, team, StringComparison.OrdinalIgnoreCase)),
            "Unknown remaining loadout team; use current C/D/E.");
        Require(string.IsNullOrEmpty(profession) || plan.Assignments.Any(row => MatchesProfession(row.Selection)),
            "Unknown remaining loadout profession; use the current name, key or class mask.");
        var masks = plan.Assignments.Where(row => (string.IsNullOrEmpty(team)
                || string.Equals(row.Selection.Team, team, StringComparison.OrdinalIgnoreCase))
            && (string.IsNullOrEmpty(profession) || MatchesProfession(row.Selection)))
            .Select(row => row.Selection.ClassMask).ToHashSet();
        Require(masks.Count > 0, "The remaining loadout team/profession filters do not intersect.");
        var expectedPlan = Environment.GetEnvironmentVariable("HXSY_REMAINING_LOADOUT_PLAN_ID");
        Require(string.IsNullOrEmpty(team) && string.IsNullOrEmpty(profession) || !string.IsNullOrEmpty(expectedPlan),
            "Filtered loadout preparation requires the pure Catalog PlanId so later teams cannot silently select a changed pool.");
        Require(string.IsNullOrEmpty(expectedPlan) || string.Equals(expectedPlan, plan.PlanId, StringComparison.OrdinalIgnoreCase),
            "Current Catalog loadout plan differs from the expected PlanId; no roster was opened.");
        Require(File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "work", "runtime", RemainingProfessionJournalName + ".local.json")),
            "Remaining loadout preparation requires the existing complete identity journal; it cannot create accounts or characters.");
        var teams = plan.Assignments.ToDictionary(row => row.Selection.ClassMask, row => row.Selection.Team!);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, selected,
            RemainingProfessionJournalName);
        var members = roster.LoadExisting().Select(member => new BossRosterMember(roster, member)).ToArray();
        await PrepareProfessionLoadouts(resources, members, "HXSY_REMAINING_LOADOUT_EVIDENCE",
            "work/logs/20261019/remaining-profession-loadouts-", teams, plan, masks);

        bool MatchesProfession(ProfessionLoadoutSelection row) => profession == row.Profession || profession == row.Key
            || profession == row.ClassMask.ToString(CultureInfo.InvariantCulture);
    }

    private static ProfessionLoadoutPlan BuildRemainingProfessionLoadoutPlan(ClientResourceCatalog resources)
    {
        var skills = new ClientSkillCatalog(resources);
        var selected = GetRemainingProfessionSelections(resources);
        var teams = GetRemainingBossTeams(resources).SelectMany(group => group.Professions.Select(name =>
            (Mask: skills.Classes.Single(current => current.Name == name).ClassMask, group.Team)))
            .ToDictionary(member => member.Mask, member => member.Team);
        return BuildProfessionLoadoutPlan(resources, selected.Select((selection, index) =>
            new ProfessionLoadoutSelection(index, selection.Mask, skills.Classes.Single(current => current.ClassMask == selection.Mask).Name,
                selection.Key, teams[selection.Mask])).ToArray());
    }

    internal static async Task PlanRemainingProfessionLoadouts()
    {
        // Deliberately never calls the preparation wrapper or constructs a
        // PersistentCombatRoster. This command reads canonical resources only.
        var resources = Resources();
        var destination = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_REMAINING_LOADOUT_PLAN_EVIDENCE")
            ?? "work/exports/20261019/remaining-profession-loadout-plan-" + DateTimeOffset.UtcNow.ToString("HHmmssfffffff") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        ProfessionLoadoutPlan plan;
        try { plan = BuildRemainingProfessionLoadoutPlan(resources); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await File.WriteAllTextAsync(destination, JsonSerializer.Serialize(new { Qualified = false,
                Stage = "canonical-plan-source-unavailable", Error = error.ToString(),
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Pure Catalog source failure; no roster, identities or business IO were opened." },
                new JsonSerializerOptions { WriteIndented = true }));
            throw;
        }
        await File.WriteAllTextAsync(destination, JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("REMAINING LOADOUT pure Catalog plan: qualified=" + plan.Qualified + "; plan=" + plan.PlanId
            + "; sets=" + plan.SetPool.Count + "; partners=" + plan.EidolonPool.Count + "; rejections=" + plan.Rejections.Count + "; " + destination);
        Require(plan.Qualified, "Remaining Catalog plan was written with complete pools and rejection diagnostics; preparation is not qualified.");
    }
}
