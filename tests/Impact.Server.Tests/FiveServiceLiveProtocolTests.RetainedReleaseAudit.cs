using System.Text.Json;

internal static partial class FiveServiceLiveProtocolTests
{
    // Observe a retained identity through the existing owner/receipt gates.
    // This entry never connects a role or attempts to release/recover an owner.
    internal static async Task<int> RetainedReleaseAudit(long characterId, long expectedEpoch, string? profession = null)
    {
        if (characterId <= 0 || expectedEpoch <= 0)
            throw new ArgumentOutOfRangeException(nameof(characterId), "An explicit retained character and admitted epoch are required.");
        var started = DateTimeOffset.UtcNow;
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_RELEASE_AUDIT_EVIDENCE")
            ?? "work/logs/" + started.ToLocalTime().ToString("yyyyMMdd") + "/retained-release-audit-" + started.ToString("HHmmssfffffff"));
        Directory.CreateDirectory(evidence);
        var path = Path.Combine(evidence, $"release-audit-{characterId}-epoch-{expectedEpoch}.json");
        if (File.Exists(path)) throw new IOException("Retained-release evidence already exists; select a new evidence directory.");
        PersistentCombatRoster.OwnerObservation? before = null, after = null;
        DateTimeOffset? beforeAt = null, receiptAt = null, afterAt = null;
        bool? archiveConfirmed = null;
        object? identity = null;
        string? journal = null, gameHash = null, indexHash = null;
        var errors = new List<object>();
        try
        {
            var resources = Resources();
            gameHash = resources.GameSha256; indexHash = resources.PackageIndexSha256;
            var route = profession is null ? null : RetainedSkillAcceptanceRosterCatalog.Resolve(resources, profession);
            await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
                route?.Professions ?? GetRemainingProfessionSelections(resources),
                route?.JournalName ?? RemainingProfessionJournalName, readExistingOnly: true);
            journal = roster.Path;
            var member = roster.LoadExisting().Single(value => value.Character.Id == characterId);
            Require(route is null || member.Character.ClassId == route.ClassMask,
                "The exact retained character must match the explicitly requested current profession.");
            identity = new { member.Character.Id, member.Character.AccountId, member.Character.Name, member.Character.ClassId };
            try { before = roster.ReadOwner(member.Character); beforeAt = DateTimeOffset.UtcNow; }
            catch (Exception error) when (error is not OutOfMemoryException) { Error("owner-before", error); }
            try { archiveConfirmed = HasConfirmedArchiveRelease(roster.Target, member.Character); receiptAt = DateTimeOffset.UtcNow; }
            catch (Exception error) when (error is not OutOfMemoryException) { Error("archive-current-epoch-confirmed", error); }
            try { after = roster.ReadOwner(member.Character); afterAt = DateTimeOffset.UtcNow; }
            catch (Exception error) when (error is not OutOfMemoryException) { Error("owner-after", error); }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Error("retained-identity-or-disposal", error); }

        bool? ownerAbsent = before is null || after is null ? null : !before.OwnerPresent && !after.OwnerPresent;
        bool? epochMatch = before is null || after is null ? null : before.OwnerEpoch == expectedEpoch && after.OwnerEpoch == expectedEpoch;
        bool? ownerEpochStable = before is null || after is null ? null : before.OwnerEpoch == after.OwnerEpoch;
        bool? assetVersionStable = before is null || after is null ? null : before.AssetVersion == after.AssetVersion;
        var passed = errors.Count == 0 && ownerAbsent == true && epochMatch == true && archiveConfirmed == true
            && ownerEpochStable == true && assetVersionStable == true;
        var result = new
        {
            Schema = 1, StartedUtc = started, CompletedUtc = DateTimeOffset.UtcNow,
            CharacterId = characterId, ExpectedOwnerEpoch = expectedEpoch, Identity = identity, JournalPath = journal,
            Before = before, BeforeObservedUtc = beforeAt, After = after, AfterObservedUtc = afterAt,
            OwnerAbsent = ownerAbsent, EpochMatch = epochMatch, ArchiveConfirmed = archiveConfirmed,
            ArchiveConfirmedObservedUtc = receiptAt, OwnerEpochStable = ownerEpochStable, AssetVersionStable = assetVersionStable,
            Passed = passed, Status = passed ? "exact-epoch-owner-absent-and-archive-confirmed" : "unresolved-or-observation-failed",
            ReadOnly = true, Persistent = true, Retained = true, NativeSessionOpened = false,
            GameSha256 = gameHash, PackageIndexSha256 = indexHash, Errors = errors,
            RequestedProfession = profession,
            Boundary = "Existing exact retained identity only. An explicit profession selects its current21 original4/6/11 roster; omitted profession preserves the original remaining-profession route. Two owner observations surround the original "
                + "HasConfirmedArchiveRelease current-epoch/owner-absent/actual Confirmed receipt fence. No new SQL, owner mutation, "
                + "release request, native input, GM, preparation, fixture, cleanup or deletion. An absent owner alone is insufficient. "
                + "This audit does not prove Map action, route retirement, fleet readiness or recovery of the original failed skill."
        };
        await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            await JsonSerializer.SerializeAsync(output, result, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine($"RETAINED RELEASE AUDIT character={characterId}; epoch={expectedEpoch}; passed={passed}; evidence={path}");
        return passed ? 0 : 1;

        void Error(string phase, Exception error) => errors.Add(new { Phase = phase, Utc = DateTimeOffset.UtcNow, Error = error.ToString() });
    }
}
