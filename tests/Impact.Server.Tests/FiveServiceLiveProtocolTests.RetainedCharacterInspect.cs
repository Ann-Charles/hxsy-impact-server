using System.Text.Json;

internal static partial class FiveServiceLiveProtocolTests
{
    // Current persisted facts through the original read-only snapshot helper.
    // This never creates progress, authenticates a native session or takes a lease.
    internal static async Task<int> RetainedCharacterInspect(string profession)
    {
        var started = DateTimeOffset.UtcNow;
        var folder = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_CHARACTER_INSPECT_EVIDENCE")
            ?? "work/logs/" + started.ToLocalTime().ToString("yyyyMMdd") + "/retained-character-inspect-" + started.ToString("HHmmssfffffff"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "inspect.json");
        if (File.Exists(path)) throw new IOException("Preserve the original retained inspection; use a new evidence directory.");
        object? identity = null;
        object? snapshot = null;
        PersistentCombatRoster.OwnerObservation? before = null, after = null;
        bool? confirmed = null;
        string? journal = null, game = null, index = null, error = null;
        try
        {
            var resources = Resources();
            game = resources.GameSha256; index = resources.PackageIndexSha256;
            var route = RetainedSkillAcceptanceRosterCatalog.Resolve(resources, profession);
            await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
                route.Professions, route.JournalName, readExistingOnly: true);
            journal = roster.Path;
            var member = roster.LoadExisting().Single(value => value.Character.ClassId == route.ClassMask);
            identity = new { member.Character.Id, member.Character.AccountId, member.Character.ClassId, member.Character.Name };
            before = roster.ReadOwner(member.Character);
            Require(!before.OwnerPresent && before.OwnerEpoch > 0 && before.LeaseUntilUtcMs == 0,
                "Retained inspection requires the actual existing offline identity and its released epoch.");
            var actual = ReadExpertXpSnapshot(roster.Target, member.Character);
            Require(actual.Profile.ClassMask == route.ClassMask,
                "Actual retained profile differs from the selected current profession.");
            snapshot = actual;
            confirmed = HasConfirmedArchiveRelease(roster.Target, member.Character);
            after = roster.ReadOwner(member.Character);
            Require(confirmed == true && after == before && !after.OwnerPresent && after.LeaseUntilUtcMs == 0,
                "Read-only snapshot needs stable exact owner/asset version and actual current-epoch Archive Confirmed.");
        }
        catch (Exception failure) when (failure is not OutOfMemoryException) { error = failure.ToString(); }
        var passed = error is null && confirmed == true && before is not null && after == before;
        await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            await JsonSerializer.SerializeAsync(file, new
            {
                SchemaVersion = 1, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
                RequestedProfession = profession, Identity = identity, JournalPath = journal,
                Before = before, Snapshot = snapshot, ArchiveConfirmed = confirmed, After = after,
                Passed = passed, ReadOnly = true, Retained = true, NativeSessionOpened = false,
                GameSha256 = game, PackageIndexSha256 = index, Error = error,
                Boundary = "Current saved profile, full inventory and currencies through the original ReadExpertXpSnapshot read-only transaction; no GetOrCreate, preparation, fixture, new SQL, owner mutation or native connection. Stable owner observations and real current-epoch Confirmed are required. This is not native registration, combat, later progress or skill acceptance."
            }, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine($"RETAINED CHARACTER INSPECT profession={profession}; passed={passed}; evidence={path}");
        return passed ? 0 : 1;
    }
}
