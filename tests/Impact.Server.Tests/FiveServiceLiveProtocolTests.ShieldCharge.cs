using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record ShieldProbeFrame(long At, ushort Opcode, string Hex);
    private sealed record NativeReceiptObservationScope(uint? Actor, string Kind);
    private sealed record ShieldProbeInput(string Phase, long At, DateTimeOffset Utc, string Hex);
    private sealed record ShieldProbeRequest(PlayerSkillDefinition Skill, uint Target, ushort Control,
        string Phase, long At, DateTimeOffset Utc, string Hex, ShieldProbeActionTiming Timing);
    private sealed record ShieldProbeActionTiming(int LastHitMilliseconds, int EndMilliseconds,
        int CastGateMilliseconds, int ExpectedCuts, string ModelKey, int Action, string MotionSha256, string KfmSha256)
    {
        public int ReadyAfterActionMilliseconds => Math.Max(LastHitMilliseconds + 250,
            Math.Max(EndMilliseconds + 250, CastGateMilliseconds + 250));
    }

    // Standalone targeted entry. Registration belongs to the root-maintained
    // runner; this method never creates identities or changes a learned vector.
    internal static async Task ShieldChargeAndFollowup()
    {
        var resources = Resources();
        var only = Environment.GetEnvironmentVariable("HXSY_SHIELD_CHARGE_FOLLOWUPS_ONLY");
        Require(only is null or "" or "0" or "1", "HXSY_SHIELD_CHARGE_FOLLOWUPS_ONLY must be0 or1.");
        var followupsOnly = only == "1";
        var expectedRows = followupsOnly ? new[] { "without-marker", "with-marker" }
            : new[] { "without-marker", "held/direct", "held/short", "held/full", "held/cancel", "with-marker" };
        var skills = new ClientSkillCatalog(resources);
        (string Name, string Key)[] requested = [("剑盾", "shield"), ("小竖琴", "harp"), ("双手杖", "staff"),
            ("法书", "book"), ("魔枪", "lance"), ("圣剑", "holy")];
        var professions = requested.Select(p => (Mask: skills.Classes.Single(c => c.Name == p.Name).ClassMask,
            p.Key, Name: "组测" + p.Name)).ToArray();
        await using var roster = new PersistentCombatRoster(Directory.GetCurrentDirectory(), 1, professions,
            "six-profession-party-experts60", readExistingOnly: true);
        var member = roster.LoadExisting().Single(m => m.Character.ClassId == professions.Single(p => p.Key == "shield").Mask);
        var before = roster.ReadOwner(member.Character);
        Require(!before.OwnerPresent, "Shield charge probe cannot replace an existing real owner.");
        var progress = new CharacterProgressStore(roster.Target).GetOrCreate(member.Character);
        Require(progress.WeaponExpert.SelectedBranch == 1, "Shield charge probe requires the retained actual right branch.");
        var held = skills.GetByClientId(51413) ?? throw new InvalidDataException("Current shield held source is absent.");
        var thunder = skills.GetByClientId(52872) ?? throw new InvalidDataException("Current shield thunder source is absent.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_SHIELD_CHARGE_EVIDENCE")
            ?? "work/logs/20261018/shield-charge-" + DateTimeOffset.UtcNow.ToString("HHmmss"));
        Directory.CreateDirectory(evidence);
        var frames = new ConcurrentQueue<ShieldProbeFrame>();
        var inputs = new ConcurrentQueue<ShieldProbeInput>();
        var receipts = new List<PartyCastReceipt>();
        var cases = new List<object>();
        var results = new Dictionary<string, bool>();
        long? baselinePrimary = null;
        uint[]? baselineFlags = null;
        var role = new Role(member.Character, member.Account, member.Password);
        NativePacketObservation? tap = null;
        uint[] targets = [];
        Exception? primary = null;
        role.onZoneOpened = wire =>
        {
            role.ResetPartyView();
            tap = wire.Observe(packet =>
            {
                role.ObservePartyRegistration(packet, resources);
                role.ObservePartyActor(packet); role.ObserveWhipResource(packet);
                frames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
        };
        try
        {
            await Healthy();
            await role.Connect(initializeGm: false);
            var admitted = roster.ReadOwner(member.Character);
            Require(admitted.OwnerPresent && admitted.OwnerEpoch == before.OwnerEpoch + 1,
                "Shield probe did not acquire its exact next real owner epoch.");
            await Wait(() => role.partyLearned.GetValueOrDefault(held.SkillId) > 0
                && role.partyLearned.GetValueOrDefault(thunder.SkillId) > 0,
                "Actual right branch did not natively register the requested shield skills.");
            await Wait(() => role.partyLearned.Where(p => p.Value > 0).Select(p => skills.GetByClientId(p.Key))
                .OfType<PlayerSkillDefinition>().Any(s => s.ClassMask == member.Character.ClassId && s.Kind is 2 or 18
                    && PartySkillGroup(s) == 51411), "The current native group51411 registration has not arrived.");
            var finishers = role.partyLearned.Where(p => p.Value > 0).Select(p => skills.GetByClientId(p.Key))
                .OfType<PlayerSkillDefinition>().Where(s => s.ClassMask == member.Character.ClassId && s.Kind is 2 or 18
                    && PartySkillGroup(s) == 51411).ToArray();
            Require(finishers.Length == 1, "The exact positively registered current group51411 followup is unavailable or ambiguous.");
            var finisher = finishers[0];
            Require(finisher.Targeting?.TargetMode == 4, "Current native followup requires a separate input shape.");
            var fullTenths = int.Parse(held.Source!.RawFields[36], CultureInfo.InvariantCulture);
            Require(fullTenths == 15 && held.Source.RawFields[80] == "53122" && held.Source.RawFields[65] == "120861",
                "The requested current held key1/owner-root source differs; do not synthesize its resources.");
            var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
            var bonus = programs.Get(120862).Program ?? throw new InvalidDataException("Current thunder owner program is unavailable.");
            Require(bonus.Gaps.Count == 0 && bonus.SpellHits.Any(h => h.SpellGroup == 51411 && h.EffectId == 120863)
                && bonus.Definition.Macros.Any(m => m.Kind == 2202 && m.Command?.Parameters[0] == 51411
                    && m.Command.Parameters[5] == 100), "Current complete followup group/rate/child evidence differs.");
            var actionTimings = new[] { held, thunder, finisher }.ToDictionary(s => s.SkillId, ReadActionTiming);
            await Write("setup.json", new { Persistent = true, Retained = true, member.Character.Id, member.Character.AccountId,
                member.Character.ClassId, Before = before, Admitted = admitted, Held = held, Thunder = thunder, Followup = finisher,
                FullPreparationTenths = fullTenths, ActionTimings = actionTimings, Bonus = bonus.Definition,
                FollowupsOnly = followupsOnly, ExpectedRows = expectedRows,
                SkippedRows = followupsOnly ? new[] { "held/direct", "held/short", "held/full", "held/cancel" } : [],
                resources.GameSha256, resources.PackageIndexSha256,
                Protocol = new { Skill = CombatRequests.TargetedSkillMessage, Direct = CombatRequests.DirectReleaseFlag,
                    KeyUp = CombatRequests.ReleasePreparationMessage, Centered = CombatRequests.CenteredSkillMessage,
                    Cancel = "real CMovement input and S63186; C29313 is mount and C31053 mode2 cancels ordinary attack only" },
                Boundary = "Current canonical values describe expected behavior. Only native lifecycle/result/HP observations establish gameplay; exact +100 damage-rate measurement remains separately bounded." });
            targets = await role.SpawnWhipDummies(1);
            await AwaitPartyVisibility([role], targets);
            await Combo("without-marker", false);
            foreach (var mode in followupsOnly ? Array.Empty<string>() : new[] { "direct", "short", "full", "cancel" })
            {
                await Healthy();
                for (var attempt = 1; attempt <= 3; attempt++)
                {
                    await ClearPrior();
                    var phase = "held/" + mode + "/" + attempt;
                    var request = await Send(held, mode == "direct" ? CombatRequests.DirectReleaseFlag : (ushort)0,
                        phase, true);
                    long? keyUp = null, cancel = null;
                    if (mode != "direct")
                    {
                        await Wait(() => Rejected(request) || Preparation(request) is not null, "Held request had no actual preparation or refusal.");
                        if (!Rejected(request))
                        {
                            await Task.Delay(mode == "full" ? fullTenths * 100 + 250 : 350);
                            if (mode == "cancel") cancel = await role.ShieldProbeCancelMovement(phase, inputs);
                            else keyUp = await Raw(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/key-up");
                        }
                    }
                    if (mode == "cancel") await Task.Delay(fullTenths * 100 + 1800);
                    else await CompleteAction(request);
                    // Preserve the complete 3/4-second native lifecycle, not a
                    // local TTL assumption standing in for a removal packet.
                    if (mode != "cancel") await Task.Delay(4800);
                    var receipt = Capture(request); receipts.Add(receipt);
                    var action = receipt.ActionFrames.FirstOrDefault();
                    var marker = receipt.BuffFrames.FirstOrDefault(b => b.Opcode == BuffPackets.AddMessage
                        && b.Actor == member.Character.Id && b.Effect == 120861 && b.SourceKey != 0);
                    var rider = receipt.BuffFrames.FirstOrDefault(b => b.Opcode == BuffPackets.AddMessage
                        && b.Actor == targets[0] && b.Effect == 53122 && b.SourceKey != 0);
                    var preparation = Preparation(request);
                    var actualDelay = action is null || preparation is null ? (double?)null
                        : Stopwatch.GetElapsedTime(preparation.At, action.AtTimestamp).TotalMilliseconds;
                    var miss = receipt.WireDamage.Any(h => h.Source == member.Character.Id && h.Target == targets[0]
                        && h.Skill == held.SkillId && (h.Flags & SkillResultPackets.MissPresentation) != 0);
                    var hit = receipt.DamageResults > 0 && receipt.TargetHpDelta < 0;
                    var markerLifetime = Lifetime(receipt, marker, 30);
                    var riderLifetime = Lifetime(receipt, rider, 40);
                    var markerAtAction = action is not null && marker is not null && Math.Abs(marker.Ms - action.Ms) <= 750;
                    var passed = mode == "cancel"
                        ? receipt.Accepted && !receipt.Rejected && receipt.Cancellations > 0 && receipt.Actions == 0
                            && receipt.DamageResults == 0 && marker is null && rider is null
                            && HasAcceptedCancellationMovement(cancel)
                        : PartyCastCompleted(receipt) && hit && markerAtAction && markerLifetime
                            && (mode == "full" ? rider is not null && rider.SourceKey == marker!.SourceKey && riderLifetime
                                && actualDelay >= fullTenths * 100 - 100
                                : rider is null && (mode == "direct" ? preparation is null : actualDelay < fullTenths * 100 - 100));
                    cases.Add(new { Phase = phase, Mode = mode, Attempt = attempt, Passed = passed,
                        Status = miss ? "genuine-primary-miss-repeat-entire-case" : passed ? "native-lifecycle-and-hp-observed" : "failed-or-unestablished",
                        Preparation = preparation, KeyUpAt = keyUp, CancelAt = cancel, ActionDelayFromPreparationMs = actualDelay,
                        Marker = marker, MarkerExpectedTenths = 30, MarkerLifetimeObserved = markerLifetime,
                        MarkerAtAction = markerAtAction, FullTargetRider = rider, RiderExpectedTenths = 40, RiderLifetimeObserved = riderLifetime,
                        Receipt = receipt, Boundary = "Birth/expiry observations allow one 500ms view cadence plus transport margin. A full-stage primary Miss is retained and never counted as target Buff success." });
                    await Save();
                    if (miss && mode != "cancel" && attempt < 3) continue;
                    results["held/" + mode] = passed; break;
                }
            }
            await Combo("with-marker", true);
            await Write("complete.json", new { Completed = true,
                Passed = results.Count == expectedRows.Length && expectedRows.All(key => results.GetValueOrDefault(key)), Results = results,
                FollowupsOnly = followupsOnly, ExpectedRows = expectedRows,
                Retained = true, Boundary = "Lifecycle/causal-child/HP matrix only. Native packets do not expose the internal +100 rate or RNG; current P6=100 and observed primary comparison are recorded separately." });
            Require(results.Count == expectedRows.Length && expectedRows.All(key => results.GetValueOrDefault(key)),
                "Shield charge or causal followup native matrix has an actual failed/unestablished row; exact evidence is retained.");

            ShieldProbeActionTiming ReadActionTiming(PlayerSkillDefinition skill)
            {
                var body = (BinaryPrimitives.ReadUInt64LittleEndian(member.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
                var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
                var model = new ClientModelActionCatalog(resources).Get(path).Definition
                    ?? throw new InvalidDataException("Actual retained player model action registry is unavailable.");
                var action = int.Parse(skill.Source!.RawFields[3], CultureInfo.InvariantCulture);
                var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey, action).Definition
                    ?? throw new InvalidDataException("Actual shield action timeline is unavailable.");
                var definition = new ClientTargetedSkillCatalog(resources).Get(skill.SkillId, 99, out var reason)
                    ?? throw new InvalidDataException(reason);
                Require(CandidatePlayerSkillHitExpansion.TryCreate(definition,
                    motion.Keys.Where(k => k.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(k => k.TimeSeconds).ToArray(),
                    out var keys, out reason) && keys.Count > 0, reason ?? "Shield action has no complete hit schedule.");
                var ends = motion.Keys.Where(key => key.Name == "end").ToArray();
                Require(ends.Length == 1 && float.IsFinite(ends[0].TimeSeconds) && ends[0].TimeSeconds is > 0 and <= 600
                    && keys.Max(key => key.Source.TimeSeconds) <= ends[0].TimeSeconds,
                    "Shield probe requires the complete current model end key after every hit.");
                Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason),
                    reason ?? "Current shield independent cast interval is unavailable.");
                return new(keys.Max(k => k.Tenths) * 100, checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)),
                    checked(gate * 100), keys.Count, model.Source.Prefix.ModelKey, action, motion.SourceSha256, model.Source.Sha256);
            }
            async Task Combo(string phase, bool withMarker)
            {
                await Healthy(); await ClearPrior();
                await role.WaitNativeProbeCooldown(held); await role.WaitNativeProbeCooldown(thunder); await role.WaitNativeProbeCooldown(finisher);
                PartyCastReceipt? preparationReceipt = null;
                if (withMarker)
                {
                    var prepare = await Send(held, CombatRequests.DirectReleaseFlag, phase + "/actual-marker-producer", true);
                    await CompleteAction(prepare); preparationReceipt = Capture(prepare); receipts.Add(preparationReceipt);
                    if (!PartyCastCompleted(preparationReceipt) || !HasLive(120861))
                    {
                        results[phase] = false;
                        cases.Add(new { Phase = phase, Status = "actual-marker-production-unavailable", Passed = false, Preparation = preparationReceipt });
                        await Save(); return;
                    }
                }
                var beforeState = role.CaptureCasterNative();
                var thunderRequest = await Send(thunder, 0, phase + "/thunder", !withMarker);
                await CompleteAction(thunderRequest);
                var thunderReceipt = Capture(thunderRequest); receipts.Add(thunderReceipt);
                var modifierPresent = HasLive(120862);
                var followRequest = await Send(finisher, 0, phase + "/actual-group51411", false);
                await CompleteAction(followRequest); await Task.Delay(300);
                var follow = Capture(followRequest); receipts.Add(follow);
                var primaryHits = follow.ResultFrames.Where(h => h.Skill == finisher.SkillId && h.Target == targets[0]
                    && h.Value > 0 && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
                var child = follow.WireDamage.Where(h => h.Source == member.Character.Id && h.Target == targets[0]
                    && h.Channel == MeleeAttributeResultPackets.Message && h.Skill == 120863 && h.HpDelta < 0).ToArray();
                var modifier = thunderReceipt.BuffFrames.FirstOrDefault(b => b.Opcode == BuffPackets.AddMessage
                    && b.Actor == member.Character.Id && b.Effect == 120862 && b.SourceKey != 0);
                var passed = PartyCastCompleted(thunderReceipt) && PartyCastCompleted(follow)
                    && thunderReceipt.DamageResults > 0 && primaryHits.Length > 0 && follow.TargetHpDelta < 0
                    && (withMarker ? modifierPresent && modifier is not null && child.Length > 0 : !modifierPresent && modifier is null && child.Length == 0);
                var primarySum = primaryHits.Sum(h => (long)h.Value);
                if (!withMarker) { baselinePrimary = primarySum; baselineFlags = primaryHits.Select(h => h.Flags).ToArray(); }
                results[phase] = passed;
                cases.Add(new { Phase = phase, Passed = passed, WithMarker = withMarker, StateBeforeThunder = beforeState,
                    Preparation = preparationReceipt, Modifier = modifier, ModifierPresentBeforeFollowup = modifierPresent,
                    ActualFollowup = new { finisher.SkillId, Group = PartySkillGroup(finisher) }, PrimaryHits = primaryHits, ExactChildHp = child,
                    ExpectedCurrentGroupAddition = 100, ExactDamageRateMeasured = false,
                    PrimaryComparison = new { Baseline = baselinePrimary, Current = primarySum,
                        Ratio = withMarker && baselinePrimary is > 0 ? primarySum / (double)baselinePrimary.Value : (double?)null,
                        PresentationFlagsMatch = withMarker && baselineFlags is not null && baselineFlags.SequenceEqual(primaryHits.Select(h => h.Flags)) },
                    Thunder = thunderReceipt, Followup = follow,
                    Boundary = "Both commands use actual current registrations and exact target/source. The extra child HP is source-qualified S45144; shared S53742 HP is an independent ledger. A raw primary ratio cannot isolate the +100 channel from fluctuation, critical or equipment effects." });
                await Task.Delay(4000); await Save();
            }
            async Task<ShieldProbeRequest> Send(PlayerSkillDefinition skill, ushort control, string phase, bool position)
            {
                await role.WaitNativeProbeCooldown(skill);
                if (position) await role.PrepareShieldProbePosition(skill, targets[0], phase);
                Require(role.PartyTargetAlive(targets[0]), "Original actual target is no longer alive; no arbitrary replacement was selected.");
                await role.SelectPartyTarget(targets[0]);
                var mode = skill.Targeting?.TargetMode ?? throw new InvalidDataException("Current requested skill has no targeting.");
                Require(mode is 0 or 4, "Shield probe requires the exact mapped targeted/centered input shape.");
                var packet = new PacketWriter(mode == 4 ? CombatRequests.TargetedSkillMessage : CombatRequests.CenteredSkillMessage)
                    .U16(skill.SkillId).U32(mode == 4 ? targets[0] : 0).U16(control).Build();
                var utc = DateTimeOffset.UtcNow;
                var at = await Raw(packet, phase);
                return new(skill, targets[0], control, phase, at, utc, Convert.ToHexString(packet), actionTimings[skill.SkillId]);
            }
            async Task<long> Raw(byte[] packet, string phase)
            {
                var at = Stopwatch.GetTimestamp(); inputs.Enqueue(new(phase, at, DateTimeOffset.UtcNow, Convert.ToHexString(packet)));
                await role.PartyWire.Send(packet); return at;
            }
            async Task CompleteAction(ShieldProbeRequest request)
            {
                await Wait(() =>
                {
                    var receipt = Capture(request);
                    if (receipt.Rejected || receipt.Cancellations > 0 || receipt.Failures > 0) return true;
                    var action = receipt.ActionFrames.FirstOrDefault();
                    return action is not null && receipt.ResultFrames.Count(h => h.Source == member.Character.Id
                        && h.Skill == request.Skill.SkillId && h.Target == request.Target) >= request.Timing.ExpectedCuts
                        && Stopwatch.GetElapsedTime(action.AtTimestamp).TotalMilliseconds >= request.Timing.ReadyAfterActionMilliseconds;
                }, "Actual requested shield skill produced no bounded terminal result.", 10000);
            }
            PartyCastReceipt Capture(ShieldProbeRequest request)
                => role.CaptureShieldProbe(request, frames.ToArray(), Stopwatch.GetTimestamp());
            bool Rejected(ShieldProbeRequest request) => Capture(request).Rejected;
            ShieldProbeFrame? Preparation(ShieldProbeRequest request) => frames.FirstOrDefault(f => f.At >= request.At
                && f.Opcode == SkillCastPackets.StartMessage && Convert.FromHexString(f.Hex) is { Length: 14 } packet
                && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == request.Skill.SkillId
                && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) > 0 && packet[12] != 0);
            bool HasLive(uint effect) => role.partyActiveBuffs.Keys.Any(k => k.Actor == member.Character.Id && k.Effect == effect
                && role.HasLivePartyBuff(k.Actor, k.Effect, k.SourceKey, 0));
            Task ClearPrior() => Wait(() => !role.partyActiveBuffs.Keys.Any(k => k.Effect is 120861 or 120862 or 53122
                && (k.Actor == member.Character.Id || targets.Contains(k.Actor))), "Previous exact Buff sources did not publish removal.", 15000);
            bool HasAcceptedCancellationMovement(long? at)
            {
                if (at is not { } sent || inputs.FirstOrDefault(i => i.At == sent) is not { } input) return false;
                var requestedMove = Convert.FromHexString(input.Hex);
                var requestedX = BitConverter.ToSingle(requestedMove, 2);
                var requestedY = BitConverter.ToSingle(requestedMove, 6);
                return frames.Any(f => f.At >= sent && f.Opcode == MovementPackets.PositionAcknowledgementMessage
                    && Convert.FromHexString(f.Hex) is { Length: 14 } packet
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == member.Character.Id
                    && Math.Abs(BitConverter.ToSingle(packet, 6) - requestedX) < .01f
                    && Math.Abs(BitConverter.ToSingle(packet, 10) - requestedY) < .01f);
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { primary = error; await Write("failure.json", new { Error = error.ToString(), Retained = true }); throw; }
        finally
        {
            Exception? cleanup = null;
            try { if (role.AdmissionAttempted && targets.Length != 0) await role.ClearWhipDummies(); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
            try { await role.Close(); await WaitReleased(roster.Target, member.Character); }
            catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
            tap?.Dispose(); await Save();
            var released = roster.ReadOwner(member.Character);
            await Write("release.json", new { Before = before, After = released, Retained = true,
                Confirmed = !released.OwnerPresent && released.OwnerEpoch == before.OwnerEpoch + 1,
                PrimaryFailure = primary?.ToString(), CleanupFailure = cleanup?.ToString() });
            if (primary is null && cleanup is not null) throw cleanup;
            if (primary is null) Require(!released.OwnerPresent && (!role.AdmissionAttempted || released.OwnerEpoch == before.OwnerEpoch + 1),
                "Shield native probe did not establish the actual Confirmed release of its own admitted generation.");
        }
        Task Save() => Write("evidence.json", new { Frames = frames.ToArray(), Inputs = inputs.ToArray(), Receipts = receipts,
            Cases = cases, Results = results, FollowupsOnly = followupsOnly, ExpectedRows = expectedRows,
            Positions = role.partyPositionEvidence.ToArray(), Persistent = true, Retained = true });
        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        static bool Lifetime(PartyCastReceipt receipt, PartyBuffFrame? born, int expected)
        {
            if (born is null || born.RemainingTenths is not { } left || left < expected - 6 || left > expected) return false;
            var latest = receipt.BuffFrames.LastOrDefault(b => b.Opcode == BuffPackets.AddMessage
                && b.Actor == born.Actor && b.Effect == born.Effect && b.SourceKey == born.SourceKey) ?? born;
            var removal = receipt.BuffFrames.FirstOrDefault(b => b.Opcode == BuffPackets.RemoveMessage
                && b.Actor == born.Actor && b.Effect == born.Effect && b.SourceKey == born.SourceKey && b.Ms >= born.Ms);
            return removal is not null && removal.Ms - latest.Ms >= expected * 100 - 750
                && removal.Ms - latest.Ms <= expected * 100 + 1000;
        }
        static async Task Wait(Func<bool> predicate, string failure, int milliseconds = 15000)
        { var at = Stopwatch.GetTimestamp(); while (!predicate()) { if (Stopwatch.GetElapsedTime(at).TotalMilliseconds > milliseconds) throw new TimeoutException(failure); await Task.Delay(15); } }
        static async Task Healthy()
        {
            using var response = await http.GetAsync("/health");
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Require(response.IsSuccessStatusCode && body.RootElement.GetProperty("status").GetString() == "ready",
                "Shared fleet is not Ready; preserve evidence and stop this dependent probe.");
        }
    }

    private sealed partial class Role
    {
        internal Task<PartyPositionPreparation> PrepareShieldProbePosition(PlayerSkillDefinition skill, uint target, string phase)
            => PreparePartyPosition(skill, target, phase);

        internal async Task<long> ShieldProbeCancelMovement(string phase, ConcurrentQueue<ShieldProbeInput> inputs)
        {
            var destination = new ScenePoint(x <= 4094 ? x + .5f : x - .5f, y);
            var packet = new PacketWriter(MovementRequests.MoveMessage).U32(BitConverter.SingleToUInt32Bits(destination.X))
                .U32(BitConverter.SingleToUInt32Bits(destination.Y)).U32(BitConverter.SingleToUInt32Bits(destination.X))
                .U32(BitConverter.SingleToUInt32Bits(destination.Y)).U16(0).U16(0).U16(0).U32(0).Build();
            var at = Stopwatch.GetTimestamp(); inputs.Enqueue(new(phase + "/real-movement-cancel", at, DateTimeOffset.UtcNow, Convert.ToHexString(packet)));
            await PartyWire.Send(packet); return at;
        }

        internal PartyCastReceipt CaptureShieldProbe(ShieldProbeRequest request, IReadOnlyList<ShieldProbeFrame> frames, long end)
            => CaptureNativeSkillInput(request.Skill, request.Target, request.Phase, request.At, request.Utc, request.Hex, frames, end);

        // Receipt parsing is independent of held timing and is shared with the
        // retained remaining-profession native-input driver.
        internal PartyCastReceipt CaptureNativeSkillInput(PlayerSkillDefinition skill, uint target, string phase,
            long sentAt, DateTimeOffset utc, string hex, IReadOnlyList<ShieldProbeFrame> frames, long end,
            NativeReceiptObservationScope? observationScope = null)
        {
            // Observation alone may name the hostile hit by a centered attack.
            // The original target argument, native request and admission context
            // remain untouched; a scope with no Actor means no known HP target.
            uint? observedTarget = observationScope is null ? target : observationScope.Actor;
            var originalRequest = Convert.FromHexString(hex);
            var nativeSkillRequest = originalRequest.Length == 10 && Id(originalRequest)
                is CombatRequests.CenteredSkillMessage or CombatRequests.TargetedSkillMessage;
            var observed = frames.Where(f => f.At >= sentAt && f.At <= end).Select(f => (f.At, Packet: Convert.FromHexString(f.Hex))).ToArray();
            double Ms(long at) => Stopwatch.GetElapsedTime(sentAt, at).TotalMilliseconds;
            var starts = observed.Where(f => Id(f.Packet) == SkillCastPackets.StartMessage && f.Packet.Length == 14
                && BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(2)) == skill.SkillId).ToArray();
            var actions = observed.Select(f => PartyAction(f.Packet) is { } a ? new PartyActionFrame(Id(f.Packet), a.Cast, a.Skill, f.At, Ms(f.At)) : null)
                .OfType<PartyActionFrame>().Where(a => a.Skill == skill.SkillId).ToArray();
            var damage = observed.Select(f => WhipReadDamage(f.Packet, Ms(f.At))).OfType<WhipWireResult>().ToArray();
            var effectResults = observed.Where(frame => Id(frame.Packet) == MeleeAttributeResultPackets.Message).Select(frame =>
            {
                var parsed = MeleeAttributeResultPackets.Parse(frame.Packet[2..]);
                return new PartyEffectResultFrame(parsed.SourceActorId, parsed.TargetActorId, parsed.Field40,
                    parsed.AttributeKey, parsed.RawValues, parsed.Flags, Ms(frame.At));
            }).Where(frame => frame.Source == Character.Id).ToArray();
            var results = damage.Where(h => h.Channel == SkillResultPackets.Message && h.Source == Character.Id)
                .Select(h => new PartyResultFrame(checked((ushort)h.Skill), h.Source, h.Target, checked((int)h.Value), h.Flags, h.Ms)).ToArray();
            var buffs = observed.Select(f => PartyBuff(f.Packet, Ms(f.At))).OfType<PartyBuffFrame>().ToArray();
            var health = observed.Where(f => Id(f.Packet) == ActorStatePackets.PropertyDeltaMessage && f.Packet.Length == 12
                && BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                .Select(f => new PartyHpFrame(BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)), ActorStatePackets.CurrentHpProperty,
                    false, BinaryPrimitives.ReadInt32LittleEndian(f.Packet.AsSpan(8)), Ms(f.At)))
                .Concat(damage.Where(h => h.Channel == MeleeAttributeResultPackets.Message && h.HpDelta is not null)
                    .Select(h => new PartyHpFrame(h.Target, ActorStatePackets.CurrentHpProperty, false, h.HpDelta!.Value, h.Ms))).ToArray();
            var failures = observed.Where(f => Id(f.Packet) == RequestFailurePackets.FailureMessage && f.Packet.Length == 10)
                .Select(f => new PartyFailureFrame(BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(6)), Ms(f.At))).ToArray();
            var stops = observed.Where(f => Id(f.Packet) == SkillCastPackets.CancellationMessage && f.Packet.Length == 9
                && BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(6)) == skill.SkillId)
                .Select(f => new PartyStopFrame(skill.SkillId, f.Packet[8], Ms(f.At))).ToArray();
            return new(Character.Id, skill.SkillId, skill.Name, phase, starts.Any(f => f.Packet[12] != 0), actions.Length,
                results.Count(h => h.Skill == skill.SkillId && h.Target == observedTarget && h.Value > 0
                    && (h.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0),
                buffs.Count(b => b.Opcode == BuffPackets.AddMessage && b.Actor == Character.Id), failures.Length,
                stops.Count(s => s.Reason != 10), health.Where(h => h.Actor == observedTarget).Sum(h => h.Value), 0, 0)
            {
                Rejected = starts.Any(f => f.Packet[12] == 0) || failures.Length != 0,
                RequestedSkillId = nativeSkillRequest ? BinaryPrimitives.ReadUInt16LittleEndian(originalRequest.AsSpan(2)) : null,
                ExpectedExecutionSkillId = skill.SkillId,
                NativeRequestTargetActorId = nativeSkillRequest ? BinaryPrimitives.ReadUInt32LittleEndian(originalRequest.AsSpan(4)) : null,
                ObservationTargetActorId = observedTarget,
                ObservationTargetKind = observationScope?.Kind ?? "legacy-target-argument",
                RequestOpcode = Id(Convert.FromHexString(hex)), RequestHex = hex, RequestSentTimestamp = sentAt,
                RequestSentUtc = utc, ObservationEndTimestamp = end, ObservationMilliseconds = checked((int)Ms(end)),
                ActionFrames = actions, ResultFrames = results, EffectResults = effectResults, BuffFrames = buffs, HpFrames = health,
                FailureFrames = failures, StopFrames = stops, WireDamage = damage
            };
        }
    }
}
