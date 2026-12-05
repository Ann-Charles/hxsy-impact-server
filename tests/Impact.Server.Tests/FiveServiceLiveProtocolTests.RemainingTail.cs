using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingTailTarget(uint Actor, long? Hp, long? MaximumHp);
    private sealed record RemainingTailState(long Timestamp, DateTimeOffset Utc, CasterNativeState Caster,
        BossHealth Health, IReadOnlyList<RemainingTailTarget> Targets,
        IReadOnlyList<KeyValuePair<ushort, ushort>> ActualRegistration);
    private sealed record RemainingTailFrame(long Timestamp, DateTimeOffset Utc, ushort Opcode, string Hex);
    private sealed record RemainingTailEvidence(int RequestedMilliseconds, string Outcome, string? Reason,
        long? StartedTimestamp, DateTimeOffset? StartedUtc, long? EndedTimestamp, DateTimeOffset? EndedUtc,
        double ElapsedMilliseconds, RemainingTailState? Before, RemainingTailState? After,
        long ObservedFrameCount, long DroppedFrameCount, IReadOnlyDictionary<ushort, long> OpcodeCounts,
        IReadOnlyList<RemainingTailFrame> Frames)
    {
        [JsonIgnore] internal bool ResourceSequence { get; init; }
        public string Boundary => (ResourceSequence
            ? "Same retained Role native wire after every admitted positive resource input. "
            : "Same retained Role native wire after every ordered input. ") + "No skills, registration, "
            + "resources or scene state are written or replayed. Snapshots retain their own capture times and are not "
            + "an atomic server view. Advertised expiry, elapsed time and tail completion do not prove actual removal, "
            + "damage or prior input success; inspect exact native frames, source keys and HP separately.";
    }

    private static int ReadRemainingTailMilliseconds()
    {
        var raw = Environment.GetEnvironmentVariable("HXSY_REMAINING_TAIL_OBSERVE_MS");
        var milliseconds = string.IsNullOrEmpty(raw) ? 0 : int.Parse(raw, CultureInfo.InvariantCulture);
        Require(milliseconds is >= 0 and <= 90000, "Remaining tail observation must be0(disabled) or1..90000ms.");
        return milliseconds;
    }

    private static bool IsSingleRemainingParentChildSequence(RemainingOrderedInputPlan sequence)
        => sequence.Steps.Count >= 2 && sequence.Steps[0].Index == 0
            && sequence.Steps[0].ControllerStepIndex is null
            && sequence.ControllerGraphs.Any(graph => graph.Controller == sequence.Steps[0].Skill && graph.Qualified)
            && sequence.Steps.Skip(1).All(step => step.ControllerStepIndex is int parent && parent >= 0
                && parent < step.Index && step.GrantController == sequence.Steps[parent].Skill);

    private static RemainingTailEvidence BlockedRemainingTail(int milliseconds, string reason)
        => new(milliseconds, "not-started-prior-sequence-incomplete", reason, null, null, null, null,
            0, null, null, 0, 0, new Dictionary<ushort, long>(), []);

    private static bool IsAdmittedRemainingTailInput(RemainingOrderedInputEvidence entry)
        => entry.DroppedRegistrationFrames == 0 && entry.Reason is null
            && entry.NativeInput is { Error: null, Receipt: { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 } } input
            && input.Inputs.Any(value => value.Phase.EndsWith("/actual-input", StringComparison.Ordinal));

    private sealed partial class Role
    {
        private RemainingTailState CaptureRemainingTailState(uint[] targets)
        {
            var timestamp = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
            return new(timestamp, utc, CaptureCasterNative(), CaptureBossHealth(), targets.Select(actor =>
                new RemainingTailTarget(actor, partyTargetHp.TryGetValue(actor, out var hp) ? hp : null,
                    partyTargetMaxHp.TryGetValue(actor, out var maximum) ? maximum : null)).ToArray(),
                partyLearned.OrderBy(pair => pair.Key).ToArray());
        }

        internal async Task<RemainingTailEvidence> ObserveRemainingTail(RemainingOrderedInputPlan sequence,
            IReadOnlyList<RemainingOrderedInputEvidence> completed, uint[] targets, int milliseconds)
        {
            Require(milliseconds is >= 1 and <= 90000 && IsSingleRemainingParentChildSequence(sequence),
                "Tail observation requires one complete current ordered parent/child plan.");
            if (completed.Count != sequence.Steps.Count || completed.Where((entry, index) => entry.Step != sequence.Steps[index]
                || !IsAdmittedRemainingTailInput(entry)
                || index > 0 && (entry.PositiveRegistration is null || entry.RegisteredBeforeInput == 0)).Any())
                return BlockedRemainingTail(milliseconds, "not-every-planned-parent-and-child-was-actually-admitted-with-positive-registration");

            return await ObserveRemainingNativeTail(targets, milliseconds);
        }

        private async Task<RemainingTailEvidence> ObserveRemainingNativeTail(uint[] targets, int milliseconds,
            Func<string?>? additionalIncompleteReason = null, bool resourceSequence = false)
        {
            const int maximumFrames = 16384;
            var wire = PartyWire;
            var gate = new object();
            var frames = new List<RemainingTailFrame>();
            var counts = new Dictionary<ushort, long>();
            long observed = 0, dropped = 0;
            var active = true;
            var started = Stopwatch.GetTimestamp(); var startedUtc = DateTimeOffset.UtcNow;
            using var cancellation = new CancellationTokenSource();
            using var observation = wire.Observe(packet =>
            {
                lock (gate)
                {
                    if (!active) return false;
                    var opcode = Id(packet); observed++;
                    counts[opcode] = counts.GetValueOrDefault(opcode) + 1;
                    if (frames.Count < maximumFrames)
                        frames.Add(new(Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, opcode, Convert.ToHexString(packet)));
                    else dropped++;
                }
                // Global Role observers continue updating the same native
                // state. This observer neither consumes replies nor sends.
                return false;
            }, 1);
            // With accept=false this read can only finish on wire completion
            // or cancellation; a disconnected quiet window cannot look complete.
            var closed = observation.ReadAsync(cancellation.Token).AsTask();
            RemainingTailState? before = null;
            string? reason = null;
            try
            {
                before = CaptureRemainingTailState(targets);
                while (Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds)
                {
                    if (!ReferenceEquals(wire, PartyWire)) { reason = "actual-zone-wire-changed-during-tail"; break; }
                    reason ??= additionalIncompleteReason?.Invoke();
                    lock (gate)
                        if (dropped != 0 || counts.GetValueOrDefault(RequestFailurePackets.FailureMessage) != 0)
                            reason = dropped != 0 ? "tail-native-frame-budget-exceeded" : "actual-native-failure-frame-during-tail";
                    if (reason is not null || closed.IsCompleted) break;
                    var remaining = milliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    if (remaining > 0) await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(Math.Min(500, remaining))));
                }
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            { reason = "tail-native-state-observation-failed: " + failure.Message; }
            if (closed.IsCompleted)
            {
                try { _ = await closed; reason ??= "native-wire-ended-during-tail"; }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                { reason ??= "native-wire-ended-during-tail: " + failure.Message; }
            }
            long ended; DateTimeOffset endedUtc;
            RemainingTailFrame[] captured; Dictionary<ushort, long> opcodeCounts;
            long observedCount, droppedCount;
            lock (gate)
            {
                active = false;
                ended = Stopwatch.GetTimestamp(); endedUtc = DateTimeOffset.UtcNow;
                captured = frames.ToArray(); opcodeCounts = new(counts);
                observedCount = observed; droppedCount = dropped;
                if (droppedCount != 0) reason ??= "tail-native-frame-budget-exceeded";
                if (opcodeCounts.GetValueOrDefault(RequestFailurePackets.FailureMessage) != 0)
                    reason ??= "actual-native-failure-frame-during-tail";
            }
            RemainingTailState? after = null;
            reason ??= additionalIncompleteReason?.Invoke();
            try { after = CaptureRemainingTailState(targets); }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            { reason ??= "tail-final-native-state-capture-failed: " + failure.Message; }
            cancellation.Cancel();
            try { _ = await closed; }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            { reason ??= "native-wire-ended-during-tail: " + failure.Message; }
            return new(milliseconds, reason is null ? "elapsed-native-observation-only" : "incomplete-native-observation",
                reason, started, startedUtc, ended, endedUtc, Stopwatch.GetElapsedTime(started, ended).TotalMilliseconds,
                before, after, observedCount, droppedCount, opcodeCounts, captured) { ResourceSequence = resourceSequence };
        }
    }
}
