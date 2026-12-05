using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record EidolonNativeFrame(string Phase, long At, ushort Opcode, string Hex);
    private sealed record EidolonNativeActor(uint Actor, uint Owner, ushort Level, uint Picture, uint Hp, uint MaxHp, long BornAt);

    internal static async Task EidolonCombat()
    {
        var workspace = Directory.GetCurrentDirectory();
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var catalog = new ClientEidolonCatalog(resources);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        (string Name, string Key)[] names = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var six = names.Select(n => (Mask: skills.Classes.Single(c => c.Name == n.Name).ClassMask, n.Key, Name: "组测" + n.Name)).ToArray();
        await using var oldRoster = new PersistentCombatRoster(workspace, 1, readExistingOnly: true);
        await using var newRoster = new PersistentCombatRoster(workspace, 1, six, "six-profession-party-experts60", readExistingOnly: true);
        var existing = oldRoster.LoadExisting();
        var members = existing.Concat(newRoster.LoadExisting()).ToArray();
        var selection = Environment.GetEnvironmentVariable("HXSY_EIDOLON_CHARACTER");
        if (!string.IsNullOrWhiteSpace(selection)) members = members.Where(m => m.Character.Id.ToString() == selection
            || m.Account == selection || m.Character.Name == selection).ToArray();
        else members = members.Take(1).ToArray();
        Require(members.Length > 0, "No retained real Eidolon character matched the requested filter.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EIDOLON_EVIDENCE")
            ?? "work/logs/20261018/eidolon-native-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        foreach (var member in members)
        {
            var roster = existing.Any(m => m.Character.Id == member.Character.Id) ? oldRoster : newRoster;
            var store = new EidolonStore(roster.Target, new(roster.Target, items.GetItem), catalog.GetEidolon, catalog.GetKey, catalog.GetWash);
            var baseline = store.Get(member.Character.AccountId, member.Character.Id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var team = baseline.Team.OrderBy(t => t.Slot).FirstOrDefault()
                ?? throw new InvalidDataException("The retained character has no actual persistent Eidolon formation.");
            var owned = baseline.Owned.Single(p => p.PartnerClientId == team.PartnerClientId);
            var appearance = catalog.GetCombatAppearance(owned.PartnerClientId, owned.Level, owned.Star);
            var beforeOwner = roster.ReadOwner(member.Character);
            Require(!beforeOwner.OwnerPresent, "Eidolon native validation cannot replace an existing live owner.");
            var role = new Role(member.Character, member.Account, member.Password);
            var frames = new ConcurrentQueue<EidolonNativeFrame>();
            var taps = new List<NativePacketObservation>();
            var checkpoints = new List<object>();
            var phase = "entry";
            role.onZoneOpened = wire =>
            {
                role.ResetPartyView(); role.eidolonNativeActors.Clear(); role.eidolonNativeSlots.Clear(); role.eidolonNativeChangedAt = 0;
                taps.Add(wire.Observe(packet =>
                {
                    role.ObservePartyRegistration(packet, resources); role.ObservePartyActor(packet);
                    role.ObserveWhipResource(packet); role.ObserveEidolonNative(packet);
                    frames.Enqueue(new(Volatile.Read(ref phase), Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                    return false;
                }, 1));
            };
            Exception? primary = null;
            var targets = Array.Empty<uint>();
            try
            {
                using var health = await http.GetAsync("/health");
                using var healthBody = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
                Require(health.IsSuccessStatusCode && healthBody.RootElement.GetProperty("status").GetString() == "ready",
                    "Eidolon native validation requires the selected fleet Ready.");
                await role.Connect();
                targets = await role.SpawnWhipDummies(1);
                await AwaitPartyVisibility([role], targets);
                await Wait(() => role.eidolonNativeSlots.GetValueOrDefault(team.Slot) == owned.PartnerClientId,
                    "Current S62569 did not establish the actual persisted formation slot.");
                Require(role.eidolonNativeActors.Count == 0, "Map entry unexpectedly auto-summoned an Eidolon.");
                Volatile.Write(ref phase, "summon-and-exact-birth");
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 1, "C13189 accepted no exact source-owned Eidolon birth.");
                var pet = role.eidolonNativeActors.Values.Single();
                Require(pet.Owner == member.Character.Id && pet.Level == owned.Level && pet.Picture == appearance.PictureId
                    && pet.Hp == appearance.TemplateHp && pet.MaxHp == appearance.TemplateHp,
                    "The actual S36124 Eidolon owner/level/model/HP differs from the prepared canonical source.");
                checkpoints.Add(new { Phase = phase, Partner = owned.PartnerClientId, Source = owned, Actor = pet,
                    Skills = appearance.Combat!.Skills.Actions.Keys });
                await Save();
                Volatile.Write(ref phase, "exact-source-skill-and-target-hp");
                var hpBefore = role.partyTargetHp[targets[0]];
                var attackAt = Stopwatch.GetTimestamp();
                await role.SelectPartyTarget(targets[0]);
                await Wait(() => frames.Any(frame => frame.At >= attackAt && frame.Opcode == SkillResultPackets.Message
                    && WhipReadDamage(Convert.FromHexString(frame.Hex)) is { Value: > 0 } hit
                    && hit.Source == pet.Actor && hit.Target == targets[0]
                    && appearance.Combat!.Skills.Actions.ContainsKey(checked((ushort)hit.Skill))
                    && (hit.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                    && role.partyTargetHp.GetValueOrDefault(targets[0]) < hpBefore,
                    "Source-owned Eidolon produced no exact skill damage plus actual target HP reduction.", 30000);
                checkpoints.Add(new { Phase = phase, Pet = pet.Actor, Target = targets[0], BeforeHp = hpBefore,
                    AfterHp = role.partyTargetHp[targets[0]], FromTimestamp = attackAt,
                    Boundary = "Only target selection was sent; no player attack contributed to this observation window." });
                await role.SelectPartyTarget(0);
                Volatile.Write(ref phase, "recall");
                await role.ChangeEidolonNative(team.Slot, false, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 0, "Recall left its actual Eidolon actor alive in AOI.");
                checkpoints.Add(new { Phase = phase, RemovedActor = pet.Actor });
                Volatile.Write(ref phase, "fresh-summon-and-replacement");
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 1, "Second summon has no actual actor.");
                var second = role.eidolonNativeActors.Values.Single();
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 1 && !role.eidolonNativeActors.ContainsKey(second.Actor),
                    "Same-slot replacement did not atomically retire the old actor and reveal one fresh actor.");
                var replacement = role.eidolonNativeActors.Values.Single();
                Require(replacement.Actor != pet.Actor && replacement.Actor != second.Actor, "Replacement reused an old actor identity.");
                checkpoints.Add(new { Phase = phase, Previous = second, Current = replacement,
                    Boundary = "Same persisted partner/slot replacement; a different-partner formation switch is a separate batch." });
                await Save();
                Volatile.Write(ref phase, "owner-death-and-retirement");
                await role.PrepareNativeProbeHealth("gm kill", hp => hp == 0, "eidolon-owner-death");
                await Wait(() => role.eidolonNativeActors.Count == 0, "Actual owner death did not remove its source-owned Eidolon.");
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths(), expectFailure: true);
                await role.PrepareNativeProbeHealth("gm revive", hp => hp == 1, "eidolon-owner-revive");
                await role.HealNativeProbeOwner("eidolon-after-revive");
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 1, "Revived actual owner could not summon again.");
                checkpoints.Add(new { Phase = phase, Actor = role.eidolonNativeActors.Values.Single(),
                    Boundary = "Same-owner recovery; cross-character same-account claim occupancy remains a separate acceptance boundary." });
                Volatile.Write(ref phase, "active-selection-release-and-new-owner-entry");
                var oldActor = role.eidolonNativeActors.Keys.Single();
                var oldOwner = roster.ReadOwner(member.Character);
                await role.ReturnToSelection(); await WaitReleased(roster.Target, member.Character);
                Require(!roster.ReadOwner(member.Character).OwnerPresent, "Active Eidolon owner did not reach Confirmed release.");
                await role.EnterZone();
                var newOwner = roster.ReadOwner(member.Character);
                Require(newOwner.OwnerPresent && newOwner.OwnerEpoch == oldOwner.OwnerEpoch + 1,
                    "Eidolon reentry did not acquire the exact next owner epoch.");
                await Wait(() => role.eidolonNativeSlots.GetValueOrDefault(team.Slot) == owned.PartnerClientId,
                    "New owner did not receive its actual current S62569 formation.");
                Require(role.eidolonNativeActors.Count == 0, "Old or unrequested Eidolon returned across owner generations.");
                await role.ChangeEidolonNative(team.Slot, true, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 1, "Post-reentry C13189 did not summon.");
                Require(role.eidolonNativeActors.Keys.Single() != oldActor, "Post-reentry summon reused the old actor identity.");
                await role.ChangeEidolonNative(team.Slot, false, catalog.GetSummonCooldownTenths());
                await Wait(() => role.eidolonNativeActors.Count == 0, "Final explicit recall left a live actor.");
                checkpoints.Add(new { Phase = phase, Before = oldOwner, After = newOwner, OldActor = oldActor, Passed = true });
                await Save();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { primary = error; await Write("failure.json", new { Character = member.Character.Id, Phase = phase, Error = error.ToString() }); throw; }
            finally
            {
                Exception? cleanup = null;
                try { if (role.AdmissionAttempted && targets.Length != 0) await role.ClearWhipDummies(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
                try { await role.Close(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                foreach (var tap in taps) tap.Dispose();
                try { await WaitReleased(roster.Target, member.Character); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                await Save();
                await Write("release.json", new { Character = member.Character.Id, Owner = roster.ReadOwner(member.Character), Retained = true,
                    CleanupFailure = cleanup?.ToString(), PrimaryFailure = primary?.ToString() });
                if (primary is null && cleanup is not null) throw cleanup;
            }
            Task Save() => Write("evidence-" + member.Character.Id + ".json", new { Character = member.Character.Id, Team = team,
                Owned = owned, BeforeOwner = beforeOwner, Frames = frames.ToArray(), Checkpoints = checkpoints, Retained = true });
        }
        await Write("complete.json", new { Passed = true, Characters = members.Select(m => m.Character.Id), Persistent = true,
            Boundary = "Native single-owner mechanics only; this is not graphical-client, guardian or ten-member Boss acceptance." });
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static async Task Wait(Func<bool> ready, string failure, int milliseconds = 15000)
        {
            var started = Stopwatch.GetTimestamp();
            while (!ready())
            { if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > milliseconds) throw new TimeoutException(failure); await Task.Delay(25); }
        }
    }

    private sealed partial class Role
    {
        internal readonly ConcurrentDictionary<uint, EidolonNativeActor> eidolonNativeActors = new();
        internal readonly ConcurrentDictionary<ushort, uint> eidolonNativeSlots = new();
        internal long eidolonNativeChangedAt;
        internal void ObserveEidolonNative(byte[] packet)
        {
            if (Id(packet) == EidolonPackets.AddMessage && packet.Length == 13 && packet[12] == 0)
            { eidolonNativeSlots[BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2))] = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)); return; }
            if (Id(packet) == SceneEntityPackets.RemoveMessage && packet.Length == 6)
            { eidolonNativeActors.TryRemove(BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)), out _); return; }
            if (Id(packet) != SceneEntityPackets.SpawnMessage || packet.Length < 17
                || BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)) != EidolonPackets.ActorTemplate) return;
            var reader = new PacketReader(packet); reader.U16(); var actor = reader.U32(); reader.U16(); reader.Byte();
            reader.Raw(20); reader.Byte(); reader.U32(); reader.String(); var level = reader.U16(); var picture = reader.U32();
            reader.Raw(8); reader.Raw(8); reader.Raw(12); reader.U16(); var mask = reader.Raw(3);
            Require((mask[0] & 3) == 3 && (mask[0] & 0x20) != 0, "Eidolon birth omitted HP or current special-template owner.");
            var hp = reader.U32(); var maximum = reader.U32();
            if ((mask[0] & 0x10) != 0) reader.U32();
            var master = reader.U32();
            if (master == Character.Id) eidolonNativeActors[actor] = new(actor, master, level, picture, hp, maximum, Stopwatch.GetTimestamp());
        }
        internal async Task ChangeEidolonNative(ushort slot, bool summon, uint cooldownTenths, bool expectFailure = false,
            Action<byte[], long, DateTimeOffset>? onRequest = null)
        {
            if (eidolonNativeChangedAt != 0)
            {
                var remaining = cooldownTenths * 100d + 150 - Stopwatch.GetElapsedTime(eidolonNativeChangedAt).TotalMilliseconds;
                if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining));
            }
            using var watch = PartyWire.Observe(packet => Id(packet) == EidolonPackets.StateMessage && packet.Length == 9
                && packet[2] == (summon ? 1 : 0) && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(3)) == slot
                || Id(packet) == RequestFailurePackets.FailureMessage && packet.Length == 10
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == EidolonRequests.SpaceMessage, 8);
            var request = new PacketWriter(EidolonRequests.SpaceMessage).U16(slot)
                .U16(summon ? EidolonRequests.SummonOperation : EidolonRequests.RecallOperation).Build();
            onRequest?.Invoke(request, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow);
            await PartyWire.Send(request);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var result = await watch.ReadAsync(deadline.Token);
            Require((Id(result.Payload) == RequestFailurePackets.FailureMessage) == expectFailure,
                expectFailure ? "Dead owner summon unexpectedly succeeded." : "Qualified real Eidolon request was rejected.");
            if (!expectFailure) eidolonNativeChangedAt = result.ReceivedAt;
        }
    }
}
