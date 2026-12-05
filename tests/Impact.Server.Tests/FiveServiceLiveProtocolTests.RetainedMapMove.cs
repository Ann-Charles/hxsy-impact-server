using System.Security.Cryptography;
using System.Text.Json;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Archive;
using Impact.Service.Contracts;
using Impact.Service.Hosting;
using Impact.Service.Transport;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RetainedMapMoveBefore(long AccountId, long CharacterId, int ClassMask,
        PersistentCombatRoster.OwnerObservation Owner, ExpertXpSnapshot Snapshot, CharacterLocation? Location);

    // Explicit offline operator input through authenticated Game management.
    // The only direct database calls below are the original read-only observers.
    internal static async Task RetainedCharacterMapMove(string profession, ushort mapId, string evidence)
    {
        var workspace = Directory.GetCurrentDirectory();
        var folder = Path.GetFullPath(evidence);
        Require(folder.StartsWith(Path.GetFullPath(Path.Combine(workspace, "work")) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase), "Retained map move evidence must stay under work/.");
        Directory.CreateDirectory(folder);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        var route = RetainedSkillAcceptanceRosterCatalog.Resolve(Resources(), profession);
        await using var roster = new PersistentCombatRoster(workspace, 1, route.Professions, route.JournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.ClassId == route.ClassMask);
        var character = member.Character;
        var selection = new GmOfflineMapMoveSelection(character.AccountId, character.Id, mapId);
        var requestPath = Path.Combine(folder, "request.json");
        var beforePath = Path.Combine(folder, "before.json");
        var attempt = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmssfffffff") + "-" + Guid.NewGuid().ToString("N");
        GmOfflineMapMoveApply request;
        RetainedMapMoveBefore before;
        if (File.Exists(requestPath))
        {
            request = JsonSerializer.Deserialize<GmOfflineMapMoveApply>(await File.ReadAllTextAsync(requestPath), json)
                ?? throw new InvalidDataException("Saved original move request is empty.");
            before = JsonSerializer.Deserialize<RetainedMapMoveBefore>(await File.ReadAllTextAsync(beforePath), json)
                ?? throw new InvalidDataException("Saved original before snapshot is empty.");
            Require(request.Selection == selection && request.RequestId != Guid.Empty,
                "Saved original map move differs; never replace its request.");
        }
        else
        {
            Require(!File.Exists(beforePath), "Preserve incomplete preparation and use a separate explicit evidence folder.");
            var owner = roster.ReadOwner(character);
            Require(!owner.OwnerPresent && owner.OwnerEpoch > 0 && owner.LeaseUntilUtcMs == 0
                && HasConfirmedArchiveRelease(roster.Target, character), "A real current-epoch Confirmed offline role is required.");
            before = new(character.AccountId, character.Id, character.ClassId, owner,
                ReadExpertXpSnapshot(roster.Target, character), new CharacterLocationStore(roster.Target).Get(character.AccountId, character.Id));
            Require(roster.ReadOwner(character) == owner, "Role changed during read-only preparation.");
            await SaveNew(beforePath, before);
            var previewResponse = await Call(new(Guid.NewGuid(), ServiceManagementOperation.OfflineMapMovePreview,
                ArchiveDomainJson.Encode(selection)));
            await SaveNew(Path.Combine(folder, "preview.json"), previewResponse);
            Require(previewResponse.StatusCode == 200, "Offline map preview was refused; no apply input sent.");
            var preview = ArchiveDomainJson.Decode<GmOfflineMapMovePreview>(previewResponse.Body);
            Require(preview.Selection == selection && preview.Blockers.Length == 0
                && preview.OwnerEpoch == owner.OwnerEpoch && preview.AssetVersion == owner.AssetVersion,
                "Preview does not close against actual offline state.");
            request = new(Guid.NewGuid(), selection, preview.PlanHash, "Retained profession skill acceptance at canonical training entry");
            await SaveNew(requestPath, request); // Original exact body/ID persisted before sending.
        }
        Require(before.AccountId == character.AccountId && before.CharacterId == character.Id && before.ClassMask == character.ClassId,
            "Saved before snapshot is another retained identity.");
        var response = await Call(new(request.RequestId, ServiceManagementOperation.OfflineMapMoveApply, ArchiveDomainJson.Encode(request)));
        await SaveNew(Path.Combine(folder, attempt + "-response.json"), response);
        Require(response.StatusCode == 200, "Map move result is not confirmed; retain and resolve only this original request.");
        var result = ArchiveDomainJson.Decode<GmOfflineMapMoveResult>(response.Body);
        var after = ReadExpertXpSnapshot(roster.Target, character);
        var afterOwner = roster.ReadOwner(character);
        var afterLocation = new CharacterLocationStore(roster.Target).Get(character.AccountId, character.Id);
        var confirmed = HasConfirmedArchiveRelease(roster.Target, character);
        var preserved = ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(new { before.Snapshot.Profile, before.Snapshot.Inventory, before.Snapshot.Currencies }))
            .AsSpan().SequenceEqual(ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(new { after.Profile, after.Inventory, after.Currencies })));
        var passed = result.RequestId == request.RequestId && result.Plan.Selection == selection
            && result.Plan.PlanHash == request.PlanHash && result.Plan.Blockers.Length == 0
            && result.OwnerEpoch == before.Owner.OwnerEpoch && result.AssetVersion == before.Owner.AssetVersion + 1
            && DateTimeOffset.TryParse(result.CommittedUtc, out _) && afterLocation is not null && afterLocation == result.Location
            && afterLocation.MapClientId == mapId && afterLocation.InstanceId == 0
            && afterOwner.OwnerEpoch == before.Owner.OwnerEpoch && afterOwner.AssetVersion == result.AssetVersion
            && !afterOwner.OwnerPresent && afterOwner.LeaseUntilUtcMs == 0 && confirmed && preserved;
        await SaveNew(Path.Combine(folder, attempt + "-after.json"), new
        {
            Request = request, Result = result, Owner = afterOwner, Snapshot = after, Location = afterLocation,
            PriorReleaseStillConfirmed = confirmed, ProfileInventoryCurrenciesPreserved = preserved, Passed = passed,
            Retained = true, NativeSessionOpened = false,
            Boundary = "Actual authenticated Game to Archive offline management result; only location and asset version change. Existing release receipt is preserved, no new owner/release or native skill acceptance is claimed."
        });
        Require(passed, "Committed map move did not match real location/version or retained business snapshots; do not create another request.");
        Console.WriteLine($"RETAINED MAP MOVE profession={profession}; passed=true; map={mapId}; replayed={result.Replayed}; evidence={folder}");

        async Task SaveNew(string path, object value)
        {
            await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await JsonSerializer.SerializeAsync(stream, value, json);
        }
        async Task<ServiceManagementResult> Call(ServiceManagementRequest input)
        {
            var options = ServiceHostConfiguration.Load(Path.Combine(workspace, "work/runtime/services/game/host.local.json"), ServiceKind.Game);
            var state = JsonSerializer.Deserialize<ServiceProcessState>(await File.ReadAllTextAsync(options.StateFile), json)
                ?? throw new InvalidDataException("Current exact Game state is missing.");
            var key = options.LoadManagementKey();
            try
            {
                await using var client = new ServiceControlClient(new()
                {
                    Host = options.ManagementAddress, Port = options.ManagementPort,
                    ManagementPrincipalId = options.ManagementPrincipalId, AuthenticationKey = key,
                    ExpectedKind = ServiceKind.Game, ExpectedDeploymentId = options.DeploymentId,
                    ExpectedInstanceId = state.Identity.InstanceId, MaximumFrameBytes = options.MaximumControlFrameBytes,
                    RequestTimeoutMilliseconds = 20000
                });
                return await client.ManageAsync(input);
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        }
    }
}
