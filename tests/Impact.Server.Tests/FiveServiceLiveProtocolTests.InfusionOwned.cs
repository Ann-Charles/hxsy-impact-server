using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit detached replay over retained facts. It never constructs a native
    // Role, reserves an owner, prepares a test identity or persists a selection.
    internal static async Task WeaponInfusionOwnedProposal()
    {
        var accountId = RequiredIdentity("HXSY_INFUSION_EXPECT_ACCOUNT");
        var characterId = RequiredIdentity("HXSY_INFUSION_EXPECT_CHARACTER");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")
            ?? throw new InvalidOperationException("HXSY_EXISTING_QUEST_EVIDENCE must name the replay evidence directory."));
        Directory.CreateDirectory(evidence);
        Character character;
        CharacterInitialProfile profile;
        CharacterQuestAssetState quests;
        IReadOnlyList<EidolonState> owned;
        var resources = Resources();
        var openMission = new ClientWeaponInfusionCatalog(resources).OpenMissionId;
        // Release all business connections/pools before any planner or transfer
        // replay. The journey's final Map/route Closed evidence is external;
        // this read additionally checks the real Archive Confirmed release.
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            var target = settings.Business;
            Require(target.IsPostgres && !target.IsArchive, "This explicit read-only replay requires the selected development PG target.");
            character = new CharacterStore(target).List(accountId).Single(c => c.Id == characterId);
            Require(HasConfirmedArchiveRelease(target, character), "Retained character has no Confirmed Archive release; no takeover attempted.");
            using (var db = BusinessDatabase.Open(target, readOnly: true))
            using (var tx = db.BeginTransaction(deferred: true, readOnly: true))
            {
                profile = new CharacterAssetReadContext(db, tx, accountId, characterId).Profile;
                quests = CharacterQuestAssetStore.Load(db, tx, accountId, characterId);
                tx.Commit();
            }
            var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
            var partners = new ClientEidolonCatalog(resources);
            owned = new EidolonStore(target, new InventoryStore(target, items.GetItem), partners.GetEidolon,
                partners.GetKey, partners.GetWash).Get(accountId, characterId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Owned;
            Require(HasConfirmedArchiveRelease(target, character), "A new owner appeared while reading retained facts; the detached replay was not started.");
        }
        var baseline = new
        {
            AccountId = accountId, CharacterId = characterId, character.Name, CapturedUtc = DateTimeOffset.UtcNow,
            profile.ClassMask, profile.Level, profile.WeaponExpert,
            ActualOwned = owned.Select(p => new { p.PartnerClientId, p.Level, p.Star }).ToArray(),
            RewardQuest = quests.Progress.GetValueOrDefault(3247u), OpenMission = openMission,
            OpenQuest = quests.Progress.GetValueOrDefault(openMission),
            Boundary = "Actual released retained identity; business reads disposed before detached planners. The native unlock/request and client visuals are separate."
        };
        var options = new JsonSerializerOptions { WriteIndented = true };
        await File.WriteAllTextAsync(Path.Combine(evidence, "actual-owned-baseline.json"), JsonSerializer.Serialize(baseline, options));
        try
        {
            Require(quests.Progress.GetValueOrDefault(3247u)?.Status == QuestStatus.Completed,
                "The retained role has not actually completed the normal Eidolon reward quest.");
            Require(owned.Count > 0, "The retained account has no actual owned Eidolon; ownership was not fabricated.");
            var result = WeaponInfusionTests.VerifyCanonicalEffects(resources, profile, owned);
            await File.WriteAllTextAsync(Path.Combine(evidence, "infusion-owned-proposal.json"), JsonSerializer.Serialize(new
            { Baseline = baseline, Result = result }, options));
            Console.WriteLine("PASS actual-owned detached infusion source/transfer/forgery replay; no native login, PG write or C58517 acceptance claim. Evidence=" + evidence);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            await File.WriteAllTextAsync(Path.Combine(evidence, "infusion-owned-failure.json"), JsonSerializer.Serialize(new
            { Baseline = baseline, Error = error.ToString() }, options));
            throw;
        }
    }

    private static long RequiredIdentity(string variable)
        => long.TryParse(Environment.GetEnvironmentVariable(variable), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id : throw new InvalidOperationException(variable + " must explicitly identify a retained persistent identity.");
}
