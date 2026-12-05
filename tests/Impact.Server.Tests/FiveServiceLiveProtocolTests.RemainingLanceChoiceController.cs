using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingLanceObservedFrame(long At, long UtcMs, ushort Opcode, string Hex);
    private sealed record RemainingLanceMarker(uint Actor, uint Effect, uint SourceKey, uint Group,
        ushort Stacks, int RemainingTenths, long ObservedTimestamp, long ObservedUtcMs, long ExpiresUtcMs, string Hex);
    private sealed record RemainingLanceMarkerState(long CapturedTimestamp, long CapturedUtcMs, uint Owner,
        uint FirstEffect, uint SecondEffect, ushort Capacity, ushort First, ushort Second, uint SourceKey,
        IReadOnlyList<RemainingLanceMarker> Markers);
    private sealed record RemainingLanceChoiceQualification(ushort Controller, ushort ActualRank, ushort Choice,
        short Branch, CharacterInitialProfile Profile, RemainingLanceMarkerState BeforeDispatch)
    {
        public bool NoPersistentRegistrationAdded => true;
        public string Boundary => "Only this current positive controller and unchanged real own same-source paired markers qualify the exact selector27 child. The child remains absent from permanent native registration; source replay and normal Confirmed are independently required.";
    }
    private sealed record RemainingLanceControllerSource(ushort Skill, ushort ActualRegisteredRank,
        PlayerSkillDefinition Definition, ClientSpellVariableData Variables, IReadOnlyList<ushort> Choices,
        IReadOnlyList<ShieldProbeFrame> NativeRegistrationFrames);
    private sealed record RemainingLanceProducerSource(PlayerSkillDefinition Definition,
        ClientSpellVariableData Variables, CandidateLanceCastDefinition CastDefinition, ushort ActualRegisteredRank);
    private sealed record RemainingLancePreparation(RemainingLanceMarkerState Before,
        PlayerSkillDefinition GeneratorDefinition, ClientSpellVariableData GeneratorVariables,
        CandidateLanceCastDefinition GeneratorCastDefinition, RemainingProfessionInputEvidence NativeInput,
        RemainingLanceMarkerState? After);
    private sealed record RemainingLanceChoiceEvidence(long Character, short Branch, CharacterInitialProfile Profile,
        ushort RequestedChoice, RemainingProfessionInputPlan Plan, RemainingLanceControllerSource? Controller,
        PlayerSkillDefinition ChoiceDefinition, CandidateLanceCastDefinition? CastDefinition,
        IReadOnlyList<RemainingLanceProducerSource> ProducerSources, RemainingLanceMarkerState? InitialMarkers,
        IReadOnlyList<RemainingLancePreparation> Preparations, RemainingLanceChoiceQualification? ExecutionQualification,
        RemainingProfessionInputEvidence? ExecutionInput, RemainingLanceMarkerState? After,
        IReadOnlyList<PartyBuffFrame> MarkerRemovals, IReadOnlyList<RemainingLanceObservedFrame> MarkerFrames,
        long DroppedMarkerFrames, string Status, string? Reason)
    {
        public string Kind => "remaining-lance-paired-marker-choice";
        public bool ReleasePassed => false;
        public bool NeedsIndependentReview => true;
        public string Boundary => "One specifically requested current selector27 choice, natural registered selector10 producers, exact current selector28/rank and finite same-source markers. Complete native input/End observations do not decide consumption, official formulas or graphical controller selection. No marker/learned/cooldown value is supplied. Independent paired-marker review and normal actual Confirmed remain required.";
    }

    private sealed partial class Role
    {
        private readonly ConcurrentQueue<RemainingLanceObservedFrame> remainingLanceChoiceFrames = new();
        private long remainingLanceChoiceDroppedFrames;

        internal void ObserveRemainingLanceChoiceNative(byte[] packet)
        {
            if (Id(packet) is not (BuffPackets.AddMessage or BuffPackets.RemoveMessage)
                || packet.Length < 6 || BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) != Character.Id) return;
            if (remainingLanceChoiceFrames.Count >= 32768)
            { Interlocked.Increment(ref remainingLanceChoiceDroppedFrames); return; }
            remainingLanceChoiceFrames.Enqueue(new(Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Id(packet), Convert.ToHexString(packet)));
        }

        private RemainingLanceMarkerState ReadRemainingLanceMarkers(CandidateSpellPairedChargeEffects pair)
        {
            Require(Interlocked.Read(ref remainingLanceChoiceDroppedFrames) == 0,
                "Paired-marker original native observation lost frames.");
            var current = new Dictionary<(uint Effect, uint Source, uint Group), RemainingLanceMarker>();
            foreach (var frame in remainingLanceChoiceFrames.ToArray())
            {
                var raw = Convert.FromHexString(frame.Hex);
                Require(raw.Length >= 10, "Paired-marker source frame lacks an actual effect identity.");
                var effect = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(6));
                if (effect != pair.FirstEffect && effect != pair.SecondEffect) continue;
                if (frame.Opcode == BuffPackets.AddMessage)
                {
                    Require(raw.Length is 34 or 38 && raw.Length == (raw[33] == 0 ? 34 : 38),
                        "Current paired marker has incomplete/trailing Add source fields.");
                    var source = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(25));
                    var group = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(17));
                    var remaining = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(10));
                    var stacks = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(15));
                    Require(source > 0 && group == 0 && remaining > 0 && stacks > 0 && stacks <= pair.Capacity,
                        "Paired marker is not a finite positive formal own source/stack.");
                    current[(effect, source, group)] = new(checked((uint)Character.Id), effect, source, group, stacks,
                        remaining, frame.At, frame.UtcMs, checked(frame.UtcMs + remaining * 100L), frame.Hex);
                }
                else
                {
                    Require(raw.Length == 23, "Current paired marker Remove source fields are incomplete.");
                    current.Remove((effect, BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(15)),
                        BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(11))));
                }
            }
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var rows = current.Values.OrderBy(value => value.Effect).ThenBy(value => value.SourceKey).ToArray();
            Require(rows.All(value => value.ExpiresUtcMs > now)
                && rows.GroupBy(value => value.Effect).All(group => group.Count() == 1)
                && rows.Select(value => value.SourceKey).Distinct().Count() <= 1
                && rows.Sum(value => value.Stacks) <= pair.Capacity,
                "Paired markers expired, duplicate an instance, combine sources or exceed current capacity.");
            return new(Stopwatch.GetTimestamp(), now, checked((uint)Character.Id), pair.FirstEffect, pair.SecondEffect,
                pair.Capacity, checked((ushort)rows.Where(value => value.Effect == pair.FirstEffect).Sum(value => value.Stacks)),
                checked((ushort)rows.Where(value => value.Effect == pair.SecondEffect).Sum(value => value.Stacks)),
                rows.FirstOrDefault()?.SourceKey ?? 0, rows);
        }

        private ushort[] CurrentRemainingLanceControllers(ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            CharacterInitialProfile profile, ushort choice)
        {
            Require(profile.ClassMask == Character.ClassId && profile.WeaponExpert.SelectedBranch is 0 or 1,
                "Paired choice requires the actual current selected profession/branch profile.");
            var levelSkills = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
            var projected = GameWeaponExpertBusiness.PrepareSkills(skills, new(Resources()), profile, profile, levelSkills, []).Skills;
            return skills.Definitions.Where(value => value.ClassMask == profile.ClassMask
                    && projected.GetValueOrDefault(value.SkillId) > 0 && partyLearned.GetValueOrDefault(value.SkillId) > 0
                    && variables.GetByClientId(value.SkillId) is { DefinitionSelectorRaw: 28 }
                    && variables.Lance.ReleaseChoices(value.SkillId).Contains(choice))
                .Where(value => PlanRemainingProfessionInputs(Resources(), skills, variables, profile.ClassMask,
                    partyLearned, new HashSet<ushort> { value.SkillId }, [value], includeActualNativeRegistrations: true)
                    .Single(plan => plan.Skill == value.SkillId) is { ChoiceControllerOnly: true, ChoiceControllerFamily: "lance-paired-markers" })
                .Select(value => value.SkillId).Order().ToArray();
        }

        private RemainingLanceMarkerState RequireRemainingLanceChoiceQualification(PlayerSkillDefinition skill,
            RemainingLanceChoiceQualification qualification, ClientSpellVariableCatalog variables)
        {
            var skills = new ClientSkillCatalog(Resources());
            var controllers = CurrentRemainingLanceControllers(skills, variables, qualification.Profile, skill.SkillId);
            Require(RemainingReleaseAcceptanceEnabled && qualification.Branch == qualification.Profile.WeaponExpert.SelectedBranch
                && skill.SkillId == qualification.Choice && skill.ClassMask == Character.ClassId && skill.Kind is 2 or 18
                && variables.GetByClientId(skill.SkillId) is { DefinitionSelectorRaw: 27 }
                && qualification.ActualRank > 0 && partyLearned.GetValueOrDefault(qualification.Controller) == qualification.ActualRank
                && partyLearned.GetValueOrDefault(skill.SkillId) == 0
                && controllers.Length == 1 && controllers[0] == qualification.Controller
                && remainingBookRegistrationFrames.Any(frame => HasPositiveBookControllerValue(frame,
                    qualification.Controller, qualification.ActualRank)),
                "Temporary paired choice lost its unique current-branch positive controller, exact rank or zero permanent child registration.");
            var definition = variables.Lance.Get(skill.SkillId);
            var current = ReadRemainingLanceMarkers(definition.Markers);
            var before = qualification.BeforeDispatch;
            Require(current.First == definition.FirstRequired && current.Second == definition.SecondRequired
                && current.SourceKey > 0 && current.Owner == before.Owner && current.FirstEffect == before.FirstEffect
                && current.SecondEffect == before.SecondEffect && current.Capacity == before.Capacity
                && current.SourceKey == before.SourceKey && current.Markers.SequenceEqual(before.Markers),
                "Temporary paired choice markers changed/expired during cooldown, positioning or dispatch; no stale input was sent.");
            return current;
        }

        internal async Task<RemainingLanceChoiceEvidence> CastRemainingLanceChoice(PlayerSkillDefinition choice,
            RemainingProfessionInputPlan plan, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            uint[] targets, short branch, CharacterInitialProfile profile, int milliseconds, int starballPoints, Func<Task> ready)
        {
            var preparations = new List<RemainingLancePreparation>();
            RemainingLanceControllerSource? controller = null;
            CandidateLanceCastDefinition? definition = null;
            RemainingLanceMarkerState? initial = null, after = null;
            RemainingLanceChoiceQualification? qualification = null;
            RemainingProfessionInputEvidence? input = null;
            RemainingLanceProducerSource[] producers = [];
            string status = "paired-choice-not-sent"; string? reason = null;
            try
            {
                Require(RemainingReleaseAcceptanceEnabled && plan.Requested && plan.PairedMarkerChoiceOnly
                    && plan.InputSupported && plan.InputKind == "ordinary" && profile.WeaponExpert.SelectedBranch == branch
                    && plan.NativeRegisteredValue == 0 && partyLearned.GetValueOrDefault(choice.SkillId) == 0,
                    "Paired choice requires one exact requested current selector27 child without permanent registration.");
                definition = variables.Lance.Get(choice.SkillId);
                var controls = CurrentRemainingLanceControllers(skills, variables, profile, choice.SkillId);
                Require(controls.Length == 1, "The requested paired choice has no unique current-branch positive registered controller.");
                var id = controls.Single(); var rank = partyLearned[id];
                var controllerDefinition = skills.GetByClientId(id) ?? throw new InvalidDataException("Paired controller definition unavailable.");
                controller = new(id, rank, controllerDefinition, variables.GetByClientId(id)!, variables.Lance.ReleaseChoices(id),
                    remainingBookRegistrationFrames.ToArray());
                Require(controller.NativeRegistrationFrames.Any(frame => HasPositiveBookControllerValue(frame, id, rank)),
                    "No exact positive controller registration was observed on this connection.");
                initial = ReadRemainingLanceMarkers(definition.Markers);
                var levelSkills = skills.GetLevelAbilities(profile).ToDictionary(value => value.SkillId, value => (ushort)value.RawValue);
                var projected = GameWeaponExpertBusiness.PrepareSkills(skills, new(Resources()), profile, profile, levelSkills, []).Skills;
                producers = skills.Definitions.Where(value => value.ClassMask == Character.ClassId && value.Kind is 2 or 18
                        && projected.GetValueOrDefault(value.SkillId) > 0 && partyLearned.GetValueOrDefault(value.SkillId) > 0
                        && value.Targeting?.TargetMode == 4
                        && variables.GetByClientId(value.SkillId) is { DefinitionSelectorRaw: 10 })
                    .Select(value => new RemainingLanceProducerSource(value, variables.GetByClientId(value.SkillId)!,
                        variables.Lance.Get(value.SkillId), partyLearned[value.SkillId]))
                    .Where(value => value.CastDefinition.Markers.FirstEffect == definition.Markers.FirstEffect
                        && value.CastDefinition.Markers.SecondEffect == definition.Markers.SecondEffect
                        && value.CastDefinition.Markers.Capacity == definition.Markers.Capacity)
                    .OrderBy(value => value.Definition.SkillId).ToArray();
                var current = initial;
                var budget = Math.Min(32, checked(definition.Markers.Capacity * 2 + 2));
                while (current.First != definition.FirstRequired || current.Second != definition.SecondRequired)
                {
                    Require(preparations.Count < budget, "Natural paired-marker preparation diagnostic budget exhausted.");
                    var first = current.First < definition.FirstRequired || current.Second > definition.SecondRequired;
                    var producer = producers.FirstOrDefault(value => first
                        ? value.CastDefinition.Markers.FirstDurationTenths > 0 : value.CastDefinition.Markers.SecondDurationTenths > 0)
                        ?? throw new InvalidDataException("No real registered current selector10 producer supplies the required marker color.");
                    var producerPlan = PlanRemainingProfessionInputs(Resources(), skills, variables, checked((uint)Character.ClassId),
                        partyLearned, new HashSet<ushort> { producer.Definition.SkillId }, [producer.Definition], includeActualNativeRegistrations: true)
                        .Single(value => value.Skill == producer.Definition.SkillId);
                    Require(producerPlan.InputSupported && producerPlan.InputKind == "ordinary" && !producerPlan.Recovery,
                        "Natural paired preparation has no ordinary current positive producer route.");
                    await ready();
                    var before = ReadRemainingLanceMarkers(definition.Markers);
                    var generated = await CastRemainingProfessionInput(producer.Definition, producerPlan, targets,
                        "remaining-lance-choice/natural-producer/" + preparations.Count, milliseconds, skills, variables, starballPoints);
                    RemainingLanceMarkerState? generatedAfter = null;
                    try { generatedAfter = ReadRemainingLanceMarkers(definition.Markers); }
                    finally { preparations.Add(new(before, producer.Definition, producer.Variables,
                        producer.CastDefinition, generated, generatedAfter)); }
                    var next = generatedAfter ?? throw new InvalidDataException("Natural paired producer has no complete actual post-input marker state.");
                    after = next;
                    Require(generated.Error is null && generated.Receipt is { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 }
                        && generated.ReleaseObservation is { WindowComplete: true, TimedOut: false, DroppedFrames: 0 },
                        "A natural paired producer did not complete its exact accepted action; further inputs were stopped.");
                    var priorDistance = Math.Abs(before.First - definition.FirstRequired) + Math.Abs(before.Second - definition.SecondRequired);
                    var newDistance = Math.Abs(next.First - definition.FirstRequired) + Math.Abs(next.Second - definition.SecondRequired);
                    Require(newDistance < priorDistance, "The real producer did not advance the exact requested marker combination.");
                    current = next;
                }
                if (plan.Recovery)
                    await PrepareNativeProbeHealth("gm hp 1", hp => hp == 1,
                        "remaining-lance-choice/actual-choice-recovery-room/" + choice.SkillId);
                await ready();
                var dispatch = ReadRemainingLanceMarkers(definition.Markers);
                qualification = new(controller.Skill, controller.ActualRegisteredRank, choice.SkillId, branch, profile, dispatch);
                _ = RequireRemainingLanceChoiceQualification(choice, qualification, variables);
                input = await CastRemainingProfessionInput(choice, plan, targets, "remaining-lance-choice/actual-choice", milliseconds,
                    skills, variables, starballPoints, temporaryQualification: new(null, qualification));
                after = ReadRemainingLanceMarkers(definition.Markers);
                status = input.Error is null ? "paired-choice-observed-pending-independent-review" : "paired-choice-input-error";
                reason = input.Error;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            { status = "paired-choice-error"; reason = error.ToString(); }
            var beforeDispatch = qualification?.BeforeDispatch;
            var removals = input?.Receipt?.BuffFrames.Where(frame => frame.Opcode == BuffPackets.RemoveMessage
                    && frame.Actor == Character.Id && beforeDispatch is not null
                    && beforeDispatch.Markers.Any(marker => marker.Effect == frame.Effect && marker.SourceKey == frame.SourceKey)).ToArray() ?? [];
            return new(Character.Id, branch, profile, choice.SkillId, plan, controller, choice, definition, producers,
                initial, preparations.ToArray(), qualification, input, after, removals, remainingLanceChoiceFrames.ToArray(),
                Interlocked.Read(ref remainingLanceChoiceDroppedFrames), status, reason);
        }
    }
}
