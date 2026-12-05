using System.Diagnostics;
using System.Globalization;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingResourceTailOptions(int ObserveMilliseconds, ushort? AfterTailSkill);
    private sealed record RemainingResourceTailSnapshot(long Timestamp, DateTimeOffset Utc,
        RemainingResourceState? Resource, IReadOnlyList<RemainingResourceEffect> Effects, long DroppedFrameCount);
    private sealed record RemainingResourceTailEvidence(RemainingTailEvidence Observation,
        RemainingResourceTailSnapshot? ResourceBefore, RemainingResourceTailSnapshot? ResourceAfter)
    {
        public string Outcome => Observation.Outcome;
        public string? Reason => Observation.Reason;
        public string Boundary => "Read-only tail of the same admitted positive resource sequence and actual wire. "
            + "Resource snapshots preserve the original packet timestamp; filtered Buff deadlines do not prove actual removal. "
            + "Inspect exact Add/Remove, source keys, HP and subsequent native input. Tail completion is not semantic acceptance.";
    }
    private sealed record RemainingResourceAfterTailEvidence(ushort Requested, string Outcome, string? Reason,
        RemainingResourceInputEvidence? Input)
    {
        public string Boundary => "One optional real positive resource input after a complete native tail. "
            + "It has its own current registration/resource qualification and evidence, is not replayed, "
            + "and does not change the original sequence or direct input coverage counts.";
    }

    private static RemainingResourceTailOptions ReadRemainingResourceTailOptions()
    {
        var raw = Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_TAIL_OBSERVE_MS");
        var milliseconds = string.IsNullOrEmpty(raw) ? 0 : int.Parse(raw, CultureInfo.InvariantCulture);
        Require(milliseconds is >= 0 and <= 90000, "Resource tail must be0(disabled) or1..90000ms.");
        var skillRaw = Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_AFTER_TAIL_SKILL");
        ushort? skill = null;
        if (!string.IsNullOrEmpty(skillRaw))
        {
            Require(ushort.TryParse(skillRaw, NumberStyles.None, CultureInfo.InvariantCulture, out var selected)
                && selected > 0, "Post-tail input requires one positive ushort skill.");
            skill = selected;
        }
        Require(skill is null || milliseconds > 0, "A post-tail resource input requires an enabled resource tail.");
        return new(milliseconds, skill);
    }

    private static bool IsAdmittedRemainingResourceTailInput(RemainingResourceSequenceStep expected,
        RemainingResourceInputEvidence actual)
        => !expected.NegativeProbe && expected.WaitCooldown && !actual.NegativeProbe
            && actual.Plan.Requested == expected.Skill && actual.Plan.CanSend && actual.Plan.ParentRegisteredValue > 0
            && actual.Error is null && actual.DroppedFrameCount == 0
            && actual.Receipt is { Accepted: true, Rejected: false, Actions: > 0, Failures: 0, Cancellations: 0 } receipt
            && receipt.Skill == actual.Plan.ExpectedExecutionSkill
            && actual.Inputs.Any(input => input.At == receipt.RequestSentTimestamp && input.Hex == receipt.RequestHex);

    private static RemainingResourceTailEvidence BlockedRemainingResourceTail(int milliseconds, string reason)
        => new(BlockedRemainingTail(milliseconds, reason) with { ResourceSequence = true }, null, null);

    private sealed partial class Role
    {
        private RemainingResourceTailSnapshot CaptureRemainingResourceTailSnapshot(RemainingResourceProbe probe)
            => new(Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, probe.Current(checked((uint)Character.ClassId)),
                probe.OwnEffects, probe.DroppedFrames);

        internal async Task<RemainingResourceTailEvidence> ObserveRemainingResourceTail(RemainingResourceProbe probe,
            RemainingResourceProbeOptions options, IReadOnlyList<RemainingResourceInputEvidence> completed,
            uint[] targets, int milliseconds)
        {
            Require(milliseconds is >= 1 and <= 90000 && options.Enabled && options.ResourceOnly
                && options.Sequence.Count > 0 && options.Sequence.All(step => !step.NegativeProbe && step.WaitCooldown),
                "Resource tail requires one explicit all-positive resource-only sequence.");
            if (!ReferenceEquals(probe.Owner, this) || !ReferenceEquals(probe.Wire, PartyWire))
                return BlockedRemainingResourceTail(milliseconds, "resource-probe-belongs-to-another-or-retired-wire");
            if (completed.Count != options.Sequence.Count || completed.Where((entry, index) =>
                    !IsAdmittedRemainingResourceTailInput(options.Sequence[index], entry)).Any())
                return BlockedRemainingResourceTail(milliseconds, "not-every-positive-resource-step-was-actually-admitted");
            if (probe.DroppedFrames != 0 || probe.Current(checked((uint)Character.ClassId)) is null)
                return BlockedRemainingResourceTail(milliseconds, "complete-native-resource-state-or-frame-history-unavailable");
            var before = CaptureRemainingResourceTailSnapshot(probe);
            var observation = await ObserveRemainingNativeTail(targets, milliseconds, () =>
                !ReferenceEquals(probe.Wire, PartyWire) ? "resource-probe-wire-changed-during-tail"
                    : probe.DroppedFrames != 0 ? "resource-probe-frame-history-dropped-during-tail" : null,
                resourceSequence: true);
            return new(observation, before, CaptureRemainingResourceTailSnapshot(probe));
        }

        internal bool CanSendRemainingResourceAfterTail(RemainingResourceProbe probe, RemainingResourceTailEvidence tail)
            => ReferenceEquals(probe.Owner, this) && ReferenceEquals(probe.Wire, PartyWire) && probe.DroppedFrames == 0
                && tail.Observation is { Outcome: "elapsed-native-observation-only", Reason: null,
                    StartedTimestamp: not null, EndedTimestamp: not null, Before: not null, After: not null,
                    DroppedFrameCount: 0 } observed
                && observed.ElapsedMilliseconds >= observed.RequestedMilliseconds
                && tail.ResourceBefore is { Resource: not null, DroppedFrameCount: 0 }
                && tail.ResourceAfter is { Resource: not null, DroppedFrameCount: 0 };

        internal async Task<RemainingResourceAfterTailEvidence> CastRemainingResourceAfterTail(RemainingResourceProbe probe,
            RemainingResourceTailEvidence tail, ushort requested, ClientSkillCatalog skills,
            ClientSpellVariableCatalog variables, ushort level, uint[] targets, string phase, int observeMilliseconds)
        {
            if (!CanSendRemainingResourceAfterTail(probe, tail))
                return new(requested, "blocked-incomplete-resource-tail", tail.Reason ?? "actual-native-tail-not-complete", null);
            try
            {
                var input = await CastRemainingResourceInput(probe, skills, variables, requested, level, targets,
                    phase, observeMilliseconds, negativeProbe: false, waitCooldown: true);
                return new(requested, IsAdmittedRemainingResourceTailInput(new(requested, false, true), input)
                    ? "post-tail-native-input-admitted-only" : input.Inputs.Count == 0
                        ? "blocked-post-tail-input-prerequisite" : "post-tail-native-input-not-admitted",
                    input.Error ?? (input.Inputs.Count == 0 ? input.Plan.Reason : null), input);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { return new(requested, "post-tail-native-input-error", error.ToString(), null); }
        }
    }
}
