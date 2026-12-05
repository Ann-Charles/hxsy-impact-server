using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingOrderedInputToken(ushort Skill, bool ExpandGrants);
    private sealed record RemainingOrderedInputOptions(bool SequenceOnly, int RegistrationWaitMilliseconds,
        IReadOnlyList<RemainingOrderedInputToken> Tokens);
    private sealed record RemainingTemporaryGrantPath(ushort Skill, uint[] EffectPath, string Kind);
    private sealed record RemainingTemporaryGrantGraphGap(uint Effect, IReadOnlyList<string> Gaps);
    private sealed record RemainingTemporaryGrantGraph(ushort Controller, bool Qualified, string Reason,
        IReadOnlyList<uint> Roots, IReadOnlyList<RemainingTemporaryGrantPath> Grants,
        IReadOnlyList<RemainingTemporaryGrantGraphGap> RuntimeGaps)
    {
        public string Boundary => "Qualified here means a mapped current Catalog Once/self-child grant relation, never full runtime qualification. All encountered runtime gaps are retained; conditional branches are not assumed active. End, periodic, event and external-target grants are not used. Parent admission and actual positive registration after its real request remain mandatory.";
    }
    private sealed record RemainingOrderedInputStep(int Index, ushort Skill, ushort? GrantController,
        int? ControllerStepIndex, bool ExpandedFromCatalog);
    private sealed record RemainingOrderedInputPlan(IReadOnlyList<RemainingOrderedInputStep> Steps,
        IReadOnlyList<RemainingTemporaryGrantGraph> ControllerGraphs);
    private sealed record RemainingOrderedRegistration(ushort Skill, ushort Value, ShieldProbeFrame Frame);
    private sealed record RemainingOrderedInputEvidence(RemainingOrderedInputStep Step, string Outcome,
        string? Reason, ushort RegisteredBeforeWait, ushort RegisteredBeforeInput,
        RemainingOrderedRegistration? PositiveRegistration, RemainingProfessionInputEvidence? NativeInput,
        IReadOnlyList<ShieldProbeFrame> RegistrationFrames, long DroppedRegistrationFrames)
    {
        public string Boundary => "Ordered real inputs with actual registration and original frames only. Sending, admission, registration and gameplay results remain separate. No learned set, resource, source instance or party state is fabricated.";
    }

    private static RemainingOrderedInputOptions ReadRemainingOrderedInputOptions()
    {
        var raw = Environment.GetEnvironmentVariable("HXSY_REMAINING_INPUT_SEQUENCE") ?? "";
        var only = Environment.GetEnvironmentVariable("HXSY_REMAINING_INPUT_SEQUENCE_ONLY") == "1";
        var waitRaw = Environment.GetEnvironmentVariable("HXSY_REMAINING_INPUT_REGISTRATION_WAIT_MS");
        var wait = waitRaw is null ? 5000 : int.Parse(waitRaw, CultureInfo.InvariantCulture);
        Require(wait is >= 100 and <= 15000, "Ordered registration wait must be bounded to100..15000ms.");
        var tokens = raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(token =>
            {
                var expand = token.EndsWith(":grants", StringComparison.Ordinal);
                var id = expand ? token[..^7] : token;
                Require(ushort.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var skill) && skill > 0,
                    "Invalid ordered native input token/" + token);
                return new RemainingOrderedInputToken(skill, expand);
            }).ToArray();
        Require(tokens.Length <= 36 && (!only || tokens.Length > 0),
            "An ordered-only batch requires an explicit bounded native input sequence.");
        return new(only, wait, tokens);
    }

    private static RemainingOrderedInputPlan PlanRemainingOrderedInputs(RemainingOrderedInputOptions options,
        ClientSkillCatalog skills, ClientCombatEffectProgramCatalog programs, uint mask)
    {
        var steps = new List<RemainingOrderedInputStep>();
        var graphs = new Dictionary<ushort, RemainingTemporaryGrantGraph>();
        var providers = new Dictionary<ushort, (ushort Controller, int Index)>();
        foreach (var token in options.Tokens)
        {
            var graph = Graph(token.Skill);
            Add(token.Skill, false);
            if (token.ExpandGrants)
            {
                // An unqualified controller is retained as a blocked step and
                // diagnostic graph, rather than disappearing from coverage.
                if (!graph.Qualified) continue;
                foreach (var child in graph.Grants.Select(grant => grant.Skill).Distinct().Order()) Add(child, true);
            }
            if (steps.Count > 72) throw new InvalidDataException("Ordered expanded native input sequence exceeds72steps.");

            int Add(ushort id, bool expanded)
            {
                var dependency = providers.TryGetValue(id, out var parent) ? parent : ((ushort Controller, int Index)?)null;
                var at = steps.Count;
                steps.Add(new(at, id, dependency?.Controller, dependency?.Index, expanded));
                var ownGraph = Graph(id);
                if (ownGraph.Qualified)
                    foreach (var grant in ownGraph.Grants) providers[grant.Skill] = (id, at);
                return at;
            }
        }
        return new(steps.ToArray(), graphs.Values.ToArray());

        RemainingTemporaryGrantGraph Graph(ushort id)
        {
            if (graphs.TryGetValue(id, out var cached)) return cached;
            var roots = new List<uint>(); var grants = new List<RemainingTemporaryGrantPath>();
            var runtimeGaps = new List<RemainingTemporaryGrantGraphGap>();
            var visitedNodes = 0;
            string? error = null;
            try
            {
                var skill = skills.GetByClientId(id);
                if (skill is null || skill.ClassMask != mask || skill.Source?.RawFields is not { Count: 87 } fields
                    || skill.Targeting?.TargetMode != 1 || fields[63] != "100"
                    || !int.TryParse(fields[64], NumberStyles.None, CultureInfo.InvariantCulture, out var duration)
                    || duration is < 1 or > short.MaxValue || fields[62].Length == 0)
                    error = "not-a-current-finite-self-controller-shape";
                else
                {
                    foreach (var rawRoot in fields[62].Split(';'))
                    {
                        if (!uint.TryParse(rawRoot, NumberStyles.None, CultureInfo.InvariantCulture, out var root)
                            || root == 0 || roots.Contains(root)) throw new InvalidDataException("controller-root-list-unqualified");
                        roots.Add(root);
                        Visit(root, []);
                    }
                    if (grants.Count == 0) error = "no-supported-once-self-temporary-grant-path";
                }
            }
            catch (Exception failure) when (failure is InvalidDataException or FormatException or OverflowException)
            { error = failure.Message; }
            return graphs[id] = new(id, error is null, error ?? "current-typed-once-self-grant-relations/runtime-qualification-separate",
                roots.ToArray(), grants.ToArray(), runtimeGaps.ToArray());

            void Visit(uint effect, uint[] parentPath)
            {
                if (parentPath.Contains(effect) || parentPath.Length >= 12 || ++visitedNodes > 128 || grants.Count > 64)
                    throw new InvalidDataException("controller-grant-graph-cycle-or-bound/" + effect);
                var path = parentPath.Append(effect).ToArray();
                var lookup = programs.Get(effect);
                var program = lookup.Program ?? throw new InvalidDataException("controller-effect-unavailable/" + effect + "/" + lookup.Reason);
                // A suppressed conditional sibling can legitimately retain an
                // unsupported command. This harness derives only successfully
                // decoded grant relations; the real server must admit the full
                // parent graph, and a real positive registration must follow.
                if (program.Gaps.Count != 0) runtimeGaps.Add(new(effect, program.Gaps));
                foreach (var grant in program.GrantedSkills) grants.Add(new(grant, path, "temporary-grant"));
                foreach (var swap in program.SwappedSkills) grants.Add(new(swap.Value, path, "temporary-replacement-from/" + swap.Key));
                foreach (var grant in program.LimitedSkillGrants) grants.Add(new(grant.SkillId, path, "limited-grant/" + grant.Uses));
                foreach (var command in program.Once)
                    switch (command)
                    {
                        case CandidateEffectConditionalChildrenCommand conditional:
                            foreach (var childId in conditional.ChildIds) Visit(childId, path);
                            break;
                        case CandidateEffectChildCommand { Probability: 100, RandomChoice: false, SwapParticipants: false } ordinary:
                            foreach (var childId in ordinary.ChildIds) Visit(childId, path);
                            break;
                        case CandidateEffectTargetChildCommand { TargetMode: 1 or 6 or 13, InclusiveProbability: 100 } child:
                            Visit(child.ChildId, path);
                            break;
                    }
            }
        }
    }

    private sealed class RemainingOrderedRegistrationProbe : IDisposable
    {
        private const int MaximumFrames = 2048;
        private readonly ConcurrentQueue<ShieldProbeFrame> frames = new();
        private readonly IDisposable observation;
        private long dropped;
        internal RemainingOrderedRegistrationProbe(Native wire)
        {
            observation = wire.Observe(packet =>
            {
                if (Id(packet) is PlayerSkillRegistrationPackets.Message or PlayerSkillRegistrationPackets.ValuesMessage
                    or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.LearnedSetMessage)
                {
                    if (frames.Count < MaximumFrames) frames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    else Interlocked.Increment(ref dropped);
                }
                return false;
            }, 1);
        }
        internal IReadOnlyList<ShieldProbeFrame> Frames => frames.ToArray();
        internal long Dropped => Interlocked.Read(ref dropped);
        internal RemainingOrderedRegistration? Positive(ushort skill, long after)
        {
            foreach (var frame in frames.Where(frame => frame.At >= after))
            {
                var packet = Convert.FromHexString(frame.Hex);
                if (frame.Opcode == PlayerSkillRegistrationPackets.Message && packet.Length == 12
                    && U16(2) == skill && U16(6) > 0) return new(skill, U16(6), frame);
                if (frame.Opcode == PlayerSkillRegistrationPackets.ReplacementMessage && packet.Length == 12
                    && U16(4) == skill && U16(10) > 0) return new(skill, U16(10), frame);
                if (frame.Opcode == PlayerSkillRegistrationPackets.ValuesMessage && packet.Length >= 4)
                {
                    var count = U16(2);
                    if (packet.Length == 4 + count * 4)
                        for (var i = 0; i < count; i++)
                            if (U16(4 + i * 4) == skill && U16(6 + i * 4) > 0) return new(skill, U16(6 + i * 4), frame);
                }
                if (frame.Opcode == PlayerSkillRegistrationPackets.LearnedSetMessage && packet.Length >= 8)
                {
                    var count = U16(6);
                    if (packet.Length >= 8 + count * 6)
                        for (var i = 0; i < count; i++)
                            if (U16(8 + i * 6) == skill && U16(10 + i * 6) > 0) return new(skill, U16(10 + i * 6), frame);
                }
                ushort U16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset));
            }
            return null;
        }
        public void Dispose() => observation.Dispose();
    }

    private sealed partial class Role
    {
        internal RemainingOrderedRegistrationProbe ObserveRemainingOrderedRegistrations() => new(PartyWire);

        internal async Task<RemainingOrderedInputEvidence> CastRemainingOrderedInput(RemainingOrderedInputStep step,
            RemainingProfessionInputPlan? plan, RemainingOrderedRegistrationProbe probe,
            IReadOnlyDictionary<int, RemainingOrderedInputEvidence> completed, RemainingOrderedInputOptions options,
            RemainingOrderedInputPlan sequence, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            uint[] targets, string phase, int milliseconds, int starballPoints, ushort actualLevel,
            RemainingResourceProbe? resourceProbe = null)
        {
            var before = partyLearned.GetValueOrDefault(step.Skill);
            RemainingOrderedRegistration? positive = null;
            RemainingProfessionInputEvidence? input = null;
            string outcome = "SkippedOrderedPrerequisite"; string? reason = null;
            if (probe.Dropped != 0) reason = "registration-observer-overflow";
            else if (plan is not { Requested: true, InputSupported: true }) reason = plan?.Reason ?? "current-input-plan-unavailable";
            else if (options.Tokens.Any(token => token.Skill == step.Skill && token.ExpandGrants)
                && sequence.ControllerGraphs.First(graph => graph.Controller == step.Skill) is { Qualified: false } graph)
                reason = graph.Reason;
            else if (step.ControllerStepIndex is { } parentIndex)
            {
                if (!completed.TryGetValue(parentIndex, out var parent)
                    || parent.NativeInput is not { Receipt: { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 }, Error: null } parentInput)
                    reason = "earlier-real-controller-input-not-admitted";
                else
                {
                    var request = parentInput.Inputs.FirstOrDefault(value => value.Phase.EndsWith("/actual-input", StringComparison.Ordinal));
                    if (request is null) reason = "earlier-real-controller-request-timestamp-unavailable";
                    else
                    {
                        var began = Stopwatch.GetTimestamp();
                        while (Stopwatch.GetElapsedTime(began).TotalMilliseconds < options.RegistrationWaitMilliseconds)
                        {
                            positive = probe.Positive(step.Skill, request.At);
                            if ((positive is not null && partyLearned.GetValueOrDefault(step.Skill) > 0) || probe.Dropped != 0) break;
                            await Task.Delay(20);
                        }
                        if (probe.Dropped != 0) reason = "registration-observer-overflow";
                        else if (positive is null || partyLearned.GetValueOrDefault(step.Skill) == 0)
                            reason = "no-current-positive-native-registration-after-real-controller-request";
                    }
                }
            }
            if (reason is null && partyLearned.GetValueOrDefault(step.Skill) == 0) reason = "actual-positive-native-registration-absent";
            var current = partyLearned.GetValueOrDefault(step.Skill);
            if (reason is null)
            {
                var skill = skills.GetByClientId(step.Skill);
                if (skill is null) reason = "current-player-input-definition-unavailable";
                else
                {
                    input = await CastRemainingProfessionInput(skill, plan!, targets, phase + "/step" + step.Index,
                        milliseconds, skills, variables, starballPoints,
                        orderedResourceProbe: resourceProbe,
                        orderedResourceActualLevel: resourceProbe is null ? null : actualLevel);
                    outcome = input.Outcome;
                    reason = input.Error;
                }
            }
            return new(step, outcome, reason, before, current, positive, input, probe.Frames, probe.Dropped);
        }
    }
}
