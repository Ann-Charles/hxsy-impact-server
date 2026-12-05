using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Impact.Service.Contracts;
using Impact.Service.Hosting;

internal static partial class FiveServiceLiveProtocolTests
{
    // Match the public manager's enum convention. Embedded original process
    // state may use numeric enums while the crash record uses enum strings.
    private static readonly JsonSerializerOptions retainedRecoveryJson = new()
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: true) }
    };
    private sealed record RetainedRecoveryProcess(string Role, string StateFile, string OriginalStateHash, ServiceProcessState State);
    private sealed record RetainedRecoveryIntent(string Kind, Guid OperationId, DateTimeOffset RequestedUtc,
        bool SkipsDrain, RetainedRecoveryIntentTarget[] Targets);
    private sealed record RetainedRecoveryIntentTarget(string Role, string StateFile, string? OriginalStateHash, JsonElement? OriginalState);
    private sealed record RetainedRecoveryCrash(ServiceInstanceIdentity Target, string OriginalStateHash,
        DateTimeOffset RetiredUtc, ServiceProcessState OriginalState, string Kind);
    private sealed record RetainedRecoveryInput(long Character, long RouteGeneration, ushort Message, long InputPrefix);
    private sealed record RetainedRecoveryPlan(int Schema, long CharacterId, long AccountId, string CharacterName, uint ClassMask,
        string JournalPath, long ExpectedOldEpoch, RecoveryOwner OwnerCheckpoint, string StopIntentPath, string StopIntentSha256,
        Guid StopOperation, DateTimeOffset StopRequestedUtc, RetainedRecoveryProcess[] Processes,
        string OriginalFailurePath, string OriginalFailureSha256, RetainedRecoveryInput OriginalInput, DateTimeOffset PreparedUtc);

    // Run only after the real public dev-stop completed, before deploying/up.
    // Reuses the retained roster and the existing recovery owner observer.
    internal static async Task PrepareRetainedExpiredOwnerRecovery(long characterId, long expectedEpoch,
        string stopIntentPath, string originalFailurePath)
    {
        var planPath = RetainedRecoveryPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_RECOVERY_PLAN")
            ?? throw new InvalidDataException("HXSY_RETAINED_RECOVERY_PLAN must name a new private work file."), false);
        if (File.Exists(planPath)) throw new IOException("Recovery plan exists; preserve it and select a new path.");
        stopIntentPath = RetainedRecoveryPath(stopIntentPath, true);
        originalFailurePath = RetainedRecoveryPath(originalFailurePath, true);
        var intent = JsonSerializer.Deserialize<RetainedRecoveryIntent>(File.ReadAllText(stopIntentPath), retainedRecoveryJson)
            ?? throw new InvalidDataException("The public development-stop intent is empty.");
        Require(characterId > 0 && expectedEpoch > 0 && intent.Kind == "development-direct-stop-intent"
            && intent.OperationId != Guid.Empty && intent.SkipsDrain && intent.RequestedUtc <= DateTimeOffset.UtcNow,
            "An actual completed public development-stop intent and explicit old owner are required.");
        var processes = new[] { (Role: "Game", Kind: ServiceKind.Game), (Role: "Map", Kind: ServiceKind.Map) }.Select(role =>
        {
            var source = intent.Targets.Single(target => target.Role == role.Role);
            var state = source.OriginalState?.Deserialize<ServiceProcessState>(retainedRecoveryJson)
                ?? throw new InvalidDataException("The stop intent lacks an actual original " + role.Role + " state.");
            Require(state.Identity.Kind == role.Kind && source.OriginalStateHash is { Length: 64 }, "Original service identity/hash is incomplete.");
            return new RetainedRecoveryProcess(role.Role, RetainedRecoveryPath(source.StateFile, true), source.OriginalStateHash!, state);
        }).ToArray();
        VerifyRetainedRecoveryProcesses(processes, intent.RequestedUtc, requireStoppedLease: true);
        var failures = Regex.Matches(File.ReadAllText(originalFailurePath),
            @"Map native input failed: character=(\d+); routeGeneration=(\d+); message=(\d+); inputPrefix=(\d+);")
            .Select(match => new RetainedRecoveryInput(long.Parse(match.Groups[1].Value), long.Parse(match.Groups[2].Value),
                ushort.Parse(match.Groups[3].Value), long.Parse(match.Groups[4].Value)))
            .Where(input => input.Character == characterId).ToArray();
        Require(failures.Length == 1 && failures[0].RouteGeneration > 0 && failures[0].InputPrefix > 0,
            "Select the original Map failure file with one exact retained-character route/prefix; do not invent a failed root.");
        var resources = Resources();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            GetRemainingProfessionSelections(resources), RemainingProfessionJournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.Id == characterId);
        var owner = ReadRecoveryOwner(roster.Target, member.Character);
        var game = processes.Single(process => process.Role == "Game");
        Require(owner.Epoch == expectedEpoch && owner.GameInstanceId == game.State.Identity.InstanceId && owner.Token is not null,
            "The retained owner differs from this exact retired Game/epoch; no alternative owner selected.");
        VerifyRetainedRecoveryProcesses(processes, intent.RequestedUtc, requireStoppedLease: true);
        var plan = new RetainedRecoveryPlan(1, characterId, member.Character.AccountId, member.Character.Name,
            checked((uint)member.Character.ClassId), roster.Path, expectedEpoch, owner, stopIntentPath, RecoveryHash(stopIntentPath),
            intent.OperationId, intent.RequestedUtc, processes, originalFailurePath, RecoveryHash(originalFailurePath), failures[0], DateTimeOffset.UtcNow);
        Directory.CreateDirectory(Path.GetDirectoryName(planPath)!);
        await using (var output = new FileStream(planPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(output, plan, retainedRecoveryJson);
        Console.WriteLine($"Retained recovery prepared: character={characterId}; oldEpoch={expectedEpoch}; "
            + $"oldRoute={failures[0].RouteGeneration}; oldInputPrefix={failures[0].InputPrefix}; plan={planPath}; no login or PG mutation.");
    }

    // A deliberate recovery admission, separate from normal profession batches.
    // The old unknown action is never recategorized as Abort/Complete/Confirmed.
    internal static async Task RetainedExpiredOwnerRecovery(long characterId, long expectedEpoch)
    {
        var planPath = RetainedRecoveryPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_RECOVERY_PLAN")
            ?? throw new InvalidDataException("The actual private recovery plan is required."), true);
        var plan = JsonSerializer.Deserialize<RetainedRecoveryPlan>(File.ReadAllText(planPath), retainedRecoveryJson)
            ?? throw new InvalidDataException("The retained recovery plan is empty.");
        Require(plan.Schema == 1 && characterId > 0 && expectedEpoch > 0 && plan.CharacterId == characterId
            && plan.ExpectedOldEpoch == expectedEpoch && plan.OwnerCheckpoint.Epoch == expectedEpoch,
            "Recovery arguments differ from the prepared exact old owner.");
        Require(RecoveryHash(RetainedRecoveryPath(plan.StopIntentPath, true)) == plan.StopIntentSha256
            && RecoveryHash(RetainedRecoveryPath(plan.OriginalFailurePath, true)) == plan.OriginalFailureSha256,
            "Original stop/failure evidence changed; do not recover against another source.");
        VerifyRetainedRecoveryProcesses(plan.Processes, plan.StopRequestedUtc, requireStoppedLease: false);
        var resources = Resources();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1,
            GetRemainingProfessionSelections(resources), RemainingProfessionJournalName, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.Id == characterId);
        Require(roster.Path == plan.JournalPath && member.Character.AccountId == plan.AccountId
            && member.Character.Name == plan.CharacterName && member.Character.ClassId == plan.ClassMask,
            "Recovery requires the same original retained identity and journal.");
        var before = ReadRecoveryOwner(roster.Target, member.Character);
        Require(before == plan.OwnerCheckpoint && before.Token is not null
            && before.GameInstanceId == plan.Processes.Single(process => process.Role == "Game").State.Identity.InstanceId
            && before.LeaseUntilUtcMs <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            "The exact old owner/checkpoint changed or its real lease has not naturally expired; no admission attempted.");
        var evidence = RetainedRecoveryPath(Environment.GetEnvironmentVariable("HXSY_RETAINED_RECOVERY_EVIDENCE")
            ?? "work/logs/20261019/retained-expired-owner-recovery-" + DateTimeOffset.UtcNow.ToString("HHmmssfffffff"), false);
        Directory.CreateDirectory(evidence);
        if (Directory.EnumerateFiles(evidence).Any()) throw new IOException("Recovery evidence directory must be fresh.");
        var frames = new ConcurrentQueue<object>();
        var role = new Role(member.Character, member.Account, member.Password);
        NativePacketObservation? tap = null;
        RecoveryOwner? claimed = null, after = null;
        Exception? primary = null, cleanup = null;
        var confirmed = false;
        role.onZoneOpened = wire =>
        {
            wire.JourneySent = packet => frames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Direction = "C->S", Message = Id(packet),
                Hex = Id(packet) == 56142 ? "<consumed authentication ticket redacted>" : Convert.ToHexString(packet) });
            tap = wire.Observe(packet => { frames.Enqueue(new { Utc = DateTimeOffset.UtcNow, Direction = "S->C", Message = Id(packet),
                Hex = Convert.ToHexString(packet) }); return false; }, 1);
        };
        await Write("before.json", new { PlanPath = planPath, Owner = RecoveryPublicOwner(before), plan.OriginalInput,
            OldRoot = "crash-lost/unknown; no Abort, Complete or old-epoch Confirmed inferred", GameplayInputs = 0 });
        try
        {
            await RequireRecoveryReady();
            VerifyRetainedRecoveryProcesses(plan.Processes, plan.StopRequestedUtc, requireStoppedLease: false);
            Require(ReadRecoveryOwner(roster.Target, member.Character) == before, "Old owner changed before native recovery admission.");
            await role.Connect(initializeGm: false, admissionOnly: true);
            claimed = ReadRecoveryOwner(roster.Target, member.Character);
            Require(claimed.Epoch == checked(expectedEpoch + 1) && claimed.GameInstanceId != before.GameInstanceId
                && claimed.Token is not null && claimed.Token != before.Token
                && claimed.LeaseUntilUtcMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                "The original retained character did not acquire its exact next real Archive epoch.");
            await Write("claimed.json", RecoveryPublicOwner(claimed));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Error = error.ToString() }); throw; }
        finally
        {
            try { await role.Close(); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            tap?.Dispose();
            try
            {
                await WaitReleased(roster.Target, member.Character);
                after = ReadRecoveryOwner(roster.Target, member.Character);
                confirmed = claimed is not null && after.Epoch == claimed.Epoch && after.Epoch == checked(expectedEpoch + 1)
                    && after.GameInstanceId == claimed.GameInstanceId && after.Token is null
                    && HasConfirmedArchiveRelease(roster.Target, member.Character);
                Require(confirmed, "The real newly acquired epoch has no matching absent owner and actual Confirmed release.");
            }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            await Write("frames.json", frames.ToArray());
            if (cleanup is not null) await Write("cleanup-failure.json", new { Error = cleanup.ToString() });
            await Write("complete.json", new { Completed = primary is null && cleanup is null && confirmed,
                CharacterId = characterId, OldEpoch = expectedEpoch, NewEpoch = claimed?.Epoch,
                NewEpochConfirmedRelease = confirmed, Before = RecoveryPublicOwner(before),
                Claimed = claimed is null ? null : RecoveryPublicOwner(claimed), After = after is null ? null : RecoveryPublicOwner(after),
                plan.OriginalInput, Persistent = true, Retained = true, GameplayInputs = 0,
                Boundary = "Explicit native admission-only expired-owner recovery after exact Game/Map crash retirement and natural lease expiry. "
                    + "Only the new epoch can receive the real Confirmed release. Original old owner/route/input/root failure remains crash-lost/unknown; "
                    + "no old Confirmed, aborted/committed skill, restored memory HP, gameplay success or deletion is inferred." });
            if (primary is null && cleanup is not null) throw cleanup;
        }
        Console.WriteLine($"Retained expired-owner recovery Confirmed: character={characterId}; epoch={expectedEpoch}->{claimed!.Epoch}; evidence={evidence}.");
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name), JsonSerializer.Serialize(value, retainedRecoveryJson));
        async Task RequireRecoveryReady()
        {
            // Same read-only Gateway health gate used by the native batches;
            // its former Ready function is local to a different entry point.
            using var response = await http.GetAsync("/health");
            var body = await response.Content.ReadAsStringAsync();
            await Write("fleet-ready.json", new { Utc = DateTimeOffset.UtcNow, HttpStatus = (int)response.StatusCode, Body = body });
            using var document = JsonDocument.Parse(body);
            Require(response.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
                "Retained recovery stopped because the selected fleet is not Ready.");
        }
    }

    private static object RecoveryPublicOwner(RecoveryOwner owner) => new
    { owner.Epoch, OwnerPresent = owner.Token is not null, owner.GameInstanceId, owner.LeaseUntilUtcMs,
        owner.AssetVersion, owner.SavedSequence, owner.ConfirmedSequence };

    private static string RetainedRecoveryPath(string value, bool existing)
    {
        var path = Path.GetFullPath(value);
        Require(path.StartsWith(Path.GetFullPath("work") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && (!existing || File.Exists(path)), "Recovery evidence must remain under the existing workspace work directory.");
        return path;
    }
    private static string RecoveryHash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static void VerifyRetainedRecoveryProcesses(RetainedRecoveryProcess[] processes, DateTimeOffset requestedUtc, bool requireStoppedLease)
    {
        Require(processes.Length == 2 && processes.Select(process => process.Role).Order().SequenceEqual(new[] { "Game", "Map" }),
            "Both exact old Game and Map process identities are required.");
        foreach (var process in processes)
        {
            var state = process.State;
            var role = process.Role == "Game" ? ServiceKind.Game : ServiceKind.Map;
            var root = Path.GetFullPath(Path.Combine("work", "runtime", "services", ".leases", process.Role.ToLowerInvariant()));
            var expectedState = Path.Combine(root, state.Identity.DeploymentId.ToString("N") + ".state.json");
            Require(state.Identity.Kind == role && state.ProcessId > 0 && state.ProcessStartUtcTicks > 0
                && Path.GetFullPath(process.StateFile).Equals(expectedState, StringComparison.OrdinalIgnoreCase),
                "Original process role/path/start identity is incomplete.");
            var crashPath = RetainedRecoveryPath(process.StateFile + ".crash-" + state.Identity.InstanceId.ToString("N") + ".json", true);
            var crash = JsonSerializer.Deserialize<RetainedRecoveryCrash>(File.ReadAllText(crashPath), retainedRecoveryJson)
                ?? throw new InvalidDataException("Actual crash-retirement evidence is empty.");
            Require(crash.Kind == "crash-retired" && crash.Target == state.Identity && crash.OriginalState == state
                && crash.OriginalStateHash == process.OriginalStateHash && crash.RetiredUtc >= requestedUtc
                && crash.RetiredUtc <= DateTimeOffset.UtcNow, "Crash retirement differs from the original development-stop process.");
            Process? live = null;
            try { live = Process.GetProcessById(state.ProcessId); }
            catch (ArgumentException) { }
            try
            {
                Require(live is null || live.HasExited || live.StartTime.ToUniversalTime().Ticks != state.ProcessStartUtcTicks,
                    "The exact old service process is still alive; no owner takeover permitted.");
            }
            finally { live?.Dispose(); }
            if (requireStoppedLease)
            {
                Require(RecoveryHash(process.StateFile) == process.OriginalStateHash, "The stopped runtime identity changed before preparation.");
                var lockPath = process.StateFile[..^".state.json".Length] + ".lock";
                using var stoppedLease = new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
        }
    }
}
