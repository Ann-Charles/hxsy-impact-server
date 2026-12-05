using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingRepeatNativeCooldown(ushort Skill, uint Tenths, ShieldProbeFrame Frame);
    private sealed record RemainingRepeatConfiguredCut(int Index, int Milliseconds, string Key);
    private sealed record RemainingRepeatPendingCompletion(int ConfiguredCuts, int NativePositiveCuts,
        int ConfiguredLastCutMilliseconds, long? ConfiguredLastCutAfter, long? ActualLastNativeCutAt,
        long? GlobalGateAfter, long? MotionEndObservationAfter, bool Complete)
    {
        public string Boundary => "Ordinary public pending ends after its last committed configured cut. Complete native own-skill/target positive results and matching target HP are required. Motion End is retained as an observation boundary, not an admission wait; the native reentry cooldown and independent global gate still apply. Native result packets have no cast ID; isolated serial inputs and one unique own action delimit this probe.";
    }
    private sealed record RemainingRepeatAttempt(int Index, string Phase, RemainingNativeInput Request,
        PartyCastReceipt Receipt, ShieldProbeFrame? Accepted, ShieldProbeFrame? Action,
        IReadOnlyList<RemainingRepeatNativeCooldown> Cooldowns, BossCastTiming Timing,
        long? CompleteActionAfter, IReadOnlyList<ShieldProbeFrame> Frames)
    {
        public RemainingRepeatPendingCompletion? PendingCompletion { get; init; }
    }
    private sealed record RemainingRepeatExhaustionEvidence(bool NativeSequencePassed, string Outcome,
        IReadOnlyList<RemainingRepeatAttempt> Attempts, byte AdditionalCasts, int WindowTenths,
        int ReentryTenths, long? FirstAcceptedAt, double? FifthRequestMs, double? FifthResponseMs,
        long? NaturalFullCooldownAfter, long DroppedFrames, string? Error)
    {
        public bool IndependentMapRejectionReviewRequired => true;
        public string Boundary => "Actual retained Role inputs only. Remaining-count exhaustion is a derivation from the current public candidate policy and four native admissions plus the fourth full-CD publication; no independent native Remaining field exists. Fifth response must also precede the observed first-admission six-second boundary. Map's exact Cooldown rejection still requires independent original-log review. No forced cooldown/resource, fabricated state, retries, moving/selection between window inputs or official-formula claim.";
    }

    private sealed partial class Role
    {
        internal async Task<RemainingRepeatExhaustionEvidence> ProbeRemainingRepeatExhaustion(
            PlayerSkillDefinition skill, RemainingProfessionInputPlan plan, uint[] targets,
            ClientSpellVariableCatalog variables, Func<Task> readyOwner,
            Func<string, object, Task> save)
        {
            var attempts = new List<RemainingRepeatAttempt>();
            var captured = new ConcurrentQueue<ShieldProbeFrame>();
            long dropped = 0; var framesSeen = 0;
            byte additional = 0; int window = 0, reentry = 0;
            long? first = null, naturalAfter = null; double? fifthSendMs = null, fifthResponseMs = null;
            string outcome = "not-started"; string? error = null;
            RemainingRepeatConfiguredCut[] configuredCuts = [];
            using var watch = PartyWire.Observe(packet =>
            {
                if (IsWhipFrame(Id(packet)) || Id(packet) is SkillCooldownPackets.UpdateMessage
                    or RequestFailurePackets.FailureMessage or SceneEntityPackets.MoveMessage)
                {
                    if (Interlocked.Increment(ref framesSeen) <= 16384)
                        captured.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    else Interlocked.Increment(ref dropped);
                }
                if (Id(packet) == RequestFailurePackets.FailureMessage) PartyWire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            try
            {
                var source = variables.GetByClientId(skill.SkillId);
                Require(Character.ClassId == 256 && targets.Length == 1 && plan.Requested && plan.InputSupported
                    && !plan.SelfTarget && plan.TargetMode == 4 && plan.PreparationTenths == 0
                    && plan.KeepingMaximumTenths == 0 && skill.SpellGroup is > 0
                    && partyLearned.GetValueOrDefault(skill.SkillId) > 0,
                    "The isolated probe needs the retained Katar owner, one actual hostile and a positively registered instant input.");
                Require(source is { DefinitionSelectorRaw: 0 } && (source.DefinitionFlagsRaw & (1UL << 42)) != 0
                    && source.WeaponClassMask == 256 && source.Variables.Count == 3
                    && source.Variables.Keys.All(key => key <= 2) && source.Variables.Values.All(value => value.Count == 1)
                    && source.First(0) == 3 && source.First(1) == 60 && source.First(2) == 10,
                    "This specific acceptance case requires the current complete extra-three / six-second / one-second policy.");
                additional = checked((byte)source!.First(0)!.Value);
                window = source.First(1)!.Value; reentry = source.First(2)!.Value;
                await readyOwner();
                await WaitNativeProbeCooldown(skill);
                var geometry = await PreparePartyPosition(skill, targets[0], "repeat-exhaustion/one-time-position");
                await SelectPartyTarget(targets[0]);
                configuredCuts = ReadConfiguredCuts();
                await save("repeat-exhaustion-setup.json", new { Character.Id, Skill = skill.SkillId,
                    Registered = partyLearned.GetValueOrDefault(skill.SkillId), Source = source,
                    Timing = sharedBossCastTiming.Value.Get(this, skill), ConfiguredCuts = configuredCuts, Geometry = geometry,
                    Boundary = "No positioning or target selection occurs between the measured window inputs." });

                for (var index = 0; index <= additional; index++)
                {
                    await readyOwner();
                    if (index > 0)
                    {
                        var previous = attempts[^1];
                        var completedAfter = previous.CompleteActionAfter
                            ?? throw new InvalidDataException("Missing complete current action timing.");
                        var shortCd = previous.Cooldowns.LastOrDefault(value => value.Tenths == reentry)
                            ?? throw new InvalidDataException("The preceding actual native short cooldown was not observed.");
                        await Until(Math.Max(completedAfter,
                            Add(shortCd.Frame.At, shortCd.Tenths * 100d + 25)));
                    }
                    if (first is { } initial && Stopwatch.GetElapsedTime(initial).TotalMilliseconds >= window * 100 - 100)
                        throw new InvalidDataException("window-budget-expired-before-four-admissions/not-exhaustion-proof");
                    var attempt = await SendAndObserve(index, "positive-window-input");
                    attempts.Add(attempt);
                    await save($"repeat-exhaustion-attempt-{index:D2}.json", attempt);
                    Require(attempt.Receipt is { Accepted: true, Rejected: false, Actions: 1, Failures: 0, Cancellations: 0 }
                        && attempt.Accepted is not null && attempt.Action is not null
                        && attempt.PendingCompletion is { Complete: true }
                        && attempt.CompleteActionAfter is { } completed && Stopwatch.GetTimestamp() > completed
                        && attempt.Frames.Count(IsThisAcceptedStart) == 1,
                        "A real window input was not admitted; no retry or missing admission is manufactured.");
                    first ??= attempt.Accepted!.At;
                    if (index < additional)
                        Require(attempt.Cooldowns.Any(value => value.Tenths == reentry), "Missing actual short cooldown publication.");
                }

                var fourth = attempts[^1];
                var full = fourth.Cooldowns.LastOrDefault(value => value.Tenths > reentry)
                    ?? throw new InvalidDataException("Fourth actual admission did not publish a distinguishable remaining full cooldown.");
                var fourthCompleteAfter = fourth.CompleteActionAfter
                    ?? throw new InvalidDataException("Fourth actual action completion is unavailable.");
                var initialAcceptedAt = first ?? throw new InvalidDataException("The original admission is unavailable.");
                var fullCooldownAfter = Add(full.Frame.At, full.Tenths * 100d + 50);
                naturalAfter = fullCooldownAfter;
                // Fourth now publishes the remaining full deadline; its reentry interval
                // is still anchored to this actual admission and the qualified policy.
                // First three inputs must already have published that native interval.
                var fourthReentryAfter = Add(fourth.Accepted!.At, reentry * 100d + 25);
                var fullBeforeBudget = Add(full.Frame.At, (full.Tenths - 1) * 100d - 25);
                await Until(Math.Max(fourthCompleteAfter, fourthReentryAfter));
                Require(Stopwatch.GetElapsedTime(initialAcceptedAt).TotalMilliseconds < window * 100 - 100
                    && Stopwatch.GetTimestamp() < fullBeforeBudget,
                    "window-or-full-deadline-budget-ended-before-fifth-input/not-exhaustion-proof");
                await readyOwner();
                var fifth = await SendAndObserve(checked((int)additional + 1), "fifth-exhaustion-rejection");
                attempts.Add(fifth);
                await save("repeat-exhaustion-fifth.json", fifth);
                fifthSendMs = Stopwatch.GetElapsedTime(initialAcceptedAt, fifth.Request.At).TotalMilliseconds;
                var refused = fifth.Frames.FirstOrDefault(frame => frame.Opcode == SkillCastPackets.StartMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 14 } packet
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == skill.SkillId && packet[12] == 0);
                fifthResponseMs = refused is null ? null : Stopwatch.GetElapsedTime(initialAcceptedAt, refused.At).TotalMilliseconds;
                Require(fifth.Receipt is { Accepted: false, Rejected: true, Actions: 0 }
                    && refused is not null && fifthSendMs < window * 100 && fifthResponseMs < window * 100
                    && fifth.Request.At < fullBeforeBudget && refused.At < fullBeforeBudget,
                    "The fifth input lacks an actual pre-expiry native refusal; not an exhaustion acceptance.");
                await Until(fullCooldownAfter);
                await WaitNativeProbeCooldown(skill);
                await readyOwner();
                var recovered = await SendAndObserve(checked((int)additional + 2), "natural-full-cooldown-recovery");
                attempts.Add(recovered);
                await save("repeat-exhaustion-recovered.json", recovered);
                Require(recovered.Receipt is { Accepted: true, Rejected: false, Actions: 1, Failures: 0, Cancellations: 0 }
                    && recovered.PendingCompletion is { Complete: true }
                    && recovered.CompleteActionAfter is { } recoveredAfter && Stopwatch.GetTimestamp() > recoveredAfter
                    && recovered.Frames.Count(IsThisAcceptedStart) == 1
                    && recovered.Cooldowns.Any(value => value.Tenths == reentry)
                    && Volatile.Read(ref dropped) == 0,
                    "Natural recovery did not begin a new actually admitted short-cooldown window.");
                // Keep complete Motion End in the final continuous observation without
                // placing it between the four window inputs or before the fifth request.
                var finalMotionEnd = attempts.Select(value => value.PendingCompletion?.MotionEndObservationAfter)
                    .OfType<long>().DefaultIfEmpty(Stopwatch.GetTimestamp()).Max();
                await Until(finalMotionEnd);
                outcome = "four-admitted/pre-expiry-fifth-refused/naturally-recovered/Map-reason-review-required";
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            { outcome = "unproven"; error = failure.ToString(); }
            var evidence = new RemainingRepeatExhaustionEvidence(error is null, outcome, attempts.ToArray(),
                additional, window, reentry, first, fifthSendMs, fifthResponseMs, naturalAfter,
                Volatile.Read(ref dropped), error);
            await save("repeat-exhaustion-result.json", evidence);
            return evidence;

            async Task<RemainingRepeatAttempt> SendAndObserve(int index, string phase)
            {
                Require(partyLearned.GetValueOrDefault(skill.SkillId) > 0 && PartyTargetAlive(targets[0])
                    && Volatile.Read(ref dropped) == 0, "Actual registration/target/observer prerequisites were lost.");
                var timing = sharedBossCastTiming.Value.Get(this, skill);
                var hex = Convert.ToHexString(new PacketWriter(CombatRequests.TargetedSkillMessage)
                    .U16(skill.SkillId).U32(targets[0]).U16(0).Build());
                // Persist intent before send; a timeout never authorizes replay.
                await save($"repeat-exhaustion-intent-{index:D2}.json", new { Phase = phase, PlannedHex = hex,
                    Boundary = "Intent is not evidence of a sent request. Actual input stamp is taken immediately before send." });
                var input = new RemainingNativeInput(phase, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, hex);
                await PartyWire.Send(Convert.FromHexString(hex));
                Volatile.Write(ref partyLastCastAt, input.At);
                await save($"repeat-exhaustion-request-{index:D2}.json", input);
                ShieldProbeFrame? accepted = null, action = null; long? completeAfter = null;
                RemainingRepeatPendingCompletion? pendingCompletion = null;
                var responseSeen = false;
                while (Stopwatch.GetElapsedTime(input.At).TotalMilliseconds < 5000)
                {
                    var local = captured.Where(frame => frame.At >= input.At).ToArray();
                    var start = local.FirstOrDefault(frame => frame.Opcode == SkillCastPackets.StartMessage
                        && Convert.FromHexString(frame.Hex) is { Length: 14 } packet
                        && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == skill.SkillId);
                    if (start is not null)
                    {
                        responseSeen = true;
                        var packet = Convert.FromHexString(start.Hex);
                        if (packet[12] == 0) break;
                        accepted = start;
                        action = local.FirstOrDefault(frame => PartyAction(Convert.FromHexString(frame.Hex)) is { } value
                            && value.Skill == skill.SkillId);
                        if (action is not null)
                        {
                            var nativeCuts = local.Where(frame => frame.At >= action.At
                                && WhipReadDamage(Convert.FromHexString(frame.Hex)) is { } result
                                && result.Channel == SkillResultPackets.Message && result.Source == Character.Id
                                && result.Skill == skill.SkillId && result.Target == targets[0] && result.Value > 0
                                && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).ToArray();
                            var capturedReceipt = CaptureNativeSkillInput(skill, targets[0], phase, input.At, input.Utc,
                                input.Hex, local, Stopwatch.GetTimestamp());
                            var resultTotal = capturedReceipt.ResultFrames.Where(result => result.Skill == skill.SkillId
                                && result.Target == targets[0] && result.Value > 0
                                && (result.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0)
                                .Sum(result => (long)result.Value);
                            var completeCuts = nativeCuts.Length == configuredCuts.Length
                                && capturedReceipt.ResultFrames.Count(result => result.Skill == skill.SkillId
                                    && result.Target == targets[0]) == configuredCuts.Length && resultTotal > 0
                                && capturedReceipt.TargetHpDelta == -resultTotal;
                            var configuredAfter = Add(action.At, configuredCuts[^1].Milliseconds + 25);
                            var globalAfter = Add(accepted.At, timing.CastGateMilliseconds + 25);
                            var lastNativeAt = nativeCuts.LastOrDefault()?.At;
                            pendingCompletion = new(configuredCuts.Length, nativeCuts.Length,
                                configuredCuts[^1].Milliseconds, configuredAfter, lastNativeAt, globalAfter,
                                Add(action.At, timing.EndMilliseconds + 25), completeCuts);
                            // Publication follows the real committed cut. Do not wait for the
                            // longer animation End after ordinary pending has already ended.
                            // 25ms is a local scheduler guard, never a product timing change.
                            completeAfter = completeCuts && lastNativeAt is { } actualLast
                                ? Math.Max(globalAfter, Math.Max(configuredAfter, Add(actualLast, 25))) : null;
                            if (completeAfter is { } completed && Stopwatch.GetTimestamp() > completed
                                && ReadCooldowns(local).Length > 0) break;
                        }
                    }
                    if (Volatile.Read(ref dropped) != 0) break;
                    await Task.Delay(5);
                }
                var ended = Stopwatch.GetTimestamp();
                var original = captured.Where(frame => frame.At >= input.At && frame.At <= ended).ToArray();
                var receipt = CaptureNativeSkillInput(skill, targets[0], phase, input.At, input.Utc, input.Hex, original, ended);
                // Missing responses and late earlier-cast result slices remain explicit originals.
                if (!responseSeen) receipt = receipt with { ObservationInterrupted = true };
                return new(index, phase, input, receipt, accepted, action, ReadCooldowns(original), timing, completeAfter, original)
                { PendingCompletion = pendingCompletion };
            }
            RemainingRepeatConfiguredCut[] ReadConfiguredCuts()
            {
                var resources = Resources();
                var definition = new ClientTargetedSkillCatalog(resources).Get(skill.SkillId,
                    partyLearned.GetValueOrDefault(skill.SkillId), out var reason)
                    ?? throw new InvalidDataException(reason);
                Require(!definition.IsActionlessSelfEffect && !definition.IsActionlessTargetCommand,
                    "Repeat pending probe needs a complete ordinary target cut schedule.");
                var body = (BinaryPrimitives.ReadUInt64LittleEndian(Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
                var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
                var model = new ClientModelActionCatalog(resources).Get(path).Definition
                    ?? throw new InvalidDataException("Repeat current model is unavailable.");
                Require(model.FindAction(checked((int)definition.AnimationSelector)) is not null,
                    "Repeat current model lacks the registered action.");
                var motion = new ClientMotionCatalog(resources).Get(model.Source.Prefix.ModelKey,
                    checked((int)definition.AnimationSelector)).Definition
                    ?? throw new InvalidDataException("Repeat current Motion is unavailable.");
                Require(motion.DeclaredKeyCount == motion.Keys.Count
                    && motion.Keys.All(key => float.IsFinite(key.TimeSeconds) && key.TimeSeconds >= 0),
                    "Repeat current Motion cut schedule is incomplete.");
                var hits = motion.Keys.Where(key => key.Name.Contains("hit", StringComparison.Ordinal))
                    .OrderBy(key => key.TimeSeconds).ToArray();
                Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var expanded, out reason)
                    && expanded.Count > 0, reason ?? "Repeat current public cut expansion is unavailable.");
                var result = expanded.Select((key, index) => new RemainingRepeatConfiguredCut(index,
                    checked(key.Tenths * 100), key.Name)).ToArray();
                Require(result.All(cut => cut.Milliseconds >= 0)
                    && result.Select(cut => cut.Milliseconds).SequenceEqual(result.Select(cut => cut.Milliseconds).Order()),
                    "Repeat ordinary configured cuts must have a complete monotonic source schedule.");
                return result;
            }
            RemainingRepeatNativeCooldown[] ReadCooldowns(IEnumerable<ShieldProbeFrame> original)
                => original.Where(frame => frame.Opcode == SkillCooldownPackets.UpdateMessage)
                    .Select(frame => (Frame: frame, Packet: Convert.FromHexString(frame.Hex)))
                    .Where(value => value.Packet.Length == 18
                        && BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(2)) == 1
                        && BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(4)) == 1
                        && BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(10)) == 1
                        && BinaryPrimitives.ReadUInt16LittleEndian(value.Packet.AsSpan(12)) == 1)
                    .Select(value => new RemainingRepeatNativeCooldown(
                        checked((ushort)BinaryPrimitives.ReadUInt32LittleEndian(value.Packet.AsSpan(14))),
                        BinaryPrimitives.ReadUInt32LittleEndian(value.Packet.AsSpan(6)), value.Frame))
                    .Where(value => value.Skill == skill.SkillId || value.Skill == skill.SpellGroup).ToArray();
            bool IsThisAcceptedStart(ShieldProbeFrame frame)
                => frame.Opcode == SkillCastPackets.StartMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 14 } packet
                    && BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)) == skill.SkillId && packet[12] != 0;
            static long Add(long stamp, double milliseconds)
                => checked(stamp + (long)Math.Ceiling(milliseconds * Stopwatch.Frequency / 1000d));
            async Task Until(long stamp)
            {
                var began = Stopwatch.GetTimestamp();
                while (Stopwatch.GetTimestamp() <= stamp)
                {
                    Require(Stopwatch.GetElapsedTime(began).TotalSeconds < 30 && Volatile.Read(ref dropped) == 0,
                        "Bounded actual cooldown/action wait unavailable.");
                    await Task.Delay(5);
                }
            }
        }
    }
}
