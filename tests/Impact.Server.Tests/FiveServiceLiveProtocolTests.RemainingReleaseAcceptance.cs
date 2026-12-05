using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // Explicit opt-in. Historical probes keep their original input, timing and
    // diagnostic completion semantics when this variable is absent.
    private static bool RemainingReleaseAcceptanceEnabled =>
        Environment.GetEnvironmentVariable("HXSY_REMAINING_RELEASE_ACCEPTANCE") == "1";

    private sealed record RemainingReleaseBuffSource(uint Actor, uint Effect, uint SourceKey);
    private sealed record RemainingConcurrentMovement(uint Owner, ushort Skill, ushort Mode, ushort Speed,
        uint StartAction, uint EndAction, uint Visual, float Distance, IReadOnlyList<uint> EffectIds, string SpellSha256)
    {
        public string Policy => "current-single-instant-self-102-shape1-single-E/v1";
        public string Boundary => "S44113 contains an actor and action/resource, not a cast or skill ID. Exact Map actor/skill/cast correlation requires independent review.";
    }
    private sealed record RemainingReleaseContext(BossCastTiming Timing, ushort RankSource, ushort ActualRank,
        bool ActionlessSelfEffect, bool ActionlessTargetCommand, IReadOnlyList<uint> ExpectedRootEffects,
        IReadOnlyList<RemainingReleaseBuffSource> BuffSourcesBefore, int WindowBudgetMilliseconds)
    {
        // Exact current execution definition, independent of input SelfTarget.
        public uint? ExecutionTargetMode { get; init; }
        public bool? ExecutionIsSelfEffectCast { get; init; }
        public bool KeepingInput { get; init; }
        public byte? ExpectedKeepingStopReason { get; init; }
        public RemainingConcurrentMovement? ConcurrentMovement { get; init; }
    }
    private sealed record RemainingReleaseObservation(RemainingReleaseContext Context, long RequestAt,
        ShieldProbeFrame? Accepted, ShieldProbeFrame? Action, long? RequiredEndAt, long EndedAt,
        DateTimeOffset EndedUtc, bool WindowComplete, bool TimedOut, string Reason,
        IReadOnlyList<ShieldProbeFrame> ActionlessRootEffects, long DroppedFrames)
    {
        public IReadOnlyList<ShieldProbeFrame> AllActions { get; init; } = [];
        public RemainingNativeInput? KeepingStopRequest { get; init; }
        public ShieldProbeFrame? KeepingStopCompletion { get; init; }
        public bool KeepingStopCorrelated { get; init; }
        public bool RequiresIndependentKeepingReleaseCauseReview => KeepingStopCorrelated && Context.ExpectedKeepingStopReason == 0;
        public bool RequiresIndependentConcurrentMovementReview => Context.ConcurrentMovement is not null && Action?.Opcode == SceneEntityPackets.MoveMessage;
        public string Boundary => "One original native input and one continuous own-player observer. RequiredEndAt uses actual accepted preparation/global gate and the LAST actual action's complete current Motion last-hit/End, plus a 1500ms margin. Keeping requires its real StopKeeping input after action began and exactly one matching terminal frame after that input, with the current qualified bit36 reason10 or form/bit41 legacy reason0. Original cancellation counts remain untouched; legacy reason0 also needs independent exact Map release-cause review. S16863 field6 is target, not caster; S16863/S42606 own-player delivery supplies their source identity. Window completion is not damage, effect lifetime, official-formula or graphical acceptance. Actionless self proof is a newly installed exact current root/source; command-only or unresolved effects remain unproven.";
    }
    private sealed record RemainingReleaseAttempt(long Character, short Branch, ushort RequestedSkill,
        ushort ExecutionSkill, string Name, string InputKind, bool InputSent, bool Accepted,
        bool Rejected, int Failures, int Cancellations, int Actions, bool ActionlessEffectEstablished,
        bool CompleteWindow, bool ReleasePassed, string Status, IReadOnlyList<string> Reasons,
        PartyCastReceipt Receipt, RemainingReleaseObservation? Observation)
    {
        public int CorrelatedNormalKeepingStopCount { get; init; }
        public int UnexpectedCancellations { get; init; }
        public bool NativeExecutionCandidatePassed { get; init; }
        public bool NeedsIndependentReview { get; init; }
        public string EffectBoundary => "ReleasePassed concerns legal native execution and complete action observation; ambiguous legacy reason0 keeping remains a native execution candidate pending independent exact Map release-cause review. Miss is retained as a released result; damage, shared HP attribution, recovery, control, shield, resource consumption, summons and lifecycle semantics remain separate evidence.";
    }

    private static PlayerSkillDefinition[] MergeRemainingReleaseDefinitions(IEnumerable<PlayerSkillDefinition> definitions,
        IReadOnlyDictionary<ushort, ushort> learned, ClientSkillCatalog skills) => definitions
        .Concat(learned.Where(pair => pair.Value > 0).Select(pair => skills.GetByClientId(pair.Key))
            .OfType<PlayerSkillDefinition>()).DistinctBy(skill => skill.SkillId).OrderBy(skill => skill.SkillId).ToArray();

    private static RemainingReleaseAttempt DescribeRemainingRelease(long character, short branch,
        PlayerSkillDefinition skill, string inputKind, PartyCastReceipt receipt,
        RemainingReleaseObservation? observation)
    {
        var request = Convert.FromHexString(receipt.RequestHex);
        var requested = request.Length >= 4 ? BinaryPrimitives.ReadUInt16LittleEndian(request.AsSpan(2)) : skill.SkillId;
        var sent = request.Length >= 4 && Id(request) is CombatRequests.CenteredSkillMessage or CombatRequests.TargetedSkillMessage;
        var reasons = new List<string>();
        if (!sent) reasons.Add("original-request-identity-unavailable");
        if (observation?.Accepted is null) reasons.Add("exact-native-admission-not-established");
        if (receipt.Rejected) reasons.Add("native-request-rejected");
        if (receipt.Failures != 0) reasons.Add("native-failure-frames/" + receipt.Failures);
        // Legacy form keeping deliberately publishes reason0 when the real
        // StopKeeping input completes its final cut. Keep that raw count, but
        // separate only the one exact source-qualified terminal correlation.
        var normalKeepingStops = observation is { KeepingStopCorrelated: true, Context.ExpectedKeepingStopReason: 0 } ? 1 : 0;
        var unexpectedCancellations = receipt.Cancellations - normalKeepingStops;
        if (unexpectedCancellations != 0) reasons.Add("unexpected-native-cancellation-frames/" + unexpectedCancellations);
        var actionless = observation?.Context.Timing.Actionless == true;
        var effect = actionless && observation!.ActionlessRootEffects.Count > 0;
        if (actionless ? !effect : observation?.Action is null)
            reasons.Add(actionless ? "exact-actionless-effect-not-established" : "exact-native-action-not-established");
        if (observation is not { WindowComplete: true, TimedOut: false, DroppedFrames: 0 })
            reasons.Add("complete-current-action-window-not-established/" + (observation?.Reason ?? "not-observed"));
        if (receipt.ObservationInterrupted) reasons.Add("native-observation-interrupted");
        if (observation is not null && observation.Context.Timing.Skill != receipt.Skill)
            reasons.Add("actual-execution-differs-from-observed-timing");
        var nativeExecutionCandidatePassed = reasons.Count == 0;
        var independentKeeping = observation?.RequiresIndependentKeepingReleaseCauseReview == true;
        var independentMovement = observation?.RequiresIndependentConcurrentMovementReview == true;
        var independentSelectorPreparation = inputKind is "selector8-early-key-up" or "selector8-full-key-up";
        var independentPairedChoice = inputKind == "lance-paired-marker-choice";
        var independentResonanceChoice = inputKind == "resonance-ordered-note-choice";
        var independentReview = independentKeeping || independentMovement || independentSelectorPreparation || independentPairedChoice || independentResonanceChoice;
        if (independentPairedChoice) reasons.Add("independent-paired-marker-temporary-source-and-consumption-review-required");
        if (independentResonanceChoice) reasons.Add("independent-ordered-note-temporary-source-and-consumption-review-required");
        if (independentSelectorPreparation) reasons.Add("independent-selector8-source-resource-and-execution-review-required");
        if (independentKeeping) reasons.Add("independent-exact-map-keeping-release-cause-review-required");
        if (independentMovement) reasons.Add("independent-exact-map-concurrent-movement-cast-review-required");
        var passed = nativeExecutionCandidatePassed && !independentReview;
        var ownResults = receipt.ResultFrames.Where(result => result.Skill == receipt.Skill).ToArray();
        var miss = ownResults.Any(result => (result.Flags & SkillResultPackets.MissPresentation) != 0);
        var positive = ownResults.Any(result => result.Value > 0 && (result.Flags & SkillResultPackets.MissPresentation) == 0);
        var status = nativeExecutionCandidatePassed && independentSelectorPreparation ? "NativeReleaseObservedPendingIndependentSelectorPreparation"
            : nativeExecutionCandidatePassed && independentPairedChoice ? "NativeReleaseObservedPendingIndependentPairedChoice"
            : nativeExecutionCandidatePassed && independentResonanceChoice ? "NativeReleaseObservedPendingIndependentOrderedNoteChoice"
            : nativeExecutionCandidatePassed && independentMovement ? "NativeReleaseObservedPendingIndependentConcurrentMovement"
            : nativeExecutionCandidatePassed && independentKeeping ? "NativeReleaseObservedPendingIndependentKeepingCause"
            : !passed ? "ReleaseUnproven" : effect ? "ReleasedActionlessRootInstalled"
            : positive ? "ReleasedWithPositiveResult" : miss ? "ReleasedWithMiss" : "ReleasedActionObservedEffectsSeparate";
        return new(character, branch, requested, receipt.Skill, skill.Name, inputKind, sent,
            observation?.Accepted is not null, receipt.Rejected, receipt.Failures, receipt.Cancellations, receipt.Actions,
            effect, observation?.WindowComplete == true, passed, status, reasons, receipt, observation)
            { CorrelatedNormalKeepingStopCount = normalKeepingStops, UnexpectedCancellations = unexpectedCancellations,
                NativeExecutionCandidatePassed = nativeExecutionCandidatePassed, NeedsIndependentReview = independentReview };
    }

    private static Task SaveRemainingReleaseAcceptance(string directory,
        IReadOnlyDictionary<long, RemainingProfessionInputPlan[]> matrices,
        IReadOnlyList<RemainingReleaseAttempt> attempts, IReadOnlySet<long> confirmedReleases,
        IReadOnlyList<RemainingBookQueueControllerEvidence>? bookQueueControls = null,
        IReadOnlyList<RemainingLanceChoiceEvidence>? lanceChoices = null,
        IReadOnlyList<RemainingResonanceChoiceEvidence>? resonanceChoices = null)
    {
        var selectorPreparationOptions = ReadRemainingSelectorPreparationOptions();
        var rows = matrices.SelectMany(pair => pair.Value.Select(plan =>
        {
            // A chosen child never supplies a sent/admitted controller row.
            var own = attempts.Where(attempt => attempt.Character == pair.Key && attempt.RequestedSkill == plan.Skill).ToArray();
            var last = own.LastOrDefault();
            var children = plan.ControllerChoices.Count == 0 ? Array.Empty<RemainingReleaseAttempt>() : attempts.Where(attempt => attempt.Character == pair.Key
                && plan.ControllerChoices.Contains(attempt.RequestedSkill)).ToArray();
            var selectorPreparationPending = plan.Requested && selectorPreparationOptions.Enabled;
            var bookControl = bookQueueControls?.LastOrDefault(value => value.Character == pair.Key && value.Plan.Skill == plan.Skill);
            var pairedChoice = lanceChoices?.LastOrDefault(value => value.Character == pair.Key && value.RequestedChoice == plan.Skill);
            var resonanceChoice = resonanceChoices?.LastOrDefault(value => value.Character == pair.Key && value.RequestedChoice == plan.Skill);
            var status = selectorPreparationPending
                ? last is null ? "SelectorPreparationPendingNativeInput"
                    : last.NativeExecutionCandidatePassed ? "NativeReleaseObservedPendingIndependentSelectorPreparation"
                        : "SelectorPreparationUnprovenPendingIndependentReview"
                : !plan.Requested ? "NotRequested" : plan.PairedMarkerChoiceOnly
                    ? pairedChoice?.Status ?? "PairedMarkerChoicePendingTypedRoute" : plan.ResonanceChoiceOnly
                    ? resonanceChoice?.Status ?? "ResonanceChoicePendingTypedRoute" : plan.ResourceQueueControllerOnly
                    ? bookControl?.Status ?? "ResourceQueueControllerPendingTypedRoute"
                : plan.ChoiceControllerOnly ? "ControllerUseActualChildNotSent"
                : plan.RequiresDedicatedNativeRoute ? "RequiresDedicatedNativeRoute"
                : !plan.InputSupported ? "InputUnmapped" : last?.Status
                    ?? (plan.NativeRegisteredValue == 0 ? "NativePrerequisiteNotEstablished" : "NotTested");
            return new { Character = pair.Key, plan.Skill, plan.Name, plan.DefinitionClassMask,
                plan.RegistrationSourceCategory, plan.NativeRegisteredValue, plan.Requested,
                Eligible = plan.Requested && plan.InputSupported && plan.NativeRegisteredValue > 0,
                EligibleViaQualifiedTemporarySource = plan.Requested && plan.PairedMarkerChoiceOnly
                    && pairedChoice?.ExecutionQualification is not null || plan.Requested && plan.ResonanceChoiceOnly
                    && resonanceChoice?.ExecutionQualification is not null,
                plan.InputSupported, plan.RequiresDedicatedNativeRoute, plan.InputKind, plan.ChoiceControllerOnly,
                plan.ResourceQueueControllerOnly, plan.ControllerChoices,
                Status = status, PlanReason = plan.Reason,
                RequestedSkillId = plan.Skill, ExpectedExecutionSkillId = bookControl?.ExecutionDefinition?.SkillId ?? last?.ExecutionSkill,
                NativeRequestTargetActorId = last?.Receipt.NativeRequestTargetActorId,
                ObservationTargetActorId = last?.Receipt.ObservationTargetActorId,
                ObservationTargetKind = last?.Receipt.ObservationTargetKind,
                ActualInputKind = last?.InputKind,
                PreparationMode = selectorPreparationPending ? selectorPreparationOptions.Mode : null,
                InputSent = !plan.ChoiceControllerOnly && own.Any(attempt => attempt.InputSent),
                ReleasePassed = !selectorPreparationPending && !plan.ChoiceControllerOnly && last?.ReleasePassed == true && confirmedReleases.Contains(pair.Key),
                NativeExecutionPassedBeforeRelease = !plan.ChoiceControllerOnly && last?.NativeExecutionCandidatePassed == true,
                NeedsIndependentReview = selectorPreparationPending || plan.ResourceQueueControllerOnly
                    || plan.PairedMarkerChoiceOnly || plan.ResonanceChoiceOnly || last?.NeedsIndependentReview == true,
                ExactOwnerReleaseConfirmed = confirmedReleases.Contains(pair.Key), Attempts = own,
                ActualChildAttempts = children, ResourceQueueControllerEvidence = bookControl,
                PairedMarkerChoiceEvidence = pairedChoice, ResonanceChoiceEvidence = resonanceChoice };
        })).ToArray();
        return File.WriteAllTextAsync(Path.Combine(directory, "release-acceptance.json"), JsonSerializer.Serialize(new
        {
            Mode = "explicit-retained-character-dummy-release-acceptance", Rows = rows, Attempts = attempts,
            Boundary = "Per-skill native release evidence, not the historical Completed/receipt coverage flag. Eligible describes actual positive registration and an input mapping at planning time; each input rechecks it. Common/other-class definitions retain classification without inventing an origin. A controller has no sent input merely because its child executed. Final ReleasePassed additionally requires this batch's exact normal Confirmed owner release. Effects and unknown or unexecuted rows remain explicit."
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private sealed partial class Role
    {
        private NativeReceiptObservationScope? SelectRemainingReceiptObservationScope(RemainingReleaseContext? context,
            uint logicalTarget, IReadOnlyList<uint> hostileTargets)
        {
            if (context is null) return null; // Preserve historical callers.
            if (context is { ExecutionTargetMode: <= 3, ExecutionIsSelfEffectCast: false })
            {
                var hostile = hostileTargets.FirstOrDefault(actor => actor != 0 && actor != Character.Id);
                return hostile == 0
                    ? new(null, "current-centered-attack/no-hostile-observation-target")
                    : new(hostile, "current-centered-attack/first-planned-hostile");
            }
            return new(logicalTarget, "current-self-effect-or-selected-target");
        }

        internal RemainingReleaseContext PrepareRemainingReleaseContext(PlayerSkillDefinition skill, ushort? actualParent = null,
            bool keepingInput = false)
        {
            var rank = partyLearned.GetValueOrDefault(skill.SkillId);
            var rankSource = skill.SkillId;
            if (rank == 0 && actualParent is { } parent)
            { rank = partyLearned.GetValueOrDefault(parent); rankSource = parent; }
            Require(rank > 0, "Release timing requires this input's actual positive native registration or its already-qualified real resource parent.");
            var timing = sharedBossCastTiming.Value.Get(this, skill, actualParentRegisteredRank: rankSource == skill.SkillId ? null : rank);
            var definition = new ClientTargetedSkillCatalog(Resources()).Get(skill.SkillId, rank, out var reason)
                ?? throw new InvalidDataException(reason);
            var rawBudget = Environment.GetEnvironmentVariable("HXSY_REMAINING_RELEASE_WINDOW_BUDGET_MS");
            var budget = rawBudget is null ? 60000 : int.Parse(rawBudget, System.Globalization.CultureInfo.InvariantCulture);
            Require(budget is >= 5000 and <= 180000 && timing.SourceObservationMilliseconds < budget,
                "Complete current release timing does not fit the explicit 5000..180000ms observation budget.");
            return new(timing, rankSource, rank, definition.IsActionlessSelfEffect, definition.IsActionlessTargetCommand,
                definition.EffectIds.ToArray(), partyActiveBuffs.Keys.Select(key => new RemainingReleaseBuffSource(key.Actor,
                    key.Effect, key.SourceKey)).ToArray(), budget)
            {
                ExecutionTargetMode = definition.TargetMode,
                ExecutionIsSelfEffectCast = definition.IsSelfEffectCast,
                KeepingInput = keepingInput,
                ConcurrentMovement = DescribeRemainingConcurrentMovement(definition, timing, keepingInput),
                ExpectedKeepingStopReason = !keepingInput ? null
                    : (definition.DefinitionFlags & (1UL << 36)) != 0 ? (byte)10
                    : (definition.DefinitionFlags & (1UL << 41)) != 0 && definition.RawFields[34] is not ("" or "0") ? (byte)0 : null
            };
        }

        private RemainingConcurrentMovement? DescribeRemainingConcurrentMovement(CurrentTargetedSkillDefinition definition,
            BossCastTiming timing, bool keeping)
        {
            if (keeping || timing.Actionless || timing.PreparationMilliseconds != 0 || definition.AreaShapeMode != 1
                || definition.RawFields.Count != 87
                || definition.RawFields[ClientSpellFieldEvidence.ExecutionProjectileVisualIndex].Length != 0) return null;
            var programs = new CurrentSkillEffectCatalog(Resources()).Programs;
            var roots = definition.EffectIds.Select(id => (Id: id, Program: programs.Get(id).Program)).ToArray();
            if (roots.Any(root => root.Program is null || root.Program.Gaps.Count != 0)) return null;
            var moving = roots.Where(root => root.Program!.Movement.Count > 0).ToArray();
            var commands = moving.SelectMany(root => root.Program!.Movement).ToArray();
            if (commands is not [{ MoveCaster: true, Distance: not 0, Action: 102 } move]
                || definition.AnimationSelector != timing.Action
                || !ClientPlayerSkillMovementPresentationCatalog.TryGetSingleActionVisual(definition, out var visual, out _)) return null;
            return new(checked((uint)Character.Id), definition.SkillId, 106, move.Speed,
                timing.Action, uint.MaxValue, visual, move.Distance, moving.Select(root => root.Id).ToArray(), definition.SpellSha256);
        }

        private static bool IsRemainingConcurrentMovement(ShieldProbeFrame frame, RemainingConcurrentMovement expected)
        {
            if (frame.Opcode != SceneEntityPackets.MoveMessage) return false;
            var raw = Convert.FromHexString(frame.Hex);
            return raw.Length == 34 && BinaryPrimitives.ReadUInt16LittleEndian(raw) == SceneEntityPackets.MoveMessage
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(2)) == expected.Owner
                && BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(10)) == expected.Mode
                && BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(12)) == 0
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(18)) == expected.Speed
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(22)) == expected.StartAction
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(26)) == expected.EndAction
                && BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(30)) == expected.Visual;
        }

        internal async Task<RemainingReleaseObservation> ObserveRemainingReleaseWindow(RemainingReleaseContext context,
            RemainingNativeInput input, ushort requested, uint expectedContext, Func<IReadOnlyList<ShieldProbeFrame>> snapshot,
            Func<long> dropped, int minimumMilliseconds, RemainingNativeInput? keepingStopRequest = null)
        {
            ShieldProbeFrame? accepted = null, action = null;
            long? required = null; var complete = false; var timedOut = false;
            var reason = "native-admission-not-observed";
            var roots = new List<ShieldProbeFrame>();
            ShieldProbeFrame[] allActions = [];
            ShieldProbeFrame? keepingStopCompletion = null;
            var keepingStopCorrelated = false;
            var deadline = Add(input.At, context.WindowBudgetMilliseconds);
            var validKeepingStopRequest = keepingStopRequest is { } stopInput && stopInput.At > input.At
                && Convert.FromHexString(stopInput.Hex) is { Length: 2 } stopPacket
                && Id(stopPacket) == CombatRequests.StopKeepingMessage;
            while (true)
            {
                var now = Stopwatch.GetTimestamp();
                var original = snapshot().Where(frame => frame.At >= input.At).ToArray();
                if (dropped() != 0) { reason = "native-observer-overflow"; break; }
                if (now >= deadline) { timedOut = true; reason = "release-window-budget-exhausted/" + reason; break; }
                var starts = original.Where(frame => frame.Opcode == SkillCastPackets.StartMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 14 } packet
                    && (U16(packet, 2) == requested || U16(packet, 2) == context.Timing.Skill)
                    // Current typed InstantStart is prep0/context0. Only a
                    // positive preparing frame carries the target/self context.
                    && (U32(packet, 4) == 0 ? U32(packet, 8) == 0 : U32(packet, 8) == expectedContext))
                    .OrderBy(frame => frame.At).ToArray();
                accepted = starts.FirstOrDefault(frame => Convert.FromHexString(frame.Hex)[12] != 0);
                if (starts.Any(frame => Convert.FromHexString(frame.Hex)[12] == 0)
                    || original.Any(frame => frame.Opcode == RequestFailurePackets.FailureMessage))
                { reason = "native-request-rejected-or-failed"; break; }
                var stops = original.Where(frame => frame.Opcode == SkillCastPackets.CancellationMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 9 } packet
                    && U32(packet, 2) == Character.Id && (U16(packet, 6) == requested || U16(packet, 6) == context.Timing.Skill))
                    .OrderBy(frame => frame.At).ToArray();
                if (!context.KeepingInput && stops.Length != 0)
                { reason = "native-input-cancelled"; break; }
                if (context.KeepingInput && (!validKeepingStopRequest || context.ExpectedKeepingStopReason is null))
                { reason = "qualified-real-keeping-stop-request-not-established"; break; }
                if (accepted is not null)
                {
                    var actualPreparation = U32(Convert.FromHexString(accepted.Hex), 4);
                    if (actualPreparation * 100L != context.Timing.PreparationMilliseconds)
                    { reason = "accepted-preparation-differs-from-current-source"; break; }
                    var ordinaryActions = original.Where(frame => frame.At >= accepted.At
                        && PartyAction(Convert.FromHexString(frame.Hex)) is { } value && value.Skill == context.Timing.Skill)
                        .OrderBy(frame => frame.At).ToArray();
                    if (ordinaryActions.Select(frame => PartyAction(Convert.FromHexString(frame.Hex))!.Value.Cast).Distinct().Count() > 1)
                    { reason = "multiple-native-casts-in-one-input-window"; break; }
                    if (context.ConcurrentMovement is { } movement)
                    {
                        allActions = original.Where(frame => frame.At >= accepted.At && IsRemainingConcurrentMovement(frame, movement))
                            .OrderBy(frame => frame.At).ToArray();
                        if (ordinaryActions.Length != 0 || allActions.Length > 1)
                        { reason = "concurrent-movement-action-duplicated-or-mixed-with-ordinary-action"; break; }
                    }
                    else allActions = ordinaryActions;
                    action = allActions.LastOrDefault();
                    if (context.KeepingInput)
                    {
                        var stopAt = keepingStopRequest!.At;
                        if (stops.Any(frame => frame.At < stopAt || Convert.FromHexString(frame.Hex)[8] != context.ExpectedKeepingStopReason))
                        { reason = "unexpected-keeping-cancellation-or-terminal-reason"; break; }
                        if (stops.Length > 1)
                        { reason = "multiple-keeping-terminal-frames"; break; }
                        keepingStopCompletion = stops.SingleOrDefault();
                        keepingStopCorrelated = keepingStopCompletion is not null && allActions.Length > 0
                            && allActions[0].At < stopAt && action!.At <= keepingStopCompletion.At;
                        if (keepingStopCompletion is not null && !keepingStopCorrelated)
                        { reason = "keeping-terminal-not-correlated-with-started-action-and-real-stop"; break; }
                    }
                    roots = original.Where(frame => frame.At >= accepted.At
                        && PartyBuff(Convert.FromHexString(frame.Hex), 0) is { Opcode: BuffPackets.AddMessage } buff
                        && context.ActionlessSelfEffect && buff.Actor == Character.Id && buff.SourceKey != 0
                        && context.ExpectedRootEffects.Contains(buff.Effect)
                        && !context.BuffSourcesBefore.Contains(new(buff.Actor, buff.Effect, buff.SourceKey))).ToList();
                    if (context.Timing.Actionless || action is not null)
                    {
                        required = Math.Max(Add(input.At, minimumMilliseconds), Add(accepted.At,
                            actualPreparation * 100d + context.Timing.CastGateMilliseconds + 1500));
                        if (action is not null) required = Math.Max(required.Value, Add(action.At,
                            Math.Max(context.Timing.LastHitMilliseconds, context.Timing.EndMilliseconds) + 1500));
                        if (keepingStopCompletion is not null) required = Math.Max(required.Value, Add(keepingStopCompletion.At, 1500));
                        if (now > required && (!context.KeepingInput || keepingStopCorrelated))
                        {
                            complete = true;
                            reason = context.Timing.Actionless && roots.Count == 0
                                ? "complete-window-actionless-effect-unproven" : "complete-native-current-action-window";
                            break;
                        }
                    }
                    reason = context.KeepingInput && !keepingStopCorrelated ? "native-keeping-stop-completion-not-yet-observed"
                        : context.Timing.Actionless ? "awaiting-current-gate-window" : "native-action-or-full-end-not-yet-observed";
                }
                await Task.Delay(20);
            }
            return new(context, input.At, accepted, action, required, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow,
                complete, timedOut, reason, roots, dropped())
                { AllActions = allActions, KeepingStopRequest = keepingStopRequest,
                    KeepingStopCompletion = keepingStopCompletion, KeepingStopCorrelated = keepingStopCorrelated };

            static ushort U16(byte[] packet, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset));
            static uint U32(byte[] packet, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(offset));
            static long Add(long at, double milliseconds) => checked(at + (long)Math.Ceiling(milliseconds * Stopwatch.Frequency / 1000d));
        }
    }
}
