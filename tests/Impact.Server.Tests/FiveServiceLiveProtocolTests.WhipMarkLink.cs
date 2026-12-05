using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task WhipPersistentMarkLink()
    {
        var workspace = Directory.GetCurrentDirectory();
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(workspace),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var skills = new ClientSkillCatalog(resources);
        await using var roster = new PersistentCombatRoster(workspace, 1, readExistingOnly: true);
        var member = roster.LoadExisting().Single(value => value.Character.ClassId == 131072);
        var before = roster.ReadOwner(member.Character);
        Require(!before.OwnerPresent, "The retained whip character already has an owner; do not replace it.");
        var evidence = Path.GetFullPath("work/logs/20261018/whip-mark-link-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var frames = new ConcurrentQueue<object>();
        var receipts = new List<WhipWireReceipt>();
        var role = new Role(member.Character, member.Account, member.Password);
        NativePacketObservation? tap = null;
        uint[] targets = [];
        Exception? failure = null;
        role.onZoneOpened = wire =>
        {
            role.ResetPartyView();
            tap = wire.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources);
                role.ObservePartyActor(packet); role.ObserveWhipResource(packet);
                frames.Enqueue(new { At = Stopwatch.GetTimestamp(), Opcode = Id(packet), Hex = Convert.ToHexString(packet) });
                if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
        };
        try
        {
            using var health = await http.GetAsync("/health");
            Require(health.IsSuccessStatusCode && (await health.Content.ReadAsStringAsync()).Contains("ready"), "Gateway is not ready.");
            await role.Connect(initializeGm: false);
            var admitted = roster.ReadOwner(member.Character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == before.OwnerEpoch + 1, "Exact retained whip admission was not acquired.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            PlayerSkillDefinition? Find(ushort group) => role.partyLearned.Where(pair => pair.Value > 0)
                .Select(pair => skills.GetByClientId(pair.Key)).OfType<PlayerSkillDefinition>()
                .SingleOrDefault(skill => skill.ClassMask == 131072 && PartySkillGroup(skill) == group);
            while (Find(52552) is null || Find(52557) is null || Find(52561) is null) await Task.Delay(100, timeout.Token);
            var redemption = Find(52552)!; var reincarnation = Find(52557)!; var terminal = Find(52561)!;
            ushort[] children = terminal.SkillId switch
            {
                52561 => [52993, 52994], 52884 => [52995, 52996], 52885 => [52997, 52998],
                _ => throw new InvalidDataException("Current native whip terminal variant differs; no child assumption was applied.")
            };
            await Write("setup.json", new { Persistent = true, Retained = true, member.Character.Id, Before = before, Admitted = admitted,
                Redemption = redemption.SkillId, Reincarnation = reincarnation.SkillId, Terminal = terminal.SkillId, Children = children });
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                targets = await role.SpawnWhipDummies(1);
                await AwaitPartyVisibility([role], targets);
                await role.WaitNativeProbeCooldown(terminal);
                // Preserve the whole multi-cut producer window, including
                // cold first-publication latency, before inspecting the mark.
                var first = await role.ProbeWhipSkill(redemption, targets, attempt, 6500); receipts.Add(first);
                var second = await role.ProbeWhipSkill(reincarnation, targets, attempt, 3500); receipts.Add(second);
                if (!first.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == targets[0] && buff.Effect == 121078)
                    || !second.NativeBuffs.Any(buff => buff.Id == BuffPackets.AddMessage && buff.Actor == targets[0] && buff.Effect == 121079))
                {
                    await role.ClearWhipDummies(); targets = []; continue;
                }
                var final = await role.ProbeWhipSkill(terminal, targets, attempt, 3500); receipts.Add(final);
                await Write("evidence.json", new { Receipts = receipts, Frames = frames.ToArray() });
                var childResults = final.NativeResults.Where(result => children.Any(child => result.Skill == child)
                    && result.Source == member.Character.Id && result.Target == targets[0]).ToArray();
                Require(childResults.All(result => result.Channel == SkillResultPackets.Message), "A triggered C_Spell still used the C_Enchant channel.");
                if (!children.All(child => childResults.Any(result => result.Skill == child && result.Value > 0)))
                { await role.ClearWhipDummies(); targets = []; continue; }
                Require(final.Accepted && !final.Rejected && final.Failures == 0 && final.Cancellations == 0
                    && new uint[] { 121078, 121079 }.All(effect => final.NativeBuffs.Any(buff => buff.Id == BuffPackets.RemoveMessage
                        && buff.Actor == targets[0] && buff.Effect == effect)), "Accepted combo did not consume both actual marks.");
                var results = final.NativeResults.Where(result => result.Channel == SkillResultPackets.Message
                    && result.Target == targets[0]).Sum(result => result.Value);
                Require(final.TargetHpDelta == -results, "Actual target HP delta disagrees with the body plus child result amounts.");
                await Write("result.json", new { Passed = true, Attempt = attempt, Children = childResults,
                    final.TargetHpDelta, ResultDamage = results, BothMarksConsumed = true, Retained = true });
                Console.WriteLine($"PASS retained whip character={member.Character.Id}; terminal={terminal.SkillId}; children={string.Join(',', children)}; HP={final.TargetHpDelta}; evidence={evidence}");
                return;
            }
            throw new InvalidDataException("Three complete legal combo preparations did not produce both positive triggered skill results; inspect preserved evidence.");
        }
        catch (Exception error) { failure = error; await Write("failure.json", new { Error = error.ToString() }); throw; }
        finally
        {
            Exception? cleanup = null;
            try { if (targets.Length > 0) await role.ClearWhipDummies(); } catch (Exception error) { cleanup = error; }
            try { await role.Close(); await WaitReleased(roster.Target, member.Character); } catch (Exception error) { cleanup ??= error; }
            tap?.Dispose();
            await Write("evidence.json", new { Receipts = receipts, Frames = frames.ToArray() });
            var after = roster.ReadOwner(member.Character);
            await Write("release.json", new { Before = before, After = after, Retained = true,
                Confirmed = !after.OwnerPresent && after.OwnerEpoch == before.OwnerEpoch + 1, CleanupError = cleanup?.ToString() });
            if (failure is null && cleanup is not null) throw cleanup;
            if (failure is null) Require(!after.OwnerPresent && after.OwnerEpoch == before.OwnerEpoch + 1, "Retained whip owner did not release Confirmed.");
        }
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
    }
}
