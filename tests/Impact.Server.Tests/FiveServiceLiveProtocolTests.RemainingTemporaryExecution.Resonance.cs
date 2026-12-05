using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingResonanceObservedFrame(long Sequence, long At, long UtcMs, ushort Opcode, string Hex);
    private sealed record RemainingResonanceNoteState(long CapturedTimestamp, long CapturedUtcMs, uint Owner,
        IReadOnlyList<ushort> Notes, RemainingResonanceObservedFrame LatestFrame);
    private sealed record RemainingResonanceChoiceQualification(ushort Controller, ushort ActualRank, ushort Choice,
        short Branch, CharacterInitialProfile Profile, RemainingResonanceNoteState BeforeDispatch)
    {
        public bool NoPersistentRegistrationAdded => true;
        public string Boundary => "Exact current positive controller, selected branch and real own ordered S51698 notes only. "
            + "The choice remains permanently unregistered. FIFO/OnCast/consumption remain the existing local candidate; "
            + "independent raw source/release/consumption review and actual Confirmed are required.";
    }
    private sealed record RemainingResonanceControllerSource(ushort Skill, ushort ActualRegisteredRank,
        PlayerSkillDefinition Definition, ClientSpellVariableData Variables, IReadOnlyList<ushort> Choices,
        IReadOnlyList<ShieldProbeFrame> NativeRegistrationFrames);
    private sealed record RemainingResonanceProducerSource(PlayerSkillDefinition Definition,
        ClientSpellVariableData Variables, CandidateResonanceCastDefinition CastDefinition, ushort ActualRegisteredRank);
    private sealed record RemainingResonancePreparation(RemainingResonanceNoteState Before,
        PlayerSkillDefinition GeneratorDefinition, ClientSpellVariableData GeneratorVariables,
        CandidateResonanceCastDefinition GeneratorCastDefinition, RemainingProfessionInputEvidence NativeInput,
        RemainingResonanceNoteState? After);
    private sealed record RemainingResonanceChoiceEvidence(long Character, short Branch, CharacterInitialProfile Profile,
        ushort RequestedChoice, RemainingProfessionInputPlan Plan, RemainingResonanceControllerSource? Controller,
        PlayerSkillDefinition ChoiceDefinition, CandidateResonanceCastDefinition? CastDefinition,
        IReadOnlyList<RemainingResonanceProducerSource> ProducerSources, RemainingResonanceNoteState? InitialNotes,
        IReadOnlyList<RemainingResonancePreparation> Preparations, RemainingResonanceChoiceQualification? ExecutionQualification,
        RemainingProfessionInputEvidence? ExecutionInput, RemainingResonanceNoteState? After,
        IReadOnlyList<RemainingResonanceObservedFrame> NoteFrames, long DroppedNoteFrames, string Status, string? Reason)
    {
        public string Kind => "remaining-resonance-ordered-note-choice";
        public bool ReleasePassed => false;
        public bool NeedsIndependentReview => true;
        public string Boundary => "One exact current selector27 choice; three natural positive registered selector10 inputs, "
            + "complete native actions/End and self-only ordered S51698 originals. Collection is never a release verdict. "
            + "Unexplained generated sequences, resource changes or source gaps stop the sequence. No notes, registration, "
            + "cooldown or permanent assets are supplied. Linked children require their own exact typed review.";
    }

    private static ushort[] DecodeRemainingResonanceNotes(byte[] packet)
    {
        Require(packet.Length >= 4 && Id(packet) == 51698, "Ordered-note publication is not complete S51698.");
        var count = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
        Require(count <= 3 && packet.Length == 4 + count * 2,
            "Ordered-note publication has an invalid count, truncation or trailing bytes.");
        var notes = Enumerable.Range(0, count)
            .Select(index => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4 + index * 2))).ToArray();
        Require(notes.All(note => note is >= 1 and <= 3), "Ordered-note publication contains an unknown note.");
        return notes;
    }

    private static ushort[] AppendRemainingResonanceNotes(IReadOnlyList<ushort> before, IReadOnlyList<byte> incoming)
    {
        Require(before.Count <= 3 && before.All(note => note is >= 1 and <= 3)
            && incoming.Count is >= 1 and <= 3 && incoming.All(note => note is >= 1 and <= 3),
            "Ordered-note FIFO requires complete original note vectors.");
        return before.Concat(incoming.Select(note => (ushort)note)).TakeLast(3).ToArray();
    }

    // Pure in-memory checks; no Role, accounts, scene, persistence or network.
    internal static void RunRemainingResonancePureMechanisms()
    {
        var valid = new byte[] { 0xF2, 0xC9, 3, 0, 1, 0, 3, 0, 2, 0 };
        Require(DecodeRemainingResonanceNotes(valid).SequenceEqual(new ushort[] { 1, 3, 2 }), "Ordered decode changed order.");
        Require(DecodeRemainingResonanceNotes([0xF2, 0xC9, 0, 0]).Length == 0, "Empty native queue was fabricated.");
        foreach (var malformed in new byte[][] { [], [0xF2, 0xC9, 4, 0], [0xF2, 0xC9, 1, 0],
            [0xF2, 0xC9, 1, 0, 1, 0, 0], [0xF2, 0xC9, 1, 0, 0, 0], [0xF2, 0xC9, 1, 0, 4, 0] })
        {
            var refused = false;
            try { _ = DecodeRemainingResonanceNotes(malformed); }
            catch (Exception error) when (error is not OutOfMemoryException) { refused = true; }
            Require(refused, "Malformed current S51698 was accepted.");
        }
        Require(AppendRemainingResonanceNotes([1, 3, 2], [3]).SequenceEqual(new ushort[] { 3, 2, 3 }), "FIFO did not drop oldest.");
        Require(AppendRemainingResonanceNotes([2, 2], [1, 3, 1]).SequenceEqual(new ushort[] { 1, 3, 1 }), "Generated raw order was normalized.");
        Require(!new RemainingTemporaryExecutionQualification(null, null).Kind.Equals("resonance-ordered-notes", StringComparison.Ordinal),
            "Empty temporary union acquired a source.");
        Console.WriteLine("remaining-resonance-ordered-notes: strict wire, ordered FIFO and empty-family refusal PASS");
    }

    private sealed partial class Role
    {
        private readonly ConcurrentQueue<RemainingResonanceObservedFrame> remainingResonanceChoiceFrames = new();
        private long remainingResonanceChoiceDroppedFrames;
        private long remainingResonanceChoiceSequence;

        internal void ObserveRemainingResonanceChoiceNative(byte[] packet)
        {
            if (Id(packet) != 51698) return;
            if (remainingResonanceChoiceFrames.Count >= 32768)
            { Interlocked.Increment(ref remainingResonanceChoiceDroppedFrames); return; }
            remainingResonanceChoiceFrames.Enqueue(new(Interlocked.Increment(ref remainingResonanceChoiceSequence),
                Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Id(packet), Convert.ToHexString(packet)));
        }

        private RemainingResonanceNoteState ReadRemainingResonanceNotes()
        {
            Require(Interlocked.Read(ref remainingResonanceChoiceDroppedFrames) == 0,
                "Ordered-note original observation lost frames.");
            var frames = remainingResonanceChoiceFrames.ToArray();
            Require(frames.Length != 0, "No actual self-only S51698 initialization was observed on this connection.");
            long sequence = 0, at = 0;
            ushort[] notes = [];
            foreach (var frame in frames)
            {
                Require(frame.Sequence == ++sequence && frame.At >= at && frame.Opcode == 51698,
                    "Ordered-note original sequence/clock/opcode differs.");
                at = frame.At;
                // Never skip a malformed latest publication and reuse stale notes.
                notes = DecodeRemainingResonanceNotes(Convert.FromHexString(frame.Hex));
            }
            return new(Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                checked((uint)Character.Id), notes, frames[^1]);
        }

        private void RequireStableRemainingResonanceNotes(RemainingResonanceNoteState before, RemainingResonanceNoteState after)
        {
            Require(before.Owner == after.Owner && after.LatestFrame.Sequence >= before.LatestFrame.Sequence
                && after.Notes.SequenceEqual(before.Notes), "Ordered notes changed while preparing the actual dispatch.");
            foreach (var frame in remainingResonanceChoiceFrames.ToArray().Where(frame =>
                         frame.Sequence > before.LatestFrame.Sequence && frame.Sequence <= after.LatestFrame.Sequence))
                Require(DecodeRemainingResonanceNotes(Convert.FromHexString(frame.Hex)).SequenceEqual(before.Notes),
                    "An intervening resource change was hidden by the final ordered-note snapshot.");
        }

        private ushort[] CurrentRemainingResonanceControllers(ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            CharacterInitialProfile profile, ushort choice)
        {
            Require(profile.ClassMask == Character.ClassId && profile.ClassMask == ClientResonanceStringCatalog.ClassMask
                && profile.WeaponExpert.SelectedBranch is 0 or 1, "Ordered choice requires the actual selected profession profile.");
            var levelSkills = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
            var projected = GameWeaponExpertBusiness.PrepareSkills(skills, new(Resources()), profile, profile, levelSkills, []).Skills;
            return variables.Resonance.ReleaseControllers(choice).Where(id => projected.GetValueOrDefault(id) > 0
                    && partyLearned.GetValueOrDefault(id) > 0
                    && PlanRemainingProfessionInputs(Resources(), skills, variables, profile.ClassMask, partyLearned,
                        new HashSet<ushort> { id }, [skills.GetByClientId(id) ?? throw new InvalidDataException("Ordered controller definition absent.")],
                        includeActualNativeRegistrations: true).Single(plan => plan.Skill == id)
                        is { ChoiceControllerOnly: true, ChoiceControllerFamily: "resonance-ordered-notes" })
                .Order().ToArray();
        }

        private RemainingResonanceNoteState RequireRemainingResonanceChoiceQualification(PlayerSkillDefinition skill,
            RemainingResonanceChoiceQualification qualification, ClientSpellVariableCatalog variables)
        {
            var controllers = CurrentRemainingResonanceControllers(new(Resources()), variables, qualification.Profile, skill.SkillId);
            Require(RemainingReleaseAcceptanceEnabled && qualification.Branch == qualification.Profile.WeaponExpert.SelectedBranch
                && skill.SkillId == qualification.Choice && skill.ClassMask == ClientResonanceStringCatalog.ClassMask && skill.Kind is 2 or 18
                && variables.GetByClientId(skill.SkillId) is { DefinitionSelectorRaw: 27 }
                && qualification.ActualRank > 0 && partyLearned.GetValueOrDefault(qualification.Controller) == qualification.ActualRank
                && partyLearned.GetValueOrDefault(skill.SkillId) == 0
                && controllers.Length == 1 && controllers[0] == qualification.Controller
                && remainingBookRegistrationFrames.Any(frame => HasPositiveBookControllerValue(frame, qualification.Controller, qualification.ActualRank)),
                "Temporary ordered choice lost its unique positive current-branch controller, exact rank or zero permanent child registration.");
            var definition = variables.Resonance.Get(skill.SkillId);
            var current = ReadRemainingResonanceNotes();
            Require(!definition.TriggeredSequenceOnly && definition.Notes.Count == 3
                && current.Notes.SequenceEqual(definition.Notes.Select(note => (ushort)note)),
                "Actual latest S51698 does not match the exact current selector27 ordered notes.");
            RequireStableRemainingResonanceNotes(qualification.BeforeDispatch, current);
            return current;
        }

        internal async Task<RemainingResonanceChoiceEvidence> CastRemainingResonanceChoice(PlayerSkillDefinition choice,
            RemainingProfessionInputPlan plan, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            uint[] targets, short branch, CharacterInitialProfile profile, int milliseconds, int starballPoints, Func<Task> ready)
        {
            var preparations = new List<RemainingResonancePreparation>();
            RemainingResonanceControllerSource? controller = null;
            CandidateResonanceCastDefinition? definition = null;
            RemainingResonanceNoteState? initial = null, after = null;
            RemainingResonanceChoiceQualification? qualification = null;
            RemainingProfessionInputEvidence? input = null;
            RemainingResonanceProducerSource[] producers = [];
            string status = "ordered-choice-not-sent"; string? reason = null;
            try
            {
                Require(RemainingReleaseAcceptanceEnabled && plan.Requested && plan.Selector == 27
                    && plan.ChoiceControllerFamily == "resonance-ordered-notes" && plan.InputSupported && plan.InputKind == "ordinary"
                    && profile.WeaponExpert.SelectedBranch == branch
                    && plan.NativeRegisteredValue == 0 && partyLearned.GetValueOrDefault(choice.SkillId) == 0,
                    "Ordered choice requires an exact current selector27 child without permanent registration.");
                definition = variables.Resonance.Get(choice.SkillId);
                Require(definition is { Selector: 27, Notes.Count: 3, TriggeredSequenceOnly: false }, "Current ordered choice definition absent.");
                var controls = CurrentRemainingResonanceControllers(skills, variables, profile, choice.SkillId);
                Require(controls.Length == 1, "Ordered choice has no unique positive current-branch controller.");
                var id = controls.Single(); var rank = partyLearned[id];
                controller = new(id, rank, skills.GetByClientId(id) ?? throw new InvalidDataException("Ordered controller definition unavailable."),
                    variables.GetByClientId(id)!, variables.Resonance.ReleaseChoices(id), remainingBookRegistrationFrames.ToArray());
                Require(controller.NativeRegistrationFrames.Any(frame => HasPositiveBookControllerValue(frame, id, rank)),
                    "No exact positive controller registration was observed on this connection.");
                initial = ReadRemainingResonanceNotes();
                var levelSkills = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
                var projected = GameWeaponExpertBusiness.PrepareSkills(skills, new(Resources()), profile, profile, levelSkills, []).Skills;
                producers = skills.Definitions.Where(value => value.ClassMask == Character.ClassId && value.Kind is 2 or 18
                        && projected.GetValueOrDefault(value.SkillId) > 0 && partyLearned.GetValueOrDefault(value.SkillId) > 0
                        && value.Source is { RawFields.Count: 87 } source && source.RawFields[35] is "" or "0"
                        && variables.GetByClientId(value.SkillId) is { DefinitionSelectorRaw: 10 })
                    .Select(value => new RemainingResonanceProducerSource(value, variables.GetByClientId(value.SkillId)!,
                        variables.Resonance.Get(value.SkillId), partyLearned[value.SkillId]))
                    .Where(value => value.CastDefinition is { Selector: 10, Notes.Count: 1, TriggeredSequenceOnly: false })
                    .OrderBy(value => value.Definition.Targeting?.TargetMode == 4 ? 0 : 1).ThenBy(value => value.Definition.SkillId).ToArray();
                // Three real single-note casts naturally overwrite any old FIFO;
                // do not clear resources or assume the initial queue is empty.
                foreach (var note in definition.Notes)
                {
                    var producer = producers.FirstOrDefault(value => value.CastDefinition.Notes[0] == note
                        && PlanRemainingProfessionInputs(Resources(), skills, variables, profile.ClassMask, partyLearned,
                            new HashSet<ushort> { value.Definition.SkillId }, [value.Definition], includeActualNativeRegistrations: true)
                            .Single(item => item.Skill == value.Definition.SkillId) is { InputSupported: true, InputKind: "ordinary", Recovery: false })
                        ?? throw new InvalidDataException("No real current positive ordinary single-note producer supplies this ordered slot.");
                    var producerPlan = PlanRemainingProfessionInputs(Resources(), skills, variables, profile.ClassMask, partyLearned,
                        new HashSet<ushort> { producer.Definition.SkillId }, [producer.Definition], includeActualNativeRegistrations: true)
                        .Single(item => item.Skill == producer.Definition.SkillId);
                    await ready();
                    var before = ReadRemainingResonanceNotes();
                    if (after is not null) RequireStableRemainingResonanceNotes(after, before);
                    else RequireStableRemainingResonanceNotes(initial, before);
                    var generated = await CastRemainingProfessionInput(producer.Definition, producerPlan, targets,
                        "remaining-resonance-choice/natural-producer/" + preparations.Count, milliseconds, skills, variables, starballPoints);
                    RemainingResonanceNoteState? generatedAfter = null;
                    try { generatedAfter = ReadRemainingResonanceNotes(); }
                    finally { preparations.Add(new(before, producer.Definition, producer.Variables, producer.CastDefinition, generated, generatedAfter)); }
                    after = generatedAfter ?? throw new InvalidDataException("Natural producer has no complete actual post-input notes.");
                    Require(generated.Error is null && generated.Receipt is { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 }
                        && generated.ReleaseObservation is { WindowComplete: true, TimedOut: false, DroppedFrames: 0 },
                        "A natural ordered-note producer did not complete its actual accepted action/End; further inputs stopped.");
                    Require(after.Notes.SequenceEqual(AppendRemainingResonanceNotes(before.Notes, producer.CastDefinition.Notes))
                        && after.LatestFrame.Sequence > before.LatestFrame.Sequence,
                        "Natural producer has no exact current ordered FIFO publication; generated/extra resource changes remain unqualified.");
                    foreach (var frame in remainingResonanceChoiceFrames.ToArray().Where(frame =>
                                 frame.Sequence > before.LatestFrame.Sequence && frame.Sequence <= after.LatestFrame.Sequence))
                        Require(DecodeRemainingResonanceNotes(Convert.FromHexString(frame.Hex)).SequenceEqual(after.Notes),
                            "Natural producer contains an unexplained intermediate ordered-note transition.");
                }
                if (plan.Recovery)
                    await PrepareNativeProbeHealth("gm hp 1", hp => hp == 1,
                        "remaining-resonance-choice/actual-choice-recovery-room/" + choice.SkillId);
                await ready();
                var dispatch = ReadRemainingResonanceNotes();
                RequireStableRemainingResonanceNotes(after!, dispatch);
                qualification = new(controller.Skill, controller.ActualRegisteredRank, choice.SkillId, branch, profile, dispatch);
                _ = RequireRemainingResonanceChoiceQualification(choice, qualification, variables);
                input = await CastRemainingProfessionInput(choice, plan, targets, "remaining-resonance-choice/actual-choice", milliseconds,
                    skills, variables, starballPoints, temporaryQualification: new(null, null, qualification));
                after = ReadRemainingResonanceNotes();
                // This collector does not infer hidden generated notes. A graph
                // with real re-assignment needs its own exact causal review.
                Require(after.Notes.Count == 0 && after.LatestFrame.Sequence > dispatch.LatestFrame.Sequence,
                    "Choice has no observed empty FIFO consumption; any generated-note branch remains a diagnostic, never a presumed pass.");
                status = input.Error is null ? "ordered-choice-observed-pending-independent-review" : "ordered-choice-input-error";
                reason = input.Error;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { status = "ordered-choice-error"; reason = error.ToString(); }
            return new(Character.Id, branch, profile, choice.SkillId, plan, controller, choice, definition, producers,
                initial, preparations.ToArray(), qualification, input, after, remainingResonanceChoiceFrames.ToArray(),
                Interlocked.Read(ref remainingResonanceChoiceDroppedFrames), status, reason);
        }
    }
}
