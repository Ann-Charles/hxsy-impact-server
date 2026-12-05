using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingProfessionInputPlan(ushort Skill, string Name, uint SourceKind,
        ushort NativeRegisteredValue, bool Requested, bool InputSupported, string Status, string Reason,
        uint? TargetMode, uint Selector, string InputKind, bool SelfTarget, bool Recovery,
        int PreparationTenths, int KeepingMaximumTenths, string LinkedRaw, IReadOnlyList<ushort> LinkedChildren,
        IReadOnlyList<ushort> LinkedParents)
    {
        public string PreparationWarningBaseRaw { get; init; } = "";
        public string LinkedAnchorPolicy { get; init; } = "";
        public string ChoiceControllerFamily { get; init; } = "";
        public IReadOnlyList<ushort> ControllerChoices { get; init; } = [];
        public uint? DefinitionClassMask { get; init; }
        public string RegistrationSourceCategory { get; init; } = "historical-source-scope";
        public bool RequiresDedicatedNativeRoute { get; init; }
        public bool ChoiceControllerOnly => InputKind == "current-choice-controller"
            && ChoiceControllerFamily.Length != 0 && ControllerChoices.Count != 0;
        public bool ResourceQueueControllerOnly => InputKind == "current-resource-queue-controller"
            && ChoiceControllerFamily == "book-void-current-native-queue" && ControllerChoices.Count != 0;
        public bool PairedMarkerChoiceOnly => Selector == 27 && ChoiceControllerFamily == "lance-paired-markers";
        public bool ResonanceChoiceOnly => Selector == 27 && ChoiceControllerFamily == "resonance-ordered-notes";
        public string PreparationTimeBoundary => "Current original37 ASCII integer prefix in tenths; raw decimal text is retained. Final held timing remains a server mapping candidate, not an official server duration.";
        public string Boundary => "InputSupported describes a direct native request shape, never server capability or gameplay acceptance. A complete typed choice controller resolves a child before current client dispatch; its classification is not a sent request, accepted child or GUI acceptance. Registration is the actual native snapshot; hidden/linked rows are retained even when no direct input is legal.";
    }
    private sealed record RemainingNativeInput(string Phase, long At, DateTimeOffset Utc, string Hex);
    private sealed record RemainingOrderedResourceGateEvidence(long At, RemainingResourceInputPlan Plan,
        long DroppedFrames)
    {
        public string Boundary => "Exact latest native state and live own-target marker sources immediately before the ordinary request. The current server still authenticates caster/incarnation ownership. This gate neither creates resources nor proves a successful release.";
    }
    private sealed record RemainingProfessionInputEvidence(RemainingProfessionInputPlan Plan,
        PartyCastReceipt? Receipt, string Outcome, string? Error, IReadOnlyList<RemainingNativeInput> Inputs,
        IReadOnlyList<ShieldProbeFrame> Frames, IReadOnlyList<object> ResourcePreparation,
        int DestinyBefore, int DestinyAfter, uint? NativePreparationTenths)
    {
        public bool CooldownWaited { get; init; } = true;
        public bool OrderedResourceGateRequested { get; init; }
        public RemainingOrderedResourceGateEvidence? OrderedResourceGateBeforeSend { get; init; }
        public ShieldProbeFrame? AcceptedPreparationFrame { get; init; }
        public uint ExpectedPreparationContextActor { get; init; }
        public double? RequestToPreparationMs { get; init; }
        public double? RequestedHoldFromPreparationMs { get; init; }
        public double? PreparationToKeyUpMs { get; init; }
        public RemainingNativeInput? PreparationKeyUpInput { get; init; }
        public bool ExplicitHoldRequested { get; init; }
        public bool DirectReleaseRequested { get; init; }
        public object? SelectorPreparation { get; init; }
        public object? DirectReleaseQualification { get; init; }
        public RemainingTemporaryExecutionQualification? TemporaryExecutionQualification { get; init; }
        public IReadOnlyList<RemainingTemporaryQualificationCheck> TemporaryQualificationChecks { get; init; } = [];
        public RemainingTargetGeometry? HostileGeometryBeforeInput { get; init; }
        public RemainingTargetGeometry? HostileGeometryAfterObservation { get; init; }
        public IReadOnlyDictionary<uint, long> ObservedHostileHpDeltas { get; init; } = new Dictionary<uint, long>();
        public RemainingReleaseObservation? ReleaseObservation { get; init; }
        public string HostileHpBoundary => "Each original hostile actor's complete observed HP window, including earlier periodic or other sources. "
            + "Exact parent/child result identity and cast timing are still required for attribution; the primary receipt total is not every target's total.";
        public string Boundary => "Retained real Role and native packets only. No fixture, fabricated registration/resource, direct scene operation, forced damage or success. Linked children remain separate exact-source result identities. Selection clear and keeping stop are control evidence, not damage/resource proof.";
    }

    private static RemainingProfessionInputPlan[] PlanRemainingProfessionInputs(ClientResourceCatalog resources,
        ClientSkillCatalog skills, ClientSpellVariableCatalog variables, uint mask,
        IReadOnlyDictionary<ushort, ushort> learned, IReadOnlySet<ushort>? filter,
        IEnumerable<PlayerSkillDefinition> granted, bool includeActualNativeRegistrations = false)
    {
        var sourceRows = resources.GetAll("C_Spell.ini").Where(row => row.Fields.Length == 87
            && uint.TryParse(row.Fields[33], NumberStyles.None, CultureInfo.InvariantCulture, out var sourceMask)
            && sourceMask == mask && row.ClientId is > 0 and <= ushort.MaxValue).ToArray();
        var parents = sourceRows.Select(row => (Id: checked((ushort)row.ClientId!.Value), Parts: row.Fields[52].Split('$')))
            .Where(row => row.Parts.Length == 3 && ushort.TryParse(row.Parts[0], out _))
            .GroupBy(row => ushort.Parse(row.Parts[0], CultureInfo.InvariantCulture))
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ushort>)group.Select(row => row.Id).Order().ToArray());
        var nativeIds = includeActualNativeRegistrations ? learned.Where(pair => pair.Value > 0
            && skills.GetByClientId(pair.Key) is not null).Select(pair => pair.Key) : Enumerable.Empty<ushort>();
        var ids = sourceRows.Select(row => checked((ushort)row.ClientId!.Value))
            .Concat(granted.Select(skill => skill.SkillId)).Concat(nativeIds).Concat(filter ?? new HashSet<ushort>()).Distinct().Order();
        var linkedDefinitions = new Lazy<ClientTargetedSkillCatalog>(() => new(resources));
        var linkedEffects = new Lazy<CurrentSkillEffectCatalog>(() => new(resources));
        return ids.Select(id =>
        {
            var raw = sourceRows.SingleOrDefault(row => row.ClientId == id);
            var skill = skills.GetByClientId(id);
            IReadOnlyList<string>? fields = raw is not null ? raw.Fields : skill?.Source?.RawFields;
            var requested = filter is null || filter.Contains(id);
            var registered = learned.GetValueOrDefault(id);
            var kind = raw is not null && uint.TryParse(raw.Fields[28], out var sourceKind) ? sourceKind : skill?.Kind ?? 0;
            var mode = skill?.Targeting?.TargetMode;
            var selector = fields is { Count: 87 } && uint.TryParse(fields[31], out var selected) ? selected : 0;
            var linkedRaw = fields is { Count: 87 } ? fields[52] : "";
            var linked = Array.Empty<ushort>();
            var linkedAnchorPolicy = "";
            var linkedParents = parents.GetValueOrDefault(id) ?? [];
            var inputKind = "ordinary";
            var controllerFamily = ""; IReadOnlyList<ushort> controllerChoices = [];
            var prep = 0; var keep = 0; string? unsupported = null;
            var self = mode is 1 or 2 or 3;
            var recovery = fields is { Count: 87 } && fields[54] == "7" && mode is 3 or 4;
            var dedicated = includeActualNativeRegistrations && skill is not null
                && (JumpRequests.IsBuiltInMovement(id) || id == EidolonPackets.SummonSkill
                    || skill.ClassMask == 0 && skills.Definitions.Any(definition => definition.SkillId == id && definition.ClassMask == 0));
            if (dedicated) unsupported = "current-initial-common-ability-requires-dedicated-native-route";
            else if (raw is null && skill?.ClassMask != 0 && skill?.ClassMask != mask
                && !(includeActualNativeRegistrations && registered > 0 && skill is not null))
                unsupported = "requested-id-has-no-current-profession-or-grant-source";
            else if (skill is null) unsupported = linkedParents.Count > 0
                ? "indirect-linked-source-without-direct-panel-definition" : "source-kind-has-no-player-input-definition";
            else if (fields is not { Count: 87 }) unsupported = "current-source-layout-unavailable";
            else if (mode is null or > 5) unsupported = "target-mode-has-no-current-native-input-mapping";
            else
            {
                try { _ = variables.GetByClientId(id); }
                catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                { unsupported = "current-variable-shape-unavailable/" + error.Message; }
                if (unsupported is null && IsBookReleaseController(skill, variables))
                {
                    controllerChoices = variables.BookVoid.Definition.GeneratedSkills;
                    controllerFamily = "book-void-current-native-queue";
                    inputKind = "current-resource-queue-controller";
                }
                if (unsupported is null && selector == 28)
                {
                    try
                    {
                        var data = variables.GetByClientId(id);
                        if (data is not { DefinitionSelectorRaw: 28, TargetModeRaw: 4 }
                            || kind is not (2 or 18) || fields[3] is not ("" or "0" or "-1")
                            || fields[38] is not ("" or "0") || fields[62].Length != 0
                            || fields.Skip(65).Take(3).Any(value => value is not ("" or "0")))
                            throw new InvalidDataException("choice-controller-current-panel-shape-unqualified");
                        if (data.WeaponClassMask == ClientResonanceStringCatalog.ClassMask)
                        { controllerChoices = variables.Resonance.ReleaseChoices(id); controllerFamily = "resonance-ordered-notes"; }
                        else if (data.WeaponClassMask == skills.Classes.Single(value => value.Name == "魔枪").ClassMask)
                        { controllerChoices = variables.Lance.ReleaseChoices(id); controllerFamily = "lance-paired-markers"; }
                        else throw new InvalidDataException("selector28-has-no-qualified-choice-controller-family");
                        inputKind = "current-choice-controller";
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                    { unsupported = "current-choice-controller-unqualified/" + error.Message; }
                }
                if (unsupported is null && includeActualNativeRegistrations && selector == 27
                    && skill.ClassMask == skills.Classes.Single(value => value.Name == "魔枪").ClassMask)
                {
                    try
                    {
                        _ = variables.Lance.Get(id);
                        controllerFamily = "lance-paired-markers";
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                    { unsupported = "current-paired-marker-choice-unqualified/" + error.Message; }
                }
                if (unsupported is null && includeActualNativeRegistrations && selector == 27
                    && skill.ClassMask == ClientResonanceStringCatalog.ClassMask)
                {
                    try
                    {
                        _ = variables.Resonance.Get(id);
                        controllerFamily = "resonance-ordered-notes";
                    }
                    catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
                    { unsupported = "current-ordered-note-choice-unqualified/" + error.Message; }
                }
                var held = selector == 34 || (skill.Flags & (1UL << 34)) != 0;
                var ordinaryPreparation = PlayerSkillPreparationPolicy.IsOrdinary(skill.Kind, skill.Flags, fields);
                if (held || ordinaryPreparation)
                {
                    if (!CurrentSpellWarningBaseTime.TryReadTenths(fields[36], out prep) || prep is < 1 or > 300)
                        unsupported ??= "preparation-warning-base-prefix-outside-30-second-input-bound/" + fields[36];
                    inputKind = selector == 34 ? "starball-selection-key-up" : held ? "held-full-key-up" : "ordinary-preparation";
                }
                if ((skill.Flags & (1UL << 36)) != 0)
                {
                    if (!int.TryParse(fields[79].Split(';')[0], NumberStyles.None, CultureInfo.InvariantCulture, out keep)
                        || keep is < 1 or > short.MaxValue) unsupported ??= "keeping-limit-current-source-unavailable";
                    inputKind = "keeping-and-native-stop";
                }
                else if ((skill.Flags & (1UL << 41)) != 0 && fields[34] is not ("" or "0"))
                {
                    // Form keeping has no key0 time cap. Its form/resource
                    // remains real; the diagnostic sends an explicit bounded
                    // key-up rather than inventing a server duration.
                    inputKind = "keeping-and-native-stop";
                }
                if (selector is 35 or 36) inputKind = "starball-resource-release";
                if (linkedRaw.Length != 0)
                {
                    var parts = linkedRaw.Split('$');
                    if (parts.Length != 3 || !ushort.TryParse(parts[0], out var child) || child == 0
                        || !ushort.TryParse(parts[1], out var limit) || limit == 0 || parts[2] is not ("0" or "1"))
                        unsupported ??= "linked-control-compound-not-supported/" + linkedRaw;
                    else
                    {
                        linked = [child]; // A reference is not direct child input or fabricated registration.
                        if (parts[2] == "1")
                            try
                            {
                                if (limit != 1) throw new InvalidDataException("linked-target-anchor-limit-unqualified");
                                // Formula1 is a static shape probe only. The real
                                // cast still uses its actual positive learned
                                // state, qualified formula, resource and owner.
                                var parent = linkedDefinitions.Value.GetTriggered(id, 1, out var parentReason)
                                    ?? throw new InvalidDataException(parentReason);
                                var targetChild = linkedDefinitions.Value.GetTriggered(child, 1, out var childReason)
                                    ?? throw new InvalidDataException(childReason);
                                _ = CandidateLinkedTargetAnchor.Read(parent, targetChild, linkedEffects.Value.Programs.Get);
                                foreach (var root in parent.EffectIds)
                                    linkedEffects.Value.Programs.CommandFactory.QualifyAttackTriggerGraph(
                                        linkedEffects.Value.Programs.GetDefinition(root).Definition
                                            ?? throw new InvalidDataException("linked-target-anchor-parent-source-unavailable"));
                                linkedAnchorPolicy = "Current complete relay/pull graph; explicit target-anchor local candidate. Input shape only; published victims/actual movement remain runtime evidence.";
                            }
                            catch (Exception exception) when (exception is InvalidDataException or FormatException or OverflowException)
                            { unsupported ??= "linked-target-anchor-input-unqualified/" + exception.Message; }
                    }
                }
            }
            return new RemainingProfessionInputPlan(id, skill?.Name ?? (fields is { Count: 87 }
                    ? fields[ClientSpellFieldEvidence.NameIndex] : "missing-current-source"), kind, registered, requested,
                unsupported is null && controllerChoices.Count == 0,
                !requested ? "SkippedFilter" : unsupported is not null ? "UnsupportedInput"
                    : inputKind == "current-resource-queue-controller" ? "ResourceQueueControllerUseActualTail"
                    : controllerChoices.Count != 0 ? "ChoiceControllerUseActualChild"
                    : selector == 27 && controllerFamily == "lance-paired-markers" ? "PairedMarkerChoiceNeedsQualifiedTemporarySource"
                    : selector == 27 && controllerFamily == "resonance-ordered-notes" ? "ResonanceChoiceNeedsQualifiedTemporarySource"
                    : registered == 0 ? "NotRegisteredAtPlanning" : "PlannedInput",
                unsupported ?? (inputKind == "current-resource-queue-controller"
                    ? "current-resource-controller-resolves-actual-S37227-tail-before-native-dispatch"
                    : controllerChoices.Count != 0 ? "current-selector28-resolves-qualified-child-before-native-dispatch"
                    : selector == 27 && controllerFamily == "lance-paired-markers"
                        ? "requires-current-positive-controller-and-exact-owned-paired-markers"
                    : selector == 27 && controllerFamily == "resonance-ordered-notes"
                        ? "requires-current-positive-controller-and-exact-owned-ordered-notes"
                    : registered == 0 ? "requires-actual-positive-native-registration-at-input-time" : "native-input-shape-planned"),
                mode, selector, inputKind, self || recovery, recovery, prep, keep, linkedRaw, linked, linkedParents)
            { PreparationWarningBaseRaw = fields is { Count: 87 } ? fields[36] : "", LinkedAnchorPolicy = linkedAnchorPolicy,
                ChoiceControllerFamily = controllerFamily, ControllerChoices = controllerChoices,
                RequiresDedicatedNativeRoute = dedicated,
                DefinitionClassMask = skill?.ClassMask,
                RegistrationSourceCategory = !includeActualNativeRegistrations ? "historical-source-scope"
                    : skill is null ? "current-source-without-input-definition"
                    : skill.ClassMask == mask ? "current-profession-definition"
                    : skill.ClassMask == 0 ? registered > 0 ? "actual-native-common-definition-origin-unresolved" : "common-definition-not-currently-registered"
                    : registered > 0 ? "actual-native-other-profession-definition-origin-unresolved" : "other-profession-definition-not-currently-registered" };
        }).ToArray();
    }

    private sealed partial class Role
    {
        internal async Task<RemainingProfessionInputEvidence> CastRemainingProfessionInput(PlayerSkillDefinition skill,
            RemainingProfessionInputPlan plan, uint[] hostileTargets, string phase, int milliseconds,
            ClientSkillCatalog skills, ClientSpellVariableCatalog variables, int starballPoints, bool waitCooldown = true,
            int? explicitHoldMilliseconds = null, bool selectHostileAfterHeld = false,
            RemainingResourceProbe? selectorPreparationProbe = null,
            RemainingTemporaryExecutionQualification? temporaryQualification = null,
            RemainingResourceProbe? orderedResourceProbe = null, ushort? orderedResourceActualLevel = null)
        {
            var selectorPreparationOptions = ReadRemainingSelectorPreparationOptions();
            if (selectorPreparationOptions.Enabled)
            {
                Require(waitCooldown && explicitHoldMilliseconds is null && !selectHostileAfterHeld
                    && selectorPreparationProbe is not null && temporaryQualification is null
                    && orderedResourceProbe is null && orderedResourceActualLevel is null,
                    "Selector preparation cannot mix a second hold/selection or missing exact zone resource observer.");
                return await CastRemainingSelectorPreparation(skill, plan, hostileTargets, phase, milliseconds,
                    skills, variables, selectorPreparationOptions, selectorPreparationProbe!);
            }
            var inputs = new List<RemainingNativeInput>();
            var frames = new ConcurrentQueue<ShieldProbeFrame>();
            var preparations = new List<object>();
            var temporaryChecks = new List<RemainingTemporaryQualificationCheck>();
            var target = plan.SelfTarget ? checked((uint)Character.Id) : hostileTargets[0];
            // S40994 field40 is the admitted target context, not invariably
            // the caster. Centered self inputs use the owner; hostile held
            // inputs must match this request's actual selected target.
            var expectedPreparationContext = plan.TargetMode <= 3 ? checked((uint)Character.Id) : target;
            var destinyBefore = StarballDestiny;
            RemainingNativeInput? main = null;
            PartyPositionPreparation? position = null;
            uint? nativePreparation = null;
            ShieldProbeFrame? acceptedPreparationFrame = null;
            RemainingNativeInput? preparationKeyUpInput = null;
            RemainingNativeInput? keepingStopInput = null;
            double? requestToPreparationMs = null, requestedHoldFromPreparationMs = null, preparationToKeyUpMs = null;
            RemainingTargetGeometry? hostileGeometryBeforeInput = null;
            RemainingReleaseContext? releaseContext = null;
            RemainingReleaseObservation? releaseObservation = null;
            RemainingOrderedResourceGateEvidence? orderedResourceGateBeforeSend = null;
            long releaseDroppedFrames = 0;
            var releaseFrameCount = 0;
            var directReleaseText = Environment.GetEnvironmentVariable("HXSY_REMAINING_DIRECT_RELEASE");
            var directReleaseRequested = directReleaseText == "1";
            object? directReleaseQualification = null;
            ushort? directVariantSkill = null;
            string outcome = "not-sent"; string? error = null;
            using var watch = PartyWire.Observe(packet =>
            {
                if (IsWhipFrame(Id(packet)) || Id(packet) is SceneEntityPackets.MoveMessage
                    or SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage or RequestFailurePackets.FailureMessage
                    or CharacterResourcePackets.ClassResourceMessage or 49261 or 51698 or 37227 or 39648
                    || RemainingReleaseAcceptanceEnabled && IsRemainingCastCostInventoryMessage(Id(packet)))
                {
                    if (!RemainingReleaseAcceptanceEnabled || Interlocked.Increment(ref releaseFrameCount) <= 32768)
                        frames.Enqueue(new(Stopwatch.GetTimestamp(), Id(packet), Convert.ToHexString(packet)));
                    else Interlocked.Increment(ref releaseDroppedFrames);
                }
                if (Id(packet) == RequestFailurePackets.FailureMessage) PartyWire.AcknowledgeExpectedFailure(packet);
                return false;
            }, 1);
            try
            {
                if (temporaryQualification is not null)
                    RequireRemainingTemporaryExecutionQualification(skill, temporaryQualification, variables,
                        "prepare", temporaryChecks);
                Require(plan.InputSupported && plan.Requested && (partyLearned.GetValueOrDefault(skill.SkillId) > 0
                    || temporaryQualification is not null),
                    "Remaining native input has no actual positive registration or mapped source shape.");
                Require((orderedResourceProbe is null) == (orderedResourceActualLevel is null),
                    "Ordered resource gating needs its actual profile level and exact current Role observer together.");
                Require(orderedResourceProbe is null || waitCooldown && plan.InputKind == "ordinary"
                    && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !directReleaseRequested
                    && temporaryQualification is null && RemainingReleaseAcceptanceEnabled,
                    "Ordered resource gating retains an ordinary positive permanent input without a second dispatch family.");
                Require(temporaryQualification is null || !directReleaseRequested && explicitHoldMilliseconds is null
                    && !selectHostileAfterHeld && plan.InputKind == "ordinary",
                    "A qualified temporary source cannot mix direct flags, held modes or a second dispatch family.");
                var repeat = variables.GetByClientId(skill.SkillId);
                Require(waitCooldown || repeat is { DefinitionSelectorRaw: 0 }
                    && (repeat.DefinitionFlagsRaw & (1UL << 42)) != 0 && repeat.Variables.Count == 3
                    && repeat.Variables.Keys.All(key => key <= 2) && repeat.Variables.Values.All(value => value.Count == 1),
                    "Skipping cooldown wait is an explicit complete repeat-window probe only.");
                if (waitCooldown) await WaitNativeProbeCooldown(skill);
                if (!plan.SelfTarget) position = await PreparePartyPosition(skill, target, phase);
                await SelectPartyTarget(target);
                if (plan.Selector is 35 or 36 && StarballDestiny < starballPoints)
                {
                    var generator = skills.Definitions.Where(candidate => candidate.ClassMask == Character.ClassId
                        && partyLearned.GetValueOrDefault(candidate.SkillId) > 0
                        && variables.GetByClientId(candidate.SkillId)?.DefinitionSelectorRaw == 33
                        && candidate.Targeting?.TargetMode is 0 or 4).OrderBy(candidate => candidate.SkillId).FirstOrDefault();
                    if (generator is null) outcome = "SkippedResourcePrerequisite/no-registered-selector33-generator";
                    else
                    {
                        await PreparePartyPosition(generator, hostileTargets[0], phase + "/native-destiny-producer");
                        await SelectPartyTarget(hostileTargets[0]);
                        preparations.AddRange(await GatherStarballDestiny(generator, hostileTargets[0], starballPoints, milliseconds));
                        outcome = StarballDestiny >= starballPoints ? "native-resource-prepared" : "SkippedResourcePrerequisite/destiny-not-established";
                    }
                    if (StarballDestiny < starballPoints)
                        return Evidence(null);
                    await WaitNativeProbeCooldown(skill);
                    await SelectPartyTarget(target);
                }
                destinyBefore = StarballDestiny;
                if (temporaryQualification is not null)
                    RequireRemainingTemporaryExecutionQualification(skill, temporaryQualification, variables,
                        "after-waits", temporaryChecks);
                Require(partyLearned.GetValueOrDefault(skill.SkillId) > 0 || temporaryQualification is not null,
                    "Remaining native registration expired during cooldown, positioning or resource preparation.");
                if (RemainingReleaseAcceptanceEnabled) releaseContext = PrepareRemainingReleaseContext(skill,
                    actualParent: temporaryQualification?.Controller,
                    keepingInput: plan.InputKind == "keeping-and-native-stop");
                var opcode = plan.TargetMode <= 3 ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
                Require(directReleaseText is null or "" or "0" or "1", "Direct release accepts only an explicit boolean switch.");
                var requestControl = (ushort)0;
                if (directReleaseRequested)
                {
                    var sourceVariables = variables.GetByClientId(skill.SkillId);
                    Require(plan.InputKind == "ordinary" && explicitHoldMilliseconds is null && !selectHostileAfterHeld
                        && sourceVariables is { DefinitionSelectorRaw: 8, Variables.Count: 1 }
                        && sourceVariables.Variables.TryGetValue(1, out var variants) && variants.Count == 1
                        && variants[0] is > 0 and <= ushort.MaxValue,
                        "Direct release requires one complete current selector8 master/variant source; no generic forced flag.");
                    var variantId = checked((ushort)sourceVariables!.First(1)!.Value);
                    var definitions = new ClientTargetedSkillCatalog(Resources());
                    var actualRank = partyLearned[skill.SkillId];
                    var normal = definitions.Get(skill.SkillId, actualRank, out var normalReason)
                        ?? throw new InvalidDataException(normalReason);
                    var variant = definitions.Get(variantId, actualRank, out var variantReason)
                        ?? throw new InvalidDataException(variantReason);
                    Require(normal.Kind is 2 or 18 && variant.Kind == normal.Kind && normal.Kind == skill.Kind
                        && skill.ClassMask == Character.ClassId && sourceVariables.WeaponClassMask == skill.ClassMask
                        && normal.WeaponMask == skill.ClassMask && variant.WeaponMask == normal.WeaponMask
                        && variant.TargetMode == normal.TargetMode && normal.TargetMode == plan.TargetMode
                        && skill.Source is { RawFields.Count: 87 } source && source.SourceSha256 == sourceVariables.SourceSha256
                        && source.SourceRow == sourceVariables.SourceRow && sourceVariables.DefinitionFlagsRaw == skill.Flags,
                        "Direct release current selector8 master/variant lineage differs.");
                    Require(RemainingReleaseAcceptanceEnabled, "Explicit direct release requires the continuous modern release observer.");
                    var sourcePreparationMilliseconds = releaseContext?.Timing.PreparationMilliseconds;
                    if (releaseContext is not null)
                    {
                        // Selector8 source preparation belongs to the held path.
                        // Explicit current bit0 selects its normal immediate path;
                        // preserve original source duration as separate evidence.
                        var directTiming = releaseContext.Timing with { PreparationMilliseconds = 0 };
                        releaseContext = releaseContext with { Timing = directTiming,
                            ConcurrentMovement = DescribeRemainingConcurrentMovement(normal, directTiming, keeping: false) };
                    }
                    requestControl = CombatRequests.DirectReleaseFlag;
                    directVariantSkill = variantId;
                    directReleaseQualification = new { RequestedMaster = skill.SkillId, VariantSource = variantId,
                        SourcePreparationMilliseconds = sourcePreparationMilliseconds, PreparationBaseRaw = normal.RawFields[36],
                        ActualNativeRank = actualRank, sourceVariables.SourceSha256, sourceVariables.SourceRow,
                        Selector = sourceVariables.DefinitionSelectorRaw, normal.Kind, normal.WeaponMask, normal.TargetMode,
                        Control = requestControl,
                        Boundary = "Explicit immediate master input through current selector8 direct flag only. The variant is source qualification, not an executed child or full charge/resource acceptance." };
                }
                var packet = new PacketWriter(opcode).U16(skill.SkillId).U32(plan.TargetMode <= 3 ? 0 : target).U16(requestControl).Build();
                hostileGeometryBeforeInput = CaptureRemainingTargetGeometry(hostileTargets);
                if (temporaryQualification is not null)
                    RequireRemainingTemporaryExecutionQualification(skill, temporaryQualification, variables,
                        "before-send", temporaryChecks);
                remainingScytheSummons?.BeforeInput(skill);
                if (orderedResourceProbe is not null)
                {
                    // This is deliberately after cooldown, positioning, target
                    // selection and all synchronous dispatch preparation. No
                    // await may be inserted between this check and Send.
                    var resourceGate = PlanRemainingResourceInput(orderedResourceProbe, skills, variables,
                        skill.SkillId, orderedResourceActualLevel!.Value);
                    orderedResourceGateBeforeSend = new(Stopwatch.GetTimestamp(), resourceGate,
                        orderedResourceProbe.DroppedFrames);
                    Require(orderedResourceGateBeforeSend.DroppedFrames == 0,
                        "ordered-resource-gate-frame-overflow; no prerequisite or absence claim");
                    Require(resourceGate.CanSend && resourceGate.ResourcePrerequisiteObserved
                        && resourceGate.ResourceBefore is not null && !resourceGate.Indirect
                        && resourceGate.Requested == skill.SkillId && resourceGate.ExpectedExecutionSkill == skill.SkillId
                        && resourceGate.Parent == skill.SkillId
                        && resourceGate.ParentRegisteredValue == partyLearned.GetValueOrDefault(skill.SkillId)
                        && resourceGate.TargetMode == plan.TargetMode && resourceGate.Selector == plan.Selector,
                        "ordered-resource-gate-not-ready/" + resourceGate.Reason);
                }
                main = await Send(packet, phase + "/actual-input");
                remainingScytheSummons?.BindRequest(skill, main);
                Volatile.Write(ref partyLastCastAt, main.At);
                outcome = "native-input-sent";
                var observation = milliseconds;
                if (plan.InputKind is "held-full-key-up" or "starball-selection-key-up")
                {
                    var waitAt = Stopwatch.GetTimestamp(); byte[]? start = null;
                    var preparationRejected = false;
                    while (acceptedPreparationFrame is null && !preparationRejected
                        && Stopwatch.GetElapsedTime(waitAt).TotalMilliseconds < 5000)
                    {
                        foreach (var frame in frames.Where(frame => frame.At >= main.At && frame.Opcode == SkillCastPackets.StartMessage))
                        {
                            var value = Convert.FromHexString(frame.Hex);
                            if (value.Length != 14 || BinaryPrimitives.ReadUInt16LittleEndian(value.AsSpan(2)) != skill.SkillId) continue;
                            if (value[12] == 0) { preparationRejected = true; break; }
                            if (BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(8)) != expectedPreparationContext) continue;
                            if (BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(4)) == 0) continue; // InstantStart is not preparing.
                            acceptedPreparationFrame = frame; start = value; break;
                        }
                        if (acceptedPreparationFrame is null && !preparationRejected) await Task.Delay(15);
                    }
                    if (acceptedPreparationFrame is { } preparationFrame && start is not null)
                    {
                        nativePreparation = BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(4));
                        Require(nativePreparation is > 0 and <= 300, "Actual preparation is outside the bounded current input shape.");
                        var hold = explicitHoldMilliseconds ?? (plan.Selector == 34 ? Math.Min(500, checked((int)nativePreparation.Value * 100 - 25))
                            : checked((int)nativePreparation.Value * 100 + 250));
                        requestToPreparationMs = Stopwatch.GetElapsedTime(main.At, preparationFrame.At).TotalMilliseconds;
                        requestedHoldFromPreparationMs = hold;
                        // Resource/catalog/scene admission can delay S40994.
                        // Only the actual accepted preparing frame starts this
                        // client hold, for both full charge and partial selection.
                        while (hold - Stopwatch.GetElapsedTime(preparationFrame.At).TotalMilliseconds is > 0 and var remainingHold)
                            await Task.Delay(TimeSpan.FromMilliseconds(remainingHold));
                        preparationKeyUpInput = await Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/actual-key-up");
                        var heldMilliseconds = Stopwatch.GetElapsedTime(preparationFrame.At, preparationKeyUpInput.At).TotalMilliseconds;
                        preparationToKeyUpMs = heldMilliseconds;
                        Require(heldMilliseconds >= hold, "Actual key-up was sent before its accepted preparation hold elapsed.");
                        outcome = explicitHoldMilliseconds is not null ? "explicit-held-and-key-up-sent"
                            : plan.Selector == 34 ? "selection-preparation-and-key-up-sent" : "full-held-and-key-up-sent";
                        if (selectHostileAfterHeld)
                        {
                            Require(hostileTargets.Length == 1 && PartyTargetAlive(hostileTargets[0]),
                                "Post-release selection requires the actual live observation target.");
                            await Send(new PacketWriter(TargetSelectionRequests.SelectionMessage).U32(hostileTargets[0]).Build(),
                                phase + "/actual-post-release-target-selection");
                        }
                    }
                    else outcome = preparationRejected ? "preparation-rejected" : "preparation-not-observed";
                }
                if (plan.InputKind == "keeping-and-native-stop")
                {
                    await Task.Delay(plan.KeepingMaximumTenths > 0
                        ? Math.Min(2000, checked(plan.KeepingMaximumTenths * 100)) : 2000);
                    keepingStopInput = await Send(new PacketWriter(CombatRequests.StopKeepingMessage).Build(), phase + "/actual-keeping-stop");
                    outcome = "keeping-input-and-stop-sent";
                }
                if (plan.PreparationTenths > 0 && plan.InputKind == "ordinary-preparation")
                    observation = Math.Max(observation, checked(plan.PreparationTenths * 100 + 1500));
                if (releaseContext is null) await Task.Delay(observation);
                else releaseObservation = await ObserveRemainingReleaseWindow(releaseContext, main, skill.SkillId,
                    expectedPreparationContext, () => frames.ToArray(), () => Interlocked.Read(ref releaseDroppedFrames), observation,
                    keepingStopInput);
                if (directReleaseRequested)
                {
                    Require(releaseObservation?.Accepted is not null, "Direct input has no exact native acceptance.");
                    var directEnd = releaseObservation!.EndedAt;
                    var directFrames = frames.Where(frame => frame.At >= main.At && frame.At <= directEnd).ToArray();
                    var directStarts = directFrames.Where(frame => frame.Opcode == SkillCastPackets.StartMessage)
                        .Where(frame => Convert.FromHexString(frame.Hex) is { Length: >= 4 } raw
                            && BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(2)) == skill.SkillId).ToArray();
                    Require(directStarts.Length == 1 && directStarts[0] == releaseObservation.Accepted,
                        "Direct master must have exactly one exact native InstantStart in this whole input window.");
                    var opposite = directVariantSkill ?? throw new InvalidDataException("Direct current variant source is absent.");
                    var directActions = directFrames.Select(frame => ReadHolyAction(Convert.FromHexString(frame.Hex), frame.At))
                        .Where(action => action is not null).ToArray();
                    Require(!directActions.Any(action => action!.Skill == opposite)
                        && !directFrames.Any(frame => frame.Opcode == SkillCastPackets.StartMessage
                            && Convert.FromHexString(frame.Hex) is { Length: >= 4 } raw
                            && BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(2)) == opposite),
                        "Explicit direct normal input also produced its held variant start/action.");
                    var directMasterActions = directActions.Where(action => action!.Skill == skill.SkillId).ToArray();
                    Require(directMasterActions.Length > 0 && directMasterActions.Select(action => action!.Cast).Distinct().Count() == 1,
                        "Direct normal input needs one real master cast, not zero or several native casts.");
                    var directAccepted = Convert.FromHexString(releaseObservation.Accepted!.Hex);
                    Require(directAccepted.Length == 14 && BinaryPrimitives.ReadUInt16LittleEndian(directAccepted) == SkillCastPackets.StartMessage
                        && BinaryPrimitives.ReadUInt16LittleEndian(directAccepted.AsSpan(2)) == skill.SkillId
                        && BinaryPrimitives.ReadUInt32LittleEndian(directAccepted.AsSpan(4)) == 0
                        && BinaryPrimitives.ReadUInt32LittleEndian(directAccepted.AsSpan(8)) == 0
                        && directAccepted[12] == 1 && directAccepted[13] == 0,
                        "Direct input did not receive its exact zero-preparation InstantStart packet.");
                }
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                outcome = "input-error"; error = failure.ToString();
                // An independently rejected direct packet cannot leave the
                // diagnostic summary green merely because the time window ran.
                // Preserve the original frames, timing and exact error.
                if (directReleaseRequested && releaseObservation is not null)
                    releaseObservation = releaseObservation with { WindowComplete = false,
                        Reason = "direct-input-error/" + failure.Message };
            }
            var receipt = main is null ? null : CaptureNativeSkillInput(skill, target, phase, main.At, main.Utc, main.Hex,
                frames.ToArray(), Stopwatch.GetTimestamp(),
                observationScope: SelectRemainingReceiptObservationScope(releaseContext, target, hostileTargets))
                with { PositionPreparation = position,
                    ObservationInterrupted = RemainingReleaseAcceptanceEnabled && releaseObservation is not { WindowComplete: true, DroppedFrames: 0 } };
            return Evidence(receipt);

            async Task<RemainingNativeInput> Send(byte[] packet, string label)
            {
                var input = new RemainingNativeInput(label, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet));
                inputs.Add(input); await PartyWire.Send(packet); return input;
            }
            RemainingProfessionInputEvidence Evidence(PartyCastReceipt? receipt) => new(plan, receipt, outcome, error,
                inputs.ToArray(), frames.ToArray(), preparations.ToArray(), destinyBefore, StarballDestiny, nativePreparation)
                { CooldownWaited = waitCooldown, AcceptedPreparationFrame = acceptedPreparationFrame,
                    OrderedResourceGateRequested = orderedResourceProbe is not null,
                    OrderedResourceGateBeforeSend = orderedResourceGateBeforeSend,
                    ReleaseObservation = releaseObservation,
                    ExpectedPreparationContextActor = expectedPreparationContext,
                    RequestToPreparationMs = requestToPreparationMs, RequestedHoldFromPreparationMs = requestedHoldFromPreparationMs,
                    PreparationToKeyUpMs = preparationToKeyUpMs, PreparationKeyUpInput = preparationKeyUpInput,
                    ExplicitHoldRequested = explicitHoldMilliseconds is not null,
                    DirectReleaseRequested = directReleaseRequested, DirectReleaseQualification = directReleaseQualification,
                    TemporaryExecutionQualification = temporaryQualification,
                    TemporaryQualificationChecks = temporaryChecks.ToArray(),
                    HostileGeometryBeforeInput = hostileGeometryBeforeInput,
                    HostileGeometryAfterObservation = CaptureRemainingTargetGeometry(hostileTargets),
                    ObservedHostileHpDeltas = receipt is null ? new Dictionary<uint, long>()
                        : hostileTargets.ToDictionary(actor => actor,
                            actor => receipt.HpFrames.Where(frame => frame.Actor == actor).Sum(frame => frame.Value)) };
        }
    }
}
