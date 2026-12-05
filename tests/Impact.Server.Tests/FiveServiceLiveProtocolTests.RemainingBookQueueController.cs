using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingBookQueueQualification(ushort Controller, ushort ActualRank,
        ushort ActualQueueTail, BookNativeState BeforeDispatch)
    {
        public bool NoPersistentRegistrationAdded => true;
        public string Boundary => "The already registered current resource controller supplies temporary qualification only for this exact observed queue tail. No learned key, resource value, action duration or effect is supplied.";
    }
    private sealed record RemainingBookQueueControllerSource(ushort Skill, ushort ActualRegisteredRank,
        PlayerSkillDefinition Definition, IReadOnlyList<ShieldProbeFrame> NativeRegistrationFrames);
    private sealed record RemainingBookQueuePreparation(BookNativeState Before,
        PlayerSkillDefinition GeneratorDefinition, ClientSpellVariableData GeneratorVariables,
        RemainingProfessionInputEvidence NativeInput, BookNativeState? After);
    private sealed record RemainingBookQueueControllerEvidence(long Character, short Branch, object Profile,
        RemainingProfessionInputPlan Plan, RemainingBookQueueControllerSource Controller,
        CurrentBookVoidDefinition GenerationDefinition, BookNativeState? InitialState,
        IReadOnlyList<RemainingBookQueuePreparation> Preparations, BookNativeState? BeforeDispatch,
        PlayerSkillDefinition? ExecutionDefinition, RemainingBookQueueQualification? ExecutionQualification,
        RemainingProfessionInputEvidence? ExecutionInput, BookNativeState? After,
        bool ExactTailConsumed, string Status, string? Reason)
    {
        public string Kind => "remaining-book-resource-queue-controller";
        public bool NeedsIndependentReview => true;
        public bool ReleasePassed => false;
        public string Boundary => "A controller is resolved to the latest actual S37227 queue tail before native dispatch. Natural selector2 preparation and the one real child input retain separate complete observations. This typed evidence grants no ordinary controller release verdict; exact normal Confirmed owner release and independent resource-control review remain required. Current equal logical-family generation is a local candidate, not an official probability formula or GUI acceptance.";
    }

    private static bool IsExactRemainingBookTailConsumption(BookNativeState before, BookNativeState? after)
        => before.Queue.Count > 0 && after is not null && after.Sequence > before.Sequence
            && after.ObservedTimestamp > before.ObservedTimestamp && after.Energy == before.Energy
            && after.Queue.SequenceEqual(before.Queue.Take(before.Queue.Count - 1));

    private sealed partial class Role
    {
        private readonly ConcurrentQueue<ShieldProbeFrame> remainingBookRegistrationFrames = new();

        internal void ObserveRemainingBookControllerRegistration(byte[] packet)
        {
            if (Id(packet) is PlayerSkillRegistrationPackets.ValuesMessage or PlayerSkillRegistrationPackets.Message
                or PlayerSkillRegistrationPackets.ReplacementMessage or PlayerSkillRegistrationPackets.LearnedSetMessage)
                remainingBookRegistrationFrames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
        }

        private void RequireRemainingBookQueueQualification(PlayerSkillDefinition skill,
            RemainingBookQueueQualification qualification, ClientSpellVariableCatalog variables)
        {
            Require(RemainingReleaseAcceptanceEnabled && variables.BookVoid.Definition.ReleaseControls.Contains(qualification.Controller)
                && partyLearned.GetValueOrDefault(qualification.Controller) == qualification.ActualRank
                && qualification.ActualRank > 0 && variables.GetByClientId(skill.SkillId) is { DefinitionSelectorRaw: 3 }
                && variables.BookVoid.Definition.GeneratedSkills.Contains(skill.SkillId)
                && skill.SkillId == qualification.ActualQueueTail && CurrentBookNative is { Queue.Count: > 0 } current
                && current.Sequence == qualification.BeforeDispatch.Sequence
                && current.Hex == qualification.BeforeDispatch.Hex && current.Queue[^1] == skill.SkillId,
                "The temporary resource child lacks this exact current registered controller and unchanged real S37227 tail; no stale input was sent.");
        }

        internal async Task<RemainingBookQueueControllerEvidence> CastRemainingBookQueueController(
            PlayerSkillDefinition controller, RemainingProfessionInputPlan controllerPlan,
            ClientSkillCatalog skills, ClientSpellVariableCatalog variables, uint[] targets,
            short branch, object profileEvidence, int milliseconds, int starballPoints, Func<Task> ready)
        {
            var initial = CurrentBookNative;
            var preparations = new List<RemainingBookQueuePreparation>();
            var rank = partyLearned.GetValueOrDefault(controller.SkillId);
            var source = new RemainingBookQueueControllerSource(controller.SkillId, rank, controller,
                remainingBookRegistrationFrames.ToArray());
            BookNativeState? before = null;
            PlayerSkillDefinition? execution = null;
            RemainingBookQueueQualification? qualification = null;
            RemainingProfessionInputEvidence? input = null;
            string status = "resource-controller-not-sent"; string? reason = null;
            try
            {
                Require(RemainingReleaseAcceptanceEnabled && controllerPlan.Requested && controllerPlan.ResourceQueueControllerOnly
                    && IsBookReleaseController(controller, variables) && rank > 0,
                    "Book queue control requires the explicit complete observer and actual positive current controller registration.");
                Require(source.NativeRegistrationFrames.Any(frame => HasPositiveBookControllerValue(frame,
                    controller.SkillId, rank)), "This connection has no exact positive S61419 controller registration frame.");
                _ = CaptureCasterNative(); // Reject a malformed current resource publication before preparing any input.
                Require(initial is not null, "Current S37227 state has not been observed; no empty state is assumed.");
                // This is a bounded diagnostic preparation budget, never a
                // replacement server threshold, RNG weight or synthetic resource.
                const int preparationBudget = 12;
                var producers = skills.Definitions.Where(candidate => candidate.ClassMask == Character.ClassId
                    && partyLearned.GetValueOrDefault(candidate.SkillId) > 0
                    && variables.GetByClientId(candidate.SkillId) is { DefinitionSelectorRaw: 2, Variables.Count: 1 } data
                    && data.WeaponClassMask == controller.ClassMask && data.Variables.TryGetValue(0, out var gains)
                    && gains.Count == 1 && gains[0] is > 0 and <= short.MaxValue
                    && candidate.Targeting?.TargetMode == 4)
                    .OrderByDescending(candidate => variables.GetByClientId(candidate.SkillId)!.First(0))
                    .ThenBy(candidate => candidate.SkillId).ToArray();
                for (var index = 0; CurrentBookNative is { Queue.Count: 0 } && index < preparationBudget; index++)
                {
                    Require(producers.Length > 0, "No real registered current selector2 positive-gain targeted producer is available.");
                    await ready();
                    var producer = producers[index % producers.Length];
                    var plan = PlanRemainingProfessionInputs(Resources(), skills, variables,
                        checked((uint)Character.ClassId), partyLearned, new HashSet<ushort> { producer.SkillId }, [producer])
                        .Single(value => value.Skill == producer.SkillId);
                    Require(plan.InputSupported && plan.InputKind == "ordinary" && !plan.Recovery,
                        "Natural queue preparation requires an admitted ordinary current producer, without hidden input or recovery mutation.");
                    var generatorBefore = CurrentBookNative!;
                    var generated = await CastRemainingProfessionInput(producer, plan, targets,
                        "remaining-book-queue/natural-producer/" + index, milliseconds, skills, variables, starballPoints);
                    var generatorAfter = CurrentBookNative;
                    preparations.Add(new(generatorBefore, producer, variables.GetByClientId(producer.SkillId)!, generated, generatorAfter));
                    Require(generated.Error is null && generated.Receipt is { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 }
                        && generated.ReleaseObservation is { WindowComplete: true, TimedOut: false, DroppedFrames: 0 }
                        && generated.ReleaseObservation.Context.Timing.Skill == producer.SkillId,
                        "A real natural producer did not complete its exact accepted action window; further inputs were stopped.");
                    Require(generatorAfter is not null && generatorAfter.Sequence > generatorBefore.Sequence
                        && generatorAfter.ObservedTimestamp > generated.Inputs.Single().At,
                        "The real natural producer has no new post-input S37227 resource publication.");
                    await ready();
                }
                execution = CurrentBookTail(skills, variables, out var tailReason)
                    ?? throw new InvalidDataException("No real current generated tail is ready: " + tailReason);
                before = CurrentBookNative!;
                qualification = new(controller.SkillId, rank, execution.SkillId, before);
                RequireRemainingBookQueueQualification(execution, qualification, variables);
                var childPlan = PlanRemainingProfessionInputs(Resources(), skills, variables,
                    checked((uint)Character.ClassId), partyLearned, new HashSet<ushort> { execution.SkillId }, [execution])
                    .Single(value => value.Skill == execution.SkillId);
                Require(childPlan.InputSupported && !childPlan.ResourceQueueControllerOnly && childPlan.InputKind == "ordinary",
                    "The actual generated tail has no supported current ordinary native child shape.");
                if (childPlan.Recovery)
                    await PrepareNativeProbeHealth("gm hp 1", hp => hp == 1,
                        "remaining-book-queue/actual-tail-recovery-room/" + execution.SkillId);
                await ready();
                input = await CastRemainingProfessionInput(execution, childPlan, targets,
                    "remaining-book-queue/actual-tail", milliseconds, skills, variables, starballPoints,
                    temporaryQualification: new(qualification, null));
                status = input.Error is not null ? "resource-controller-child-input-error"
                    : IsExactRemainingBookTailConsumption(before, CurrentBookNative)
                        ? "resource-controller-child-observed-pending-independent-review"
                        : "resource-controller-exact-tail-consumption-unproven";
                reason = input.Error;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { status = "resource-controller-error"; reason = error.ToString(); }
            return new(Character.Id, branch, profileEvidence, controllerPlan, source, variables.BookVoid.Definition,
                initial, preparations.ToArray(), before, execution, qualification, input, CurrentBookNative,
                before is not null && IsExactRemainingBookTailConsumption(before, CurrentBookNative), status, reason);
        }
    }

    private static bool HasPositiveBookControllerValue(ShieldProbeFrame frame, ushort controller, ushort rank)
    {
        if (frame.Opcode != PlayerSkillRegistrationPackets.ValuesMessage) return false;
        var bytes = Convert.FromHexString(frame.Hex);
        if (bytes.Length < 4 || Id(bytes) != PlayerSkillRegistrationPackets.ValuesMessage) return false;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        if (bytes.Length != 4 + count * 4) return false;
        return Enumerable.Range(0, count).Any(index =>
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4 + index * 4)) == controller
            && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6 + index * 4)) == rank && rank > 0);
    }

    // Pure source-independent contract reproduction. It opens no game socket,
    // database or persistent fixture and supplies no account/resource values.
    internal static void RemainingBookQueueControllerRepro()
    {
        var before = new BookNativeState(7, new uint[] { 100, 200 }, 3, 30, "before");
        Require(IsExactRemainingBookTailConsumption(before, new(7, new uint[] { 100 }, 4, 40, "after")),
            "A real newer single-tail removal should be recognized.");
        Require(!IsExactRemainingBookTailConsumption(before, new(7, new uint[] { 200 }, 4, 40, "wrong-end"))
            && !IsExactRemainingBookTailConsumption(before, new(7, [], 4, 40, "two-pops"))
            && !IsExactRemainingBookTailConsumption(before, new(8, new uint[] { 100 }, 4, 40, "energy-change"))
            && !IsExactRemainingBookTailConsumption(before, new(7, new uint[] { 100 }, 3, 40, "stale")),
            "Wrong-end, multi-pop, concurrent energy changes or stale states must not supply control acceptance.");
        var packet = new PacketWriter(PlayerSkillRegistrationPackets.ValuesMessage).U16(1).U16(90).U16(6).Build();
        var frame = new ShieldProbeFrame(1, PlayerSkillRegistrationPackets.ValuesMessage, Convert.ToHexString(packet));
        Require(HasPositiveBookControllerValue(frame, 90, 6) && !HasPositiveBookControllerValue(frame, 90, 5)
            && !HasPositiveBookControllerValue(frame, 90, 0), "Actual S61419 controller rank must match exactly.");
    }
}
