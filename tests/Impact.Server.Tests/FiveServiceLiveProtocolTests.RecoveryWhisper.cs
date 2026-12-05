using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Actual failed-root recovery only: real owned characters, current private
    // chat and a real dead-socket writer. No owner/receipt/state mutation.
    internal static async Task RecoveryWhisper()
    {
        var resources = Resources(); var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask,
            n.Key, Name: "组测" + n.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var members = roster.LoadExisting();
        var sender = members.Single(m => m.Character.Id == 2963);
        var recipient = members.Single(m => m.Character.Id == 2962);
        var senderBefore = roster.ReadOwner(sender.Character); var targetBefore = roster.ReadOwner(recipient.Character);
        Require(!senderBefore.OwnerPresent && targetBefore.OwnerPresent && targetBefore.OwnerEpoch == 13,
            "Recovery whisper requires idle real2963 and the original live2962 epoch13 owner; no replacement is permitted.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_RECOVERY_WHISPER_EVIDENCE")
            ?? "work/logs/20261018/recovery-whisper-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var frames = new ConcurrentQueue<object>(); var inputs = new List<object>(); var echoes = new ConcurrentQueue<object>();
        var role = new Role(sender.Character, sender.Account, sender.Password);
        NativePacketObservation? tap = null; Exception? primary = null; var recovered = false;
        role.onZoneOpened = wire => tap = wire.Observe(packet =>
        {
            var at = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
            frames.Enqueue(new { At = at, Utc = utc, Opcode = Id(packet), Hex = Convert.ToHexString(packet) });
            if (Id(packet) == 6340)
            {
                // Current PlayerChatPackets.Whisper layout only; opaque/native
                // connection identities are not inferred from this UI echo.
                var reader = new PacketReader(packet); reader.U16();
                var from = reader.String(); var to = reader.String(); var text = reader.String();
                reader.U32(); reader.Byte(); reader.End();
                echoes.Enqueue(new { At = at, Utc = utc, From = from, To = to, Text = text, Hex = Convert.ToHexString(packet) });
            }
            if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
            return false;
        }, 1);
        await Write("setup.json", new { Persistent = true, Retained = true,
            Sender = new { sender.Character.Id, sender.Character.AccountId, sender.Character.Name, Before = senderBefore },
            Recipient = new { recipient.Character.Id, recipient.Character.AccountId, recipient.Character.Name, Before = targetBefore },
            OriginalCommonRoot = "fd61c413157e4c13aaf8e36cfdb834f1",
            OriginalReleaseRpcRequest = "e97bb6711661433c991f78f70140254e", MaximumInputs = 3, MinimumIntervalMilliseconds = 1000,
            MaximumObservationSeconds = 30,
            Boundary = "Known fleet Degraded permits unrelated admission; this probe does not demand global Ready. A private UI echo or queued chat is not recovery. Root must correlate the real physical output failure and original common-root completion with Archive-confirmed natural owner release. No GM, HP, owner, receipt, progression or account creation/deletion." });
        try
        {
            await role.Connect(initializeGm: false);
            var admitted = roster.ReadOwner(sender.Character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == senderBefore.OwnerEpoch + 1,
                "Recovery sender did not acquire its actual next retained owner epoch.");
            await Write("admission.json", new { Before = senderBefore, After = admitted });
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                var current = roster.ReadOwner(recipient.Character);
                Require(current.OwnerEpoch == targetBefore.OwnerEpoch, "Original recipient epoch changed; stop rather than address a new owner.");
                if (!current.OwnerPresent && HasConfirmedArchiveRelease(roster.Target, recipient.Character))
                { recovered = true; break; }
                var text = "恢复链路诊断" + attempt;
                var request = new PacketWriter(PlayerChatPackets.TextRequest).Byte(1).String(recipient.Character.Name).String(text)
                    .U16(ushort.MaxValue).U16(ushort.MaxValue).U16(0).Build();
                inputs.Add(new { Attempt = attempt, At = Stopwatch.GetTimestamp(), Utc = DateTimeOffset.UtcNow,
                    Recipient = recipient.Character.Id, TargetEpoch = current.OwnerEpoch, Text = text, Hex = Convert.ToHexString(request) });
                await role.PartyWire.Send(request);
                await Save(); await Task.Delay(1000);
            }
            var waiting = Stopwatch.GetTimestamp();
            while (!recovered && Stopwatch.GetElapsedTime(waiting).TotalSeconds < 30)
            {
                var current = roster.ReadOwner(recipient.Character);
                Require(current.OwnerEpoch == targetBefore.OwnerEpoch, "Original recipient epoch changed during recovery observation.");
                recovered = !current.OwnerPresent && HasConfirmedArchiveRelease(roster.Target, recipient.Character);
                if (!recovered) await Task.Delay(250);
            }
            await Write("target-observation.json", new { NaturalOwnerReleaseAndCurrentConfirmed = recovered,
                Before = targetBefore, After = roster.ReadOwner(recipient.Character), Retained = true,
                OriginalRootPublicationOrRetirementMustBeIndependentlyVerified = true });
            Require(recovered, "Original2962 owner release/Archive confirmation remains unresolved; no further input, force, or owner clearing.");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Error = error.ToString() }); throw; }
        finally
        {
            Exception? cleanup = null;
            try { await role.Close(); } catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            tap?.Dispose();
            try
            {
                await WaitReleased(roster.Target, sender.Character);
                var after = roster.ReadOwner(sender.Character);
                Require(!after.OwnerPresent && (!role.AdmissionAttempted || after.OwnerEpoch == senderBefore.OwnerEpoch + 1),
                    "Real recovery sender release differs from its actual admitted epoch.");
                await Write("release-sender.json", new { Confirmed = true, Owner = after, Retained = true });
            }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            await Save();
            await Write("complete.json", new { Completed = primary is null && cleanup is null,
                TargetNaturalOwnerReleaseAndCurrentConfirmed = recovered, Inputs = inputs.Count, Retained = true,
                Boundary = "Observed native probe and Archive closure only; exact original-root/physical-writer causality remains the root operator's log proof. No synthetic success or claim that the dead socket received presentation." });
            if (cleanup is not null)
            { await Write("cleanup-failure.json", new { Error = cleanup.ToString() }); if (primary is null) throw cleanup; }
        }
        async Task Save()
        {
            await Write("inputs.json", inputs); await Write("frames.json", frames.ToArray());
            await Write("native-whisper-echoes.json", echoes.ToArray());
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }
}
