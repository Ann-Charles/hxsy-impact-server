using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task PrepareNewbieExpiredOwnerRecovery()
    {
        var options=new JsonSerializerOptions { PropertyNameCaseInsensitive=true,WriteIndented=true };
        var journal=Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_JOURNAL")
            ?? "work/runtime/newbie-quest-journey.local.json");
        using var held=new FileStream(journal+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var identity=JsonSerializer.Deserialize<NewbieJourneyIdentity>(File.ReadAllText(journal),options)
            ?? throw new InvalidDataException("Retained native identity journal missing.");
        var source=RecoveryEvidencePath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_RECOVERY_CRASH_EVIDENCE")
            ?? throw new InvalidDataException("Explicit crash-retired process evidence is required."));
        var evidence=JsonSerializer.Deserialize<NewbieRecoveryRetirement>(File.ReadAllText(source),options)
            ?? throw new InvalidDataException("Crash-retired process evidence is invalid.");
        Require(identity.AccountId>0 && identity.CharacterId>0 && evidence.AccountId==identity.AccountId
            && evidence.CharacterId==identity.CharacterId && evidence.GameInstanceId!=Guid.Empty,
            "Crash-retired evidence differs from the retained real identity.");
        RecoveryEvidencePath(evidence.OriginalFaultEvidence);
        VerifyRecoveryRetired(evidence);
        await using var settings=BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var character=new CharacterStore(settings.Business).List(identity.AccountId).Single(c => c.Id==identity.CharacterId);
        Require(character.Name==identity.CharacterName && character.ClassId==identity.ClassMask,
            "Retained role identity changed; no owner snapshot captured.");
        // Exactly one owner read, after both original processes are truly gone.
        // Prepare may precede natural lease expiry; execute still requires it.
        var owner=ReadRecoveryOwner(settings.Business,character);
        Require(owner.GameInstanceId==evidence.GameInstanceId && owner.Epoch>0 && owner.Token is not null,
            "PG owner does not belong to the explicitly retired old Game; no alternative owner selected.");
        VerifyRecoveryRetired(evidence);
        var complete=evidence with { OwnerEpoch=owner.Epoch,OwnerToken=owner.Token!,LeaseUntilUtcMs=owner.LeaseUntilUtcMs,
            OwnerCheckpoint=owner };
        var output=Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_RECOVERY_RETIREMENT")
            ?? throw new InvalidDataException("A new private retirement output path is required."));
        Require(output.StartsWith(Path.GetFullPath("work")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
            "Retirement output must stay in local work evidence.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        await using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            await JsonSerializer.SerializeAsync(file,complete,options);
        Console.WriteLine($"Prepared exact expired-owner recovery evidence: account={character.AccountId}; character={character.Id}; epoch={owner.Epoch}; leaseUntil={owner.LeaseUntilUtcMs}; no login/PG write; output={output}.");
    }
    // Explicit crash recovery of an existing real identity, never the normal
    // journey's admission path. The ordinary Confirmed guard remains intact.
    internal static async Task NewbieExpiredOwnerRecovery()
    {
        var options=new JsonSerializerOptions { PropertyNameCaseInsensitive=true,WriteIndented=true };
        var journal=Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_JOURNAL")
            ?? "work/runtime/newbie-quest-journey.local.json");
        using var held=new FileStream(journal+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var identity=JsonSerializer.Deserialize<NewbieJourneyIdentity>(File.ReadAllText(journal),options)
            ?? throw new InvalidDataException("Retained native identity journal missing.");
        var evidenceFile=RecoveryEvidencePath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_RECOVERY_RETIREMENT")
            ?? throw new InvalidDataException("Explicit old-fleet retirement evidence is required."));
        var evidence=JsonSerializer.Deserialize<NewbieRecoveryRetirement>(File.ReadAllText(evidenceFile),options)
            ?? throw new InvalidDataException("Old-fleet retirement evidence is invalid.");
        Require(identity.AccountId>0 && identity.CharacterId>0 && evidence.AccountId==identity.AccountId
            && evidence.CharacterId==identity.CharacterId && evidence.OwnerEpoch>0
            && evidence.GameInstanceId!=Guid.Empty && !string.IsNullOrWhiteSpace(evidence.OwnerToken),
            "Retirement evidence differs from the retained real native identity.");
        RecoveryEvidencePath(evidence.OriginalFaultEvidence);
        VerifyRecoveryRetired(evidence);
        await using var settings=BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory());
        var target=settings.Business;
        var character=new CharacterStore(target).List(identity.AccountId).Single(c => c.Id==identity.CharacterId);
        Require(character.Name==identity.CharacterName && character.ClassId==identity.ClassMask,
            "The retained role name/class changed; recovery stopped.");
        var before=ReadRecoveryOwner(target,character);
        Require(before.Epoch==evidence.OwnerEpoch && before.GameInstanceId==evidence.GameInstanceId
            && before.Token==evidence.OwnerToken && before.LeaseUntilUtcMs==evidence.LeaseUntilUtcMs
            && before.LeaseUntilUtcMs<=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            "The exact old owner is different or its lease has not naturally expired; no takeover attempted.");
        VerifyRecoveryRetired(evidence);
        var output=Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_NEWBIE_JOURNEY_EVIDENCE")
            ?? Path.Combine("work/logs/20261018/newbie-quest-recovery",DateTimeOffset.UtcNow.ToString("HHmmss")));
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output,"before.json"),JsonSerializer.Serialize(new
        { RetirementEvidence=evidenceFile,Owner=before,OldUnknownMapRoot="crash-retired; neither Abort nor Complete inferred" },options));
        var packets=new ConcurrentQueue<object>();
        var role=new Role(character,identity.Account,identity.Password);
        NativePacketObservation? tap=null;
        role.onZoneOpened=native =>
        {
            native.JourneySent=packet => packets.Enqueue(new { Utc=DateTimeOffset.UtcNow,Direction="C->S",Message=Id(packet),
                Hex=Id(packet)==56142?"<consumed authentication ticket redacted>":Convert.ToHexString(packet) });
            tap=native.Observe(packet => { packets.Enqueue(new { Utc=DateTimeOffset.UtcNow,Direction="S->C",
                Message=Id(packet),Hex=Convert.ToHexString(packet) }); return false; },1);
        };
        RecoveryOwner? claimed=null;
        try
        {
            await role.Connect(initializeGm:false,admissionOnly:true);
            claimed=ReadRecoveryOwner(target,character);
            Require(claimed.Epoch>before.Epoch && claimed.GameInstanceId!=before.GameInstanceId
                && claimed.Token is not null && claimed.Token!=before.Token
                && claimed.LeaseUntilUtcMs>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                "Native admission did not produce an actual new Archive owner epoch.");
            await File.WriteAllTextAsync(Path.Combine(output,"claimed.json"),JsonSerializer.Serialize(claimed,options));
        }
        finally
        {
            await role.Close(); tap?.Dispose();
            await File.WriteAllTextAsync(Path.Combine(output,"frames.json"),JsonSerializer.Serialize(packets,options));
        }
        await WaitReleased(target,character);
        var after=ReadRecoveryOwner(target,character);
        Require(claimed is not null && after.Epoch==claimed.Epoch && after.Token is null
            && HasConfirmedArchiveRelease(target,character),"The actual new epoch has no Confirmed native release.");
        await File.WriteAllTextAsync(Path.Combine(output,"after.json"),JsonSerializer.Serialize(new
        { Before=before,Claimed=claimed,After=after,ConfirmedRelease=true,
            OldUnknownMapRoot="crash-lost; original failure retained; not reclassified",GameplayInputs=0 },options));
        Console.WriteLine($"Native expired-owner recovery Confirmed: account={character.AccountId}; character={character.Id}; epoch={before.Epoch}->{after.Epoch}; no gameplay input; evidence={output}.");
    }
    private static void VerifyRecoveryRetired(NewbieRecoveryRetirement evidence)
    {
        Require(evidence.RetiredProcesses is { Length:2 }
            && evidence.RetiredProcesses.Select(p => p.Service).Order().SequenceEqual(new[] {"Game","Map"}),
            "Exact old Game and Map crash-retirement evidence is required.");
        foreach(var previous in evidence.RetiredProcesses)
        {
            Require(previous.ProcessId>0 && previous.InstanceId!=Guid.Empty
                && previous.ObservedExitedUtc!=default && previous.ObservedExitedUtc<=DateTimeOffset.UtcNow
                && (previous.Service!="Game" || previous.InstanceId==evidence.GameInstanceId),
                "Old service retirement identity/time is incomplete.");
            RecoveryEvidencePath(previous.EvidenceFile);
            Process? process=null;
            try { process=Process.GetProcessById(previous.ProcessId); }
            catch(ArgumentException) { }
            try { Require(process is null || process.HasExited,"The exact retired service PID is still live; no takeover attempted."); }
            finally { process?.Dispose(); }
        }
    }
    private static string RecoveryEvidencePath(string value)
    {
        var path=Path.GetFullPath(value); var root=Path.GetFullPath("work")+Path.DirectorySeparatorChar;
        Require(path.StartsWith(root,StringComparison.OrdinalIgnoreCase) && File.Exists(path),
            "Recovery requires an existing local work evidence file.");
        return path;
    }
    private static RecoveryOwner ReadRecoveryOwner(BusinessDatabaseTarget target,Character character)
    {
        using var db=BusinessDatabase.Open(target,readOnly:true); using var query=db.CreateCommand();
        query.CommandText="""
            SELECT s.owner_epoch,s.owner_token,s.owner_game_instance_id,s.owner_lease_until_utc_ms,
                s.asset_version,s.archive_saved_sequence,s.archive_confirmed_sequence
            FROM character_asset_state s JOIN characters c ON c.id=s.character_id
            WHERE c.id=@character AND c.account_id=@account;
            """;
        query.Parameters.AddWithValue("@character",character.Id); query.Parameters.AddWithValue("@account",character.AccountId);
        using var rows=query.ExecuteReader(); Require(rows.Read(),"The retained owner state is missing.");
        return new(rows.GetInt64(0),rows.IsDBNull(1)?null:rows.GetString(1),rows.IsDBNull(2)?Guid.Empty:rows.GetFieldValue<Guid>(2),
            rows.GetInt64(3),rows.GetInt64(4),rows.GetInt64(5),rows.GetInt64(6));
    }
    private sealed record RecoveryOwner(long Epoch,string? Token,Guid GameInstanceId,long LeaseUntilUtcMs,
        long AssetVersion,long SavedSequence,long ConfirmedSequence);
    private sealed record NewbieRecoveryRetiredProcess(string Service,int ProcessId,Guid InstanceId,
        DateTimeOffset ObservedExitedUtc,string EvidenceFile);
    private sealed record NewbieRecoveryRetirement(long AccountId,long CharacterId,long OwnerEpoch,
        Guid GameInstanceId,string OwnerToken,long LeaseUntilUtcMs,string OriginalFaultEvidence,
        NewbieRecoveryRetiredProcess[] RetiredProcesses,RecoveryOwner? OwnerCheckpoint=null);
}
