using System.Text.Json;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // Additional retained accounts, never replacement/cleanup of the original21.
    // Preparation is explicit development provisioning, not native acceptance.
    internal static async Task PrepareRetainedSkillTierRoster(string selector, string journal, ushort minimumExpertLevel)
    {
        Require(Environment.GetEnvironmentVariable("HXSY_RETAINED_ACCEPTANCE_JOURNAL") is null,
            "Preparation names its journal explicitly; do not mix an ambient native override.");
        var resources = Resources();
        var route = RetainedSkillAcceptanceRosterCatalog.Supplemental(
            RetainedSkillAcceptanceRosterCatalog.Resolve(resources, selector), journal);
        Require(minimumExpertLevel is >= 1 and <= 60, "Explicit expert minimum must be1..60.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_TIER_PREPARATION_EVIDENCE")
            ?? throw new InvalidDataException("Specify a fresh retained tier preparation evidence directory."));
        Require(!Directory.Exists(evidence), "Preserve prior preparation evidence.");
        Directory.CreateDirectory(evidence);
        var skills = new ClientSkillCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            route.Professions, route.JournalName);
        try
        {
            var members = await roster.PrepareAsync(resources, items, skills, new(resources),
                new(resources, items.GetItem, new(resources)), character => WaitReleased(roster.Target, character),
                prepareBothBranches: true, minimumExpertLevel: minimumExpertLevel);
            Require(members.Count == 1, "One explicit supplemental profession per journal.");
            var member = members.Single();
            var snapshot = ReadExpertXpSnapshot(roster.Target, member.Character);
            await Write("prepared.json", new { Prepared = true, Persistent = true, Retained = true,
                NativeSessionOpened = false, CombatTested = false, MinimumExpertLevel = minimumExpertLevel,
                JournalPath = roster.Path, route.CanonicalName, route.ClassMask,
                Identity = new { member.Character.Id, member.Character.AccountId, member.Character.ClassId, member.Character.Name },
                Snapshot = snapshot, Owner = roster.ReadOwner(member.Character), Preparation = roster.Preparation,
                resources.GameSha256, resources.PackageIndexSha256,
                Boundary = "Real additional retained identity; common account/character/progression/grant/equipment/offline owner fences. No fixture, deletion, downgrade, forced learned skill, native input or acceptance claim." });
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await Write("failure.json", new { Error = error.ToString(), JournalPath = roster.Path,
                Preparation = roster.Preparation, Retained = true });
            throw;
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }
}
