using System.Collections.Concurrent;
using System.Buffers.Binary;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    // This entry uses only retained real identities. It never creates a fixture
    // or deletes business data. A rejected skill remains a failed matrix row.
    internal static Task SixProfessionBatch() => RunProfessionBatch(remaining: false);
    internal static Task RemainingProfessionBatch() => RunProfessionBatch(remaining: true);

    private static async Task RunProfessionBatch(bool remaining)
    {
        // The explicit complete-release mode is independent of the historical
        // remaining11/six roster split. All release runs share the existing
        // HXSY_REMAINING_* input controls and one native execution pipeline.
        var releaseAcceptance = RemainingReleaseAcceptanceEnabled;
        var scytheSummonOptions = ReadRemainingScytheSummonOptions();
        var sharedInputMode = remaining || releaseAcceptance;
        var selectorPreparationOptions = ReadRemainingSelectorPreparationOptions();
        string? Env(string name) => Environment.GetEnvironmentVariable(sharedInputMode
            ? name.Replace("HXSY_SIX_", "HXSY_REMAINING_", StringComparison.Ordinal) : name);
        var workspace = Directory.GetCurrentDirectory();
        var assembly = ReadBossAssemblyPoint();
        var evidence = Path.GetFullPath(Env("HXSY_SIX_PROFESSION_EVIDENCE")
            ?? Path.Combine("work", "logs", DateTimeOffset.Now.ToString("yyyyMMdd"),
                (releaseAcceptance ? "profession-release-native-" : remaining ? "remaining-profession-native-" : "six-profession-native-")
                + DateTimeOffset.UtcNow.ToString("HHmmss")));
        Directory.CreateDirectory(evidence);
        var resources = Resources();
        var skills = new ClientSkillCatalog(resources);
        var selected = Env("HXSY_SIX_PROFESSION");
        var releaseRoute = releaseAcceptance ? RetainedSkillAcceptanceRosterCatalog.Resolve(resources, selected) : null;
        var professions = releaseRoute?.Professions ?? (remaining ? GetRemainingProfessionSelections(resources)
            : RetainedSkillAcceptanceRosterCatalog.OriginalSix(resources));
        var journalName = releaseRoute?.JournalName ?? (remaining ? RemainingProfessionJournalName
            : RetainedSkillAcceptanceRosterCatalog.SixProfessionJournalName);
        var lanceMask = skills.Classes.Single(c => c.Name == "魔枪").ClassMask;
        await using var roster = new PersistentCombatRoster(workspace, 1, professions, journalName, readExistingOnly: true);
        var members = roster.LoadExisting();
        if (selected is { Length: > 0 })
        {
            var mask = releaseRoute?.ClassMask ?? professions.Single(p => p.Key == selected
                || skills.Classes.Single(c => c.ClassMask == p.Mask).Name == selected).Mask;
            members = members.Where(m => m.Character.ClassId == mask).ToArray();
        }
        Require(!releaseAcceptance || members.Count == 1 && members[0].Character.ClassId == releaseRoute!.ClassMask,
            "Release acceptance must select exactly its existing retained profession from the original complete journal group.");
        var branch = short.TryParse(Env("HXSY_SIX_BRANCH"), out var configured) ? configured : (short)1;
        Require(branch is >= 0 and <= 1, "Native batch requires the actual left or right specialization.");
        var filter = Env("HXSY_SIX_SKILLS")?.Split(',').Select(ushort.Parse).ToHashSet();
        var admissionOnly = Env("HXSY_SIX_ADMISSION_ONLY") == "1";
        var dedicatedRoutes = sharedInputMode && Env("HXSY_SIX_DEDICATED_ROUTES") == "1";
        Require(!dedicatedRoutes || !admissionOnly && releaseAcceptance && filter is { Count: > 0 }
            && members.Count == 1, "Dedicated route acceptance requires one retained role and explicit actual input keys.");
        var targetCountRaw = sharedInputMode ? Env("HXSY_SIX_TARGET_COUNT") : null;
        var targetCount = targetCountRaw is null ? 1 : int.Parse(targetCountRaw);
        Require(targetCount is >= 1 and <= 5 && (!admissionOnly || targetCount == 1),
            "Remaining target count must be1..5; admission-only cannot request additional actors.");
        var targetSpacingRaw = sharedInputMode ? Env("HXSY_SIX_TARGET_SPACING") : null;
        var targetSpacing = targetSpacingRaw is null ? 0 : float.Parse(targetSpacingRaw,
            System.Globalization.CultureInfo.InvariantCulture);
        Require(float.IsFinite(targetSpacing) && (targetSpacing == 0 || targetSpacing is >= 2 and <= 4),
            "Remaining target spacing must be0(default) or finite2..4.");
        Require(targetSpacing == 0 || !admissionOnly && targetCount >= 2,
            "Separated remaining target layout requires an actual combat admission and2..5 targets.");
        var repetitions = int.TryParse(Env("HXSY_SIX_REPEATS"), out var repeatCount)
            ? repeatCount : 1;
        Require(repetitions is >= 1 and <= 36, "Native input repetitions must be bounded to 1..36.");
        Require(repetitions == 1 || !admissionOnly && members.Count == 1 && filter is { Count: > 0 },
            "Repeated native inputs require one retained profession and an explicit skill filter.");
        var roadSelection = Env("HXSY_SIX_ROAD_NODES")?.Split(',').Select(uint.Parse).ToArray();
        var resetRoad = Env("HXSY_SIX_ROAD_RESET") == "1";
        var waitHolyFull = Env("HXSY_SIX_WAIT_HOLY_FULL") == "1";
        Require(!waitHolyFull || members.All(m => m.Character.ClassId == professions.Single(p => p.Key == "holy").Mask),
            "Waiting for Holy charge requires selecting only the actual Holy Sword member.");
        Require(!resetRoad || roadSelection is not null, "A native Road reset requires an explicit retained replacement selection.");
        Require(!admissionOnly || roadSelection is null, "Admission-only cannot alter Road selections.");
        var observeMilliseconds = int.TryParse(Env("HXSY_SIX_OBSERVE_MS"), out var observation)
            ? observation : 4000;
        Require(observeMilliseconds >= 1000 && observeMilliseconds <= (sharedInputMode ? 45000 : 30000),
            "Native skill observation must be bounded to 1000..30000ms (remaining-profession lifecycle probes: 45000ms).");
        var explicitHoldRaw = sharedInputMode ? Env("HXSY_SIX_HELD_MS") : null;
        int? explicitHoldMilliseconds = explicitHoldRaw is null ? null : int.Parse(explicitHoldRaw);
        Require(explicitHoldMilliseconds is null or >= 1 and <= 30000,
            "An explicit accepted-preparation hold must be bounded to 1..30000ms.");
        Require(explicitHoldMilliseconds is null || !admissionOnly && members.Count == 1 && filter is { Count: 1 },
            "An explicit hold requires one retained profession and one exact requested skill.");
        var selectHostileAfterHeld = sharedInputMode && Env("HXSY_SIX_SELECT_HOSTILE_AFTER_HELD") == "1";
        Require(!selectHostileAfterHeld || !admissionOnly && members.Count == 1 && filter is { Count: 1 },
            "A post-release target selection requires one retained profession and one exact held skill.");
        Require(!selectHostileAfterHeld || targetCount == 1,
            "The existing post-release held selection requires its single actual hostile target.");
        var starballPoints = sharedInputMode && int.TryParse(Env("HXSY_SIX_STARBALL_POINTS"), out var desiredPoints) ? desiredPoints : 1;
        Require(starballPoints is >= 1 and <= 12, "Starball native preparation requires1..12 actual observed points.");
        var firstStarballPointsRaw = Environment.GetEnvironmentVariable("HXSY_REMAINING_FIRST_STARBALL_POINTS");
        int? firstStarballPoints = firstStarballPointsRaw is null ? null : int.Parse(firstStarballPointsRaw,
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
        Require(firstStarballPoints is null or >= 1 and <= 12,
            "Ordered first Starball preparation requires an explicit minimum1..12 actual observed points.");
        var resourceOptions = sharedInputMode ? ReadRemainingResourceProbeOptions() : new(false, false, 2500, []);
        var resourceOnly = resourceOptions.ResourceOnly;
        var orderedOptions = sharedInputMode ? ReadRemainingOrderedInputOptions() : new(false, 5000, []);
        var orderedResourceGate = sharedInputMode
            && Environment.GetEnvironmentVariable("HXSY_REMAINING_ORDERED_RESOURCE_GATE") == "1";
        Require(!scytheSummonOptions.Enabled || releaseAcceptance && !admissionOnly && members.Count == 1
            && members[0].Character.ClassId == skills.Classes.Single(value => value.Name == "镰刀").ClassMask
            && orderedOptions.SequenceOnly && orderedOptions.Tokens.Count is 1 or 2
            && !orderedOptions.Tokens.Any(token => token.ExpandGrants) && !resetRoad
            && !resourceOnly && !resourceOptions.Enabled && repetitions == 1,
            "Summon opt-in requires the existing retained Scythe, unchanged or source-qualified append-only Road without reset, and one actual ordered producer/command sequence.");
        var tailObserveMilliseconds = sharedInputMode ? ReadRemainingTailMilliseconds() : 0;
        var resourceTailOptions = sharedInputMode ? ReadRemainingResourceTailOptions() : new(0, null);
        Require(tailObserveMilliseconds == 0 || !admissionOnly && members.Count == 1
            && orderedOptions.SequenceOnly && orderedOptions.Tokens.Count > 0,
            "Tail observation requires one retained profession and an ordered-only parent/child sequence.");
        var prepareSelfRecovery = sharedInputMode && Env("HXSY_SIX_PREPARE_SELF_RECOVERY") == "1";
        Require(!prepareSelfRecovery || !admissionOnly && members.Count == 1 && filter is { Count: > 0 },
            "Self recovery space requires one retained profession and an explicit skill filter.");
        var repeatWindowProbe = sharedInputMode && Env("HXSY_SIX_REPEAT_WINDOW_PROBE") == "1";
        var repeatExhaustionProbe = sharedInputMode && Env("HXSY_SIX_REPEAT_EXHAUSTION_PROBE") == "1";
        Require(!releaseAcceptance || !admissionOnly && members.Count == 1 && repetitions == 1
            && !repeatWindowProbe && !repeatExhaustionProbe,
            "Release acceptance requires one retained profession, one pass and actual native inputs; specialized repeat probes keep their independent historical gates.");
        Require(!repeatExhaustionProbe || !admissionOnly && members.Count == 1
            && members[0].Character.ClassId == 256 && branch == 0 && repetitions == 1
            && filter is { Count: 1 } && targetCount == 1 && !repeatWindowProbe
            && !resourceOptions.Enabled && !resourceOnly && resourceOptions.Sequence.Count == 0
            && orderedOptions.Tokens.Count == 0 && !orderedOptions.SequenceOnly
            && explicitHoldMilliseconds is null && !selectHostileAfterHeld
            && tailObserveMilliseconds == 0 && resourceTailOptions.ObserveMilliseconds == 0
            && !prepareSelfRecovery && roadSelection is null && !resetRoad,
            "Repeat exhaustion is a probe-only batch for one retained left-branch Katar, one positively registered repeat input and one original target; no other input or business-selection probe is permitted.");
        Require(explicitHoldMilliseconds is null || !resourceOnly && !repeatWindowProbe,
            "An explicit held input cannot be combined with a resource-only or repeat-window probe.");
        Require(!repeatWindowProbe || !admissionOnly && repetitions > 1 && filter is { Count: 1 }
            && members.Count == 1 && !resourceOnly && resourceOptions.Sequence.Count == 0,
            "Repeat-window probes require one retained profession, one explicit skill and repeated native input.");
        Require(resourceOptions.Sequence.Count == 0 || resourceOptions.Enabled && !admissionOnly
            && members.Count == 1 && members[0].Character.ClassId is 16 or 32768 or 65536 or 262144,
            "Resource inputs require one exact retained resource profession and an enabled native probe.");
        Require(!resourceOnly || resourceOptions.Sequence.Count > 0, "Resource-only needs an explicit ordered native sequence.");
        Require(orderedOptions.Tokens.Count == 0 || !admissionOnly && members.Count == 1 && repetitions == 1
            && !resourceOnly && resourceOptions.Sequence.Count == 0 && !repeatWindowProbe
            && explicitHoldMilliseconds is null && !selectHostileAfterHeld,
            "Ordered native inputs require one retained profession, one pass and no other sequence or timing probe.");
        Require(!orderedResourceGate || releaseAcceptance && !admissionOnly && members.Count == 1
            && members[0].Character.ClassId is 16 or 32768 or 65536 or 262144
            && orderedOptions.SequenceOnly && orderedOptions.Tokens.Count > 0
            && !orderedOptions.Tokens.Any(token => token.ExpandGrants)
            && repetitions == 1 && targetCount == 1 && !resourceOptions.Enabled && !resourceOnly
            && resourceOptions.Sequence.Count == 0 && resourceTailOptions.ObserveMilliseconds == 0
            && tailObserveMilliseconds == 0 && !repeatWindowProbe && !repeatExhaustionProbe
            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
            && !selectorPreparationOptions.Enabled && !scytheSummonOptions.Enabled && !dedicatedRoutes
            && !prepareSelfRecovery && roadSelection is null && !resetRoad
            && Env("HXSY_SIX_DIRECT_RELEASE") != "1",
            "Ordered resource gating requires one ordinary permanent-source sequence, the current native resource family, and no other probe or resource mode.");
        Require(resourceTailOptions.ObserveMilliseconds == 0 || !admissionOnly && members.Count == 1
            && resourceOnly && resourceOptions.Enabled && resourceOptions.Sequence.Count > 0
            && resourceOptions.Sequence.All(step => !step.NegativeProbe && step.WaitCooldown)
            && orderedOptions.Tokens.Count == 0 && tailObserveMilliseconds == 0 && !repeatWindowProbe,
            "Resource tail requires one retained Role, resource-only and one explicit all-positive native sequence.");
        Require(!selectorPreparationOptions.Enabled || releaseAcceptance && sharedInputMode && !admissionOnly
            && members.Count == 1 && filter is { Count: 1 } && targetCount == 1 && repetitions == 1
            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
            && !resourceOptions.Enabled && !resourceOnly && resourceOptions.Sequence.Count == 0
            && orderedOptions.Tokens.Count == 0 && !orderedOptions.SequenceOnly
            && tailObserveMilliseconds == 0 && resourceTailOptions.ObserveMilliseconds == 0
            && !repeatWindowProbe && !repeatExhaustionProbe && roadSelection is null && !resetRoad
            && !scytheSummonOptions.Enabled && !dedicatedRoutes
            && Env("HXSY_SIX_DIRECT_RELEASE") != "1",
            "Selector preparation is one retained current source/skill/target only; no other input/business probe.");
        Require(firstStarballPoints is null || releaseAcceptance && sharedInputMode && !admissionOnly
            && members.Count == 1 && repetitions == 1 && targetCount == 1
            && orderedOptions.SequenceOnly && orderedOptions.Tokens.Count >= 2
            && !orderedOptions.Tokens.Any(token => token.ExpandGrants)
            && !resourceOptions.Enabled && !resourceOnly && resourceOptions.Sequence.Count == 0
            && !selectorPreparationOptions.Enabled && !scytheSummonOptions.Enabled && !dedicatedRoutes
            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
            && tailObserveMilliseconds == 0 && resourceTailOptions.ObserveMilliseconds == 0
            && !repeatWindowProbe && !repeatExhaustionProbe && !prepareSelfRecovery
            && roadSelection is null && !resetRoad && Env("HXSY_SIX_DIRECT_RELEASE") != "1",
            "First Starball minimum is one complete-release ordered-only sequence of at least two explicit inputs, without grants, resource/business or timing probes.");
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var strengthening = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var variables = new ClientSpellVariableCatalog(resources);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var receipts = new List<PartyCastReceipt>();
        var bookQueueControlInputs = new List<RemainingBookQueueControllerEvidence>();
        var lanceChoiceInputs = new List<RemainingLanceChoiceEvidence>();
        var resonanceChoiceInputs = new List<RemainingResonanceChoiceEvidence>();
        var controllersUsedThroughActualChoice = new HashSet<ushort>();
        var rows = new List<object>();
        var frames = new ConcurrentQueue<object>();
        var remainingInputMatrices = new Dictionary<long, RemainingProfessionInputPlan[]>();
        var releaseAttempts = new List<RemainingReleaseAttempt>();
        var dedicatedCandidateCount = 0;
        var releaseConfirmed = new HashSet<long>();
        var resourceInputs = new List<RemainingResourceInputEvidence>();
        var orderedInputs = new List<RemainingOrderedInputEvidence>();
        var tailObservations = new List<RemainingTailEvidence>();
        var resourceTailObservations = new List<RemainingResourceTailEvidence>();
        var resourceAfterTailInputs = new List<RemainingResourceAfterTailEvidence>();
        var targetSetups = new List<RemainingTargetGeometry>();
        var targetLayouts = new Dictionary<long, RemainingTargetLayoutEvidence>();
        RemainingRepeatExhaustionEvidence? repeatExhaustionResult = null;
        await SaveSetup();
        Task SaveReleaseAcceptance() => !releaseAcceptance ? Task.CompletedTask
            : SaveRemainingReleaseAcceptance(evidence, remainingInputMatrices, releaseAttempts, releaseConfirmed,
                bookQueueControlInputs, lanceChoiceInputs, resonanceChoiceInputs);
        Task SaveSetup() => Write("setup.json", new { Persistent = true, Retained = true, Branch = branch, AdmissionOnly = admissionOnly,
            ReleaseAcceptance = releaseAcceptance,
            SharedInputMode = sharedInputMode, RetainedRosterJournal = journalName,
            RetainedProfessionRouting = releaseRoute is null ? null : new { Scope = "current21-selection/one-existing-role",
                releaseRoute.CanonicalName, releaseRoute.ClassMask, releaseRoute.Filter, CompleteGroupCount = professions.Count },
            Repetitions = repetitions,
            TargetCount = targetCount, TargetSpacing = targetSpacing, TargetSetups = targetSetups.ToArray(),
            TargetLayouts = targetLayouts.Values.ToArray(),
            RoadSelection = roadSelection, ResetRoad = resetRoad,
            ObserveMilliseconds = observeMilliseconds,
            StarballPoints = sharedInputMode ? starballPoints : (int?)null,
            FirstStarballPoints = firstStarballPoints,
            ResourceProbe = resourceOptions, ResourceOnly = resourceOnly, RepeatWindowProbe = repeatWindowProbe,
            RepeatExhaustionProbeOnly = repeatExhaustionProbe,
            OrderedInput = orderedOptions,
            OrderedResourceGate = orderedResourceGate,
            ScytheSummons = scytheSummonOptions,
            PrepareSelfRecovery = prepareSelfRecovery,
            ExplicitHoldMilliseconds = explicitHoldMilliseconds,
            TailObserveMilliseconds = tailObserveMilliseconds,
            ResourceTail = resourceTailOptions,
            SelectHostileAfterHeld = selectHostileAfterHeld,
            Members = members.Select(m => new { m.Account, m.Character.Id, m.Character.AccountId, m.Character.ClassId }),
            resources.GameSha256, resources.PackageIndexSha256, Source = resources.GetSourceInfo("C_Spell.ini") });
        foreach (var member in members)
        {
            await Ready();
            var role = new Role(member.Character, member.Account, member.Password);
            if (scytheSummonOptions.Enabled)
                role.remainingScytheSummons = new(role, resources, programs, checked((uint)member.Character.ClassId), scytheSummonOptions);
            var before = roster.ReadOwner(member.Character);
            Require(!before.OwnerPresent, "Native batch cannot replace an existing owner: " + member.Character.Id);
            var profile = strengthening.InitializeAdventureRoad(new CharacterProgressStore(roster.Target).GetOrCreate(member.Character));
            var originalRoad = profile.AdventureRoadNodes.ToArray();
            if (roadSelection is not null)
            {
                var road = new ClientAdventureRoadCatalog(resources, new(resources)).Get(checked((uint)member.Character.ClassId));
                var expected = road.ValidateSelection(profile.Level, roadSelection);
                Require(resetRoad || originalRoad.All(expected.Contains), "Replacing existing Road nodes requires the actual native reset operation.");
                profile = profile with { AdventureRoadNodes = expected };
                new ClientAdventureRoadEffectCatalog(resources).RequireLearnable(profile);
            }
            var expectedRoad = profile.AdventureRoadNodes.ToArray();
            WeaponExpertEffectProjection? expert = null;
            var inventoryStore = new InventoryStore(roster.Target, items.GetItem);
            RemainingCastCostEvidence? castCostEvidence = null;
            if (!admissionOnly)
            {
            var inventoryBaseline = ReadRemainingInventoryBaseline(inventoryStore, member.Character, before);
            if (releaseAcceptance) castCostEvidence = new(member.Character, inventoryBaseline, items.GetItem);
            profile = strengthening.Rebuild(profile with { WeaponExpert = profile.WeaponExpert with { SelectedBranch = branch } },
                inventoryBaseline.Snapshot).Profile;
            var frame = profile.AttributeBuildPlan!.CreateFactory(checked((uint)member.Character.Id)).ReadSnapshot(DateTimeOffset.UtcNow);
            Require(frame.CanCalculateCombat, "Native batch permanent source projection failed.");
            expert = new ClientWeaponExpertEffectCatalog(resources).Project(profile,
                new PlayerAttributeFactory(checked((uint)member.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
            role.partyExpectedGrants = expert.GrantedSkills;
            role.partyExpectedSwaps = expert.SwappedSkills;
            foreach (var group in frame.Skills.HitEffects.GroupBy(h => h.SpellGroup))
                role.partyHitEffects[group.Key] = group.Select(h => h.EffectId).Distinct().ToArray();
            foreach (var replacement in frame.Skills.EffectReplacements) role.partyEffectReplacements[replacement.Key] = replacement.Value;
            }
            var captures = new List<NativePacketObservation>();
            RemainingResourceProbe? resourceProbe = null;
            uint[] observationHostiles = [];
            var holyChargeObserved = -1;
            role.onZoneOpened = wire =>
            {
                role.ResetPartyView();
                role.remainingScytheSummons?.BeginZone();
                if (sharedInputMode) role.ResetRemainingTargetAdmission();
                role.ResetBookStaffHarpNative();
                if (releaseAcceptance) role.ResetRemainingTemporaryExecutionObservations();
                resourceProbe?.Dispose();
                resourceProbe = resourceOptions.Enabled || selectorPreparationOptions.Enabled || orderedResourceGate
                    ? role.ObserveRemainingResources(wire) : null;
                captures.Add(wire.Observe(packet =>
                {
                    role.ObservePartyRegistration(packet, resources);
                    role.ObservePartyActor(packet);
                    role.remainingScytheSummons?.Observe(packet);
                    if (sharedInputMode) role.ObserveRemainingTargetAdmission(packet);
                    role.ObserveWhipResource(packet);
                    role.ObserveBookStaffHarpNative(packet);
                    if (releaseAcceptance) role.ObserveRemainingBookControllerRegistration(packet);
                    if (releaseAcceptance) role.ObserveRemainingLanceChoiceNative(packet);
                    if (releaseAcceptance) role.ObserveRemainingResonanceChoiceNative(packet);
                    if (dedicatedRoutes) role.ObserveEidolonNative(packet);
                    if (sharedInputMode) role.ObserveStarballResource(packet);
                    if (releaseAcceptance && IsRemainingCastCostInventoryMessage(Id(packet))) castCostEvidence?.Observe(packet);
                    if (Id(packet) == CharacterResourcePackets.ClassResourceMessage && packet.Length == 10
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == 4096)
                        Volatile.Write(ref holyChargeObserved, checked((int)BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6))));
                    if (IsWhipFrame(Id(packet)) || Id(packet) is SceneEntityPackets.SpawnMessage or SceneEntityPackets.RemoveMessage
                        or SceneEntityPackets.MoveMessage
                        or RequestFailurePackets.FailureMessage or SkillCooldownPackets.UpdateMessage
                        or InitialStatsPackets.DerivedStatsMessage or ZoneCharacterPackets.StateMessage or 52112
                        or MovementPackets.PositionAcknowledgementMessage or 37227
                        || sharedInputMode && Id(packet) is (CharacterResourcePackets.ClassResourceMessage or 49261 or 51698 or 39648)
                        || dedicatedRoutes && Id(packet) is (JumpPackets.AirMotionMessage or EidolonPackets.AddMessage
                            or EidolonPackets.StateMessage or EidolonPackets.AttributeMessage)
                        || releaseAcceptance && IsRemainingCastCostInventoryMessage(Id(packet)))
                        frames.Enqueue(new { Character = member.Character.Id, Utc = DateTimeOffset.UtcNow, Id = Id(packet), Hex = Convert.ToHexString(packet) });
                    if (Id(packet) == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                    return false;
                }, 1));
            };
            Exception? primary = null;
            try
            {
                await role.Connect(initializeGm: !admissionOnly);
                var admitted = roster.ReadOwner(member.Character);
                await Write($"admission-{member.Character.Id}.json", new { Before = before, After = admitted });
                Require(admitted.OwnerPresent && admitted.OwnerEpoch == before.OwnerEpoch + 1,
                    "Native admission did not acquire the exact next owner epoch.");
                castCostEvidence?.SetAdmitted(admitted);
                role.remainingScytheSummons?.Admit(admitted);
                if (assembly is { } isolatedPoint)
                {
                    await role.ReturnToPartyBoss(isolatedPoint);
                    await Write($"assembly-{member.Character.Id}.json", new { Character = member.Character.Id,
                        Requested = isolatedPoint, AwaitedNativeMoveAndArrival = true,
                        Boundary = "Optional HXSY_BOSS_ASSEMBLY_X/Y reused as a local probe isolation tactic. Common native Move/own S65238 arrival is required before target birth; raw acknowledgements retained. This proves an authoritative point, not a collision-free travelled route." });
                }
                if (!admissionOnly)
                {
                    if (new CharacterProgressStore(roster.Target).GetOrCreate(member.Character).WeaponExpert.SelectedBranch != branch)
                        await role.SelectWhipExpert(branch);
                    if (roadSelection is not null)
                        await Write($"road-native-{member.Character.Id}.json",
                            await role.ApplyNativeAdventureRoad(originalRoad, expectedRoad, resetRoad,
                                snapshot => Write($"road-native-journal-{member.Character.Id}.json", snapshot)));
                    // Selector27 is provided temporarily by the actual learned
                    // selector28 controller and the current exact marker state.
                    // It must never be fabricated as a permanent registration.
                    bool TemporaryLanceChoice(ushort id) => variables.GetByClientId(id) is { DefinitionSelectorRaw: 27 } value
                        && value.WeaponClassMask == lanceMask;
                    var nativeGrants = expert!.GrantedSkills.Where(id => !TemporaryLanceChoice(id)).ToHashSet();
                    var nativeSwaps = expert.SwappedSkills.Where(pair => !TemporaryLanceChoice(pair.Key)
                        && !TemporaryLanceChoice(pair.Value)).ToDictionary();
                    await WaitWhipNativeGrants(role.partyLearned, nativeGrants, nativeSwaps);
                    if (role.remainingScytheSummons is { } summonPreparation)
                    {
                        if (roadSelection is not null)
                        {
                            // The existing preflight requires a legal connected superset,
                            // and the actual native learn/state operation completed above.
                            // Wait for its real source-owned registrations before choices.
                            var nativeRoad = new ClientAdventureRoadEffectCatalog(resources).Project(profile,
                                new PlayerAttributeFactory(checked((uint)member.Character.Id), PlayerAttributeMacroFactory.QualifiedDefinitions));
                            await WaitWhipNativeGrants(role.partyLearned, nativeRoad.GrantedSkills, nativeRoad.SwappedSkills);
                            await Write($"road-summon-registration-{member.Character.Id}.json", new
                            {
                                OriginalRoad = originalRoad, ExpectedRoad = expectedRoad, Reset = false,
                                nativeRoad.GrantedSkills, nativeRoad.SwappedSkills, ActualLearned = role.partyLearned.ToArray(),
                                Boundary = "After actual native append/state, exact positive grants and removed swap sources are observed. The same-owner normal Confirmed persistence remains required; no learned value or summon is supplied."
                            });
                        }
                        await RemainingReadyOwner();
                        var summonSelection = await role.SelectScytheSummons(resources, checked((uint)member.Character.ClassId), scytheSummonOptions.Choices);
                        summonPreparation.SelectionEvidence = summonSelection;
                        await Write($"scythe-selection-{member.Character.Id}.json", summonSelection);
                        await Write($"scythe-summon-observation-{member.Character.Id}.json", summonPreparation.Snapshot());
                    }
                    var targets = targetSpacing == 0 ? await role.SpawnWhipDummies(targetCount)
                        : await role.PrepareRemainingTargetLayout(resources, targetCount, targetSpacing, async layout =>
                        {
                            targetLayouts[member.Character.Id] = layout;
                            await Write($"target-layout-{member.Character.Id}.json", layout);
                            await SaveSetup();
                        });
                    observationHostiles = targets;
                    await AwaitPartyVisibility([role], targets);
                    if (sharedInputMode)
                    {
                        var geometry = role.CaptureRemainingTargetGeometry(targets, requireLivingPositions: true);
                        targetSetups.Add(geometry);
                        await Write($"targets-{member.Character.Id}.json", geometry);
                        await SaveSetup();
                    }
                    var definitions = skills.Definitions.Where(s => s.ClassMask == member.Character.ClassId)
                        .Concat(nativeGrants.Where(id => role.partyLearned.GetValueOrDefault(id) > 0)
                            .Select(skills.GetByClientId).OfType<PlayerSkillDefinition>())
                        .DistinctBy(s => s.SkillId).OrderBy(s => s.SkillId).ToArray();
                    if (dedicatedRoutes)
                        dedicatedCandidateCount += await role.AcceptRemainingDedicatedRoutes(resources, filter!, Write);
                    if (releaseAcceptance) definitions = MergeRemainingReleaseDefinitions(definitions, role.partyLearned, skills);
                    await Write($"sources-{member.Character.Id}.json", new { Profile = new { profile.Level, profile.ClassMask,
                        profile.AdventureRoadNodes, profile.WeaponExpert }, OriginalRoad = originalRoad, expert.GrantedSkills, expert.SwappedSkills,
                        NativeGrants = nativeGrants, NativeSwaps = nativeSwaps,
                        Learned = role.partyLearned.ToArray(), Skills = definitions });
                    var orderedPlan = PlanRemainingOrderedInputs(orderedOptions, skills, programs,
                        checked((uint)member.Character.ClassId));
                    role.remainingScytheSummons?.RequireSequence(orderedPlan, skills);
                    Require(tailObserveMilliseconds == 0 || IsSingleRemainingParentChildSequence(orderedPlan),
                        "Tail observation needs one current parent and its dependent native child steps.");
                    var orderedSkills = orderedPlan.Steps.Select(step => step.Skill).ToHashSet();
                    var inputFilter = orderedOptions.SequenceOnly ? orderedSkills
                        : filter is null ? null : filter.Concat(orderedSkills).ToHashSet();
                    var inputPlans = sharedInputMode ? PlanRemainingProfessionInputs(resources, skills, variables,
                        checked((uint)member.Character.ClassId), role.partyLearned, inputFilter, definitions,
                        includeActualNativeRegistrations: releaseAcceptance) : [];
                    var planBySkill = inputPlans.ToDictionary(plan => plan.Skill);
                    Require(firstStarballPoints is null || orderedPlan.Steps.Count >= 2
                        && orderedPlan.Steps.All(step => !step.ExpandedFromCatalog && step.GrantController is null)
                        && planBySkill.GetValueOrDefault(orderedPlan.Steps[0].Skill) is
                            { Requested: true, InputSupported: true, NativeRegisteredValue: > 0,
                                InputKind: "starball-resource-release", Selector: 35 or 36 },
                        "Ordered first-point preparation needs an actual positively registered current Starball release as its first input.");
                    Require(explicitHoldMilliseconds is null || inputPlans.Count(plan => plan.Requested
                        && plan.InputSupported && (plan.InputKind is "held-full-key-up" or "starball-selection-key-up")) == 1,
                        "An explicit hold requires one qualified current held or selection key-up input shape.");
                    Require(!selectHostileAfterHeld || !resourceOnly && inputPlans.Count(plan => plan.Requested
                        && plan.InputSupported && plan.InputKind == "held-full-key-up") == 1,
                        "A post-release target selection requires an actual regular held input.");
                    if (sharedInputMode)
                    {
                        remainingInputMatrices[member.Character.Id] = inputPlans;
                        await Write($"input-matrix-{member.Character.Id}.json", inputPlans);
                        await SaveReleaseAcceptance();
                        foreach (var skipped in inputPlans.Where(plan => !plan.Requested || !plan.InputSupported))
                            rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                                SkillId = skipped.Skill, skipped.Name, Phase = "input-planning", skipped.Status, skipped.Reason,
                                skipped.SourceKind, skipped.TargetMode, skipped.Selector, skipped.InputKind,
                                skipped.ChoiceControllerOnly, skipped.ChoiceControllerFamily, skipped.ControllerChoices,
                                skipped.NativeRegisteredValue, skipped.LinkedRaw, skipped.LinkedParents, skipped.Boundary });
                        await Write("matrix.json", rows);
                    }
                    foreach (var choicePlan in inputPlans.Where(plan => plan.Requested && plan.PairedMarkerChoiceOnly))
                    {
                        Require(releaseAcceptance && filter is { Count: 1 } && members.Count == 1
                            && repetitions == 1 && targetCount == 1 && !resourceOnly && !resourceOptions.Enabled
                            && orderedPlan.Steps.Count == 0 && !selectorPreparationOptions.Enabled
                            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
                            && !repeatWindowProbe && !repeatExhaustionProbe && !dedicatedRoutes,
                            "Paired-marker choice requires one exact requested child, unchanged branch and the shared full-release observer.");
                        await RemainingReadyOwner();
                        var choice = skills.GetByClientId(choicePlan.Skill)
                            ?? throw new InvalidDataException("The exact requested current paired choice definition is unavailable.");
                        var result = await role.CastRemainingLanceChoice(choice, choicePlan, skills, variables,
                            targets, branch, profile, observeMilliseconds, starballPoints, RemainingReadyOwner);
                        lanceChoiceInputs.Add(result);
                        await Write($"lance-choice-control-{member.Character.Id}-{choice.SkillId}.json", result);
                        foreach (var preparation in result.Preparations)
                            if (preparation.NativeInput.Receipt is { } preparationReceipt)
                                await Record(preparation.GeneratorDefinition, preparationReceipt, targets[0], false,
                                    preparation.NativeInput);
                        if (result.ExecutionInput?.Receipt is { } choiceReceipt)
                        {
                            var requestTarget = result.ExecutionInput.Plan.SelfTarget
                                ? checked((uint)member.Character.Id) : targets[0];
                            await Record(choice, choiceReceipt, requestTarget, result.ExecutionInput.Plan.Recovery,
                                result.ExecutionInput);
                            if (result.Controller is not null) controllersUsedThroughActualChoice.Add(result.Controller.Skill);
                        }
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            SkillId = choice.SkillId, choice.Name, Phase = "typed-native-paired-marker-choice",
                            result.Status, result.Reason, ActualExecutionSkill = result.ExecutionInput?.Receipt?.Skill,
                            ReleasePassed = false, NeedsIndependentReview = true, result.Boundary });
                        await Write("matrix.json", rows); await SavePartyEvidence(evidence, receipts, frames);
                        await SaveReleaseAcceptance(); await RemainingReadyOwner();
                        if (result.Reason is not null) throw new InvalidDataException(result.Reason);
                    }
                    foreach (var choicePlan in inputPlans.Where(plan => plan.Requested && plan.ResonanceChoiceOnly))
                    {
                        Require(releaseAcceptance && filter is { Count: 1 } && members.Count == 1
                            && repetitions == 1 && targetCount == 1 && !resourceOnly && !resourceOptions.Enabled
                            && orderedPlan.Steps.Count == 0 && !selectorPreparationOptions.Enabled
                            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
                            && !repeatWindowProbe && !repeatExhaustionProbe && !dedicatedRoutes,
                            "Ordered-note choice requires one exact requested child, unchanged branch and the shared full-release observer.");
                        await RemainingReadyOwner();
                        var choice = skills.GetByClientId(choicePlan.Skill)
                            ?? throw new InvalidDataException("The exact requested current ordered-note choice definition is unavailable.");
                        var result = await role.CastRemainingResonanceChoice(choice, choicePlan, skills, variables,
                            targets, branch, profile, observeMilliseconds, starballPoints, RemainingReadyOwner);
                        resonanceChoiceInputs.Add(result);
                        await Write($"resonance-choice-{member.Character.Id}-{choice.SkillId}-{branch}.json", result);
                        foreach (var preparation in result.Preparations)
                            if (preparation.NativeInput.Receipt is { } preparationReceipt)
                                await Record(preparation.GeneratorDefinition, preparationReceipt, targets[0], false,
                                    preparation.NativeInput);
                        if (result.ExecutionInput?.Receipt is { } choiceReceipt)
                        {
                            var requestTarget = result.ExecutionInput.Plan.SelfTarget
                                ? checked((uint)member.Character.Id) : targets[0];
                            await Record(choice, choiceReceipt, requestTarget, result.ExecutionInput.Plan.Recovery,
                                result.ExecutionInput);
                            if (result.Controller is not null) controllersUsedThroughActualChoice.Add(result.Controller.Skill);
                        }
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            SkillId = choice.SkillId, choice.Name, Phase = "typed-native-ordered-note-choice",
                            result.Status, result.Reason, ActualExecutionSkill = result.ExecutionInput?.Receipt?.Skill,
                            ReleasePassed = false, NeedsIndependentReview = true, result.Boundary });
                        await Write("matrix.json", rows); await SavePartyEvidence(evidence, receipts, frames);
                        await SaveReleaseAcceptance(); await RemainingReadyOwner();
                        if (result.Reason is not null) throw new InvalidDataException(result.Reason);
                    }
                    foreach (var controlPlan in inputPlans.Where(plan => plan.Requested && plan.ResourceQueueControllerOnly))
                    {
                        Require(releaseAcceptance && filter is { Count: 1 } && members.Count == 1
                            && repetitions == 1 && targetCount == 1 && !resourceOnly && !resourceOptions.Enabled
                            && orderedPlan.Steps.Count == 0 && !selectorPreparationOptions.Enabled
                            && explicitHoldMilliseconds is null && !selectHostileAfterHeld && !waitHolyFull
                            && !repeatWindowProbe && !repeatExhaustionProbe && !dedicatedRoutes,
                            "Resource queue control requires one retained controller-only run and the complete continuous observer.");
                        await RemainingReadyOwner();
                        var control = skills.GetByClientId(controlPlan.Skill)
                            ?? throw new InvalidDataException("Current resource controller definition is unavailable.");
                        var result = await role.CastRemainingBookQueueController(control, controlPlan, skills,
                            variables, targets, branch, new { profile.Level, profile.ClassMask,
                                profile.WeaponExpert, profile.AdventureRoadNodes }, observeMilliseconds,
                            starballPoints, RemainingReadyOwner);
                        bookQueueControlInputs.Add(result);
                        await Write($"book-queue-control-{member.Character.Id}-{control.SkillId}-{bookQueueControlInputs.Count - 1}.json", result);
                        foreach (var prepared in result.Preparations)
                            if (prepared.NativeInput.Receipt is { } preparationReceipt)
                            {
                                receipts.Add(preparationReceipt);
                                castCostEvidence?.Register(prepared.GeneratorDefinition, preparationReceipt,
                                    "actual-native-resource-queue-preparation");
                            }
                        if (result.ExecutionInput?.Receipt is { } executionReceipt)
                        {
                            receipts.Add(executionReceipt);
                            castCostEvidence?.Register(result.ExecutionDefinition!, executionReceipt,
                                "actual-native-resource-queue-child");
                            controllersUsedThroughActualChoice.Add(control.SkillId);
                        }
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            SkillId = control.SkillId, control.Name, Phase = "typed-native-resource-queue-control",
                            result.Status, result.Reason, result.ExactTailConsumed,
                            ActualExecutionSkill = result.ExecutionDefinition?.SkillId,
                            ReleasePassed = false, NeedsIndependentReview = true, result.Boundary });
                        await Write("matrix.json", rows);
                        await SavePartyEvidence(evidence, receipts, frames);
                        await SaveReleaseAcceptance();
                        await RemainingReadyOwner();
                        if (result.Reason is not null) throw new InvalidDataException(result.Reason);
                    }
                    if (orderedPlan.Steps.Count > 0)
                    {
                        await Write($"ordered-input-plan-{member.Character.Id}.json", orderedPlan);
                        using var registrationProbe = role.ObserveRemainingOrderedRegistrations();
                        var completedSteps = new Dictionary<int, RemainingOrderedInputEvidence>();
                        foreach (var step in orderedPlan.Steps)
                        {
                            await RemainingReadyOwner();
                            Require(!orderedResourceGate || resourceProbe is not null,
                                "Ordered resource gate was requested but the current-zone resource observer is unavailable; no ordinary request may be sent.");
                            var orderedStarballPoints = step.Index == 0 ? firstStarballPoints ?? starballPoints : starballPoints;
                            var orderedInput = await role.CastRemainingOrderedInput(step, planBySkill.GetValueOrDefault(step.Skill),
                                registrationProbe, completedSteps, orderedOptions, orderedPlan, skills, variables, targets,
                                "remaining-ordered/branch" + branch, observeMilliseconds, orderedStarballPoints,
                                checked((ushort)profile.Level), resourceProbe: orderedResourceGate ? resourceProbe : null);
                            orderedInputs.Add(orderedInput); completedSteps[step.Index] = orderedInput;
                            await Write($"ordered-input-{member.Character.Id}-{step.Index:D3}-{step.Skill}.json", orderedInput);
                            rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                                SkillId = step.Skill, Phase = "ordered-native-input", Status = orderedInput.Outcome,
                                orderedInput.Reason, orderedInput.Step, orderedInput.RegisteredBeforeWait,
                                orderedInput.RegisteredBeforeInput, orderedInput.PositiveRegistration,
                                orderedInput.DroppedRegistrationFrames, orderedInput.Boundary });
                            await Write("matrix.json", rows);
                            if (orderedInput.NativeInput?.Receipt is { } orderedReceipt)
                            {
                                var definition = skills.GetByClientId(step.Skill)!;
                                var orderedRecovery = orderedInput.NativeInput.Plan.Recovery;
                                var requestTarget = orderedInput.NativeInput.Plan.SelfTarget ? checked((uint)member.Character.Id) : targets[0];
                                await Record(definition, orderedReceipt, requestTarget, orderedRecovery, orderedInput.NativeInput);
                            }
                            await RemainingReadyOwner();
                            if (orderedInput.NativeInput?.Error is not null) throw new InvalidDataException(orderedInput.NativeInput.Error);
                            if (orderedInput.NativeInput?.Receipt is not { Accepted: true, Rejected: false, Failures: 0, Cancellations: 0 }
                                || orderedInput.DroppedRegistrationFrames != 0)
                            {
                                rows.Add(new { member.Character.Id, Phase = "ordered-native-sequence",
                                    Status = "stopped-after-prerequisite-or-admission-failure", step.Index, step.Skill,
                                    UnsentSteps = orderedPlan.Steps.Where(candidate => candidate.Index > step.Index).ToArray(),
                                    Boundary = "Dependent inputs were not sent; retain the original failed or unregistered result." });
                                await Write("matrix.json", rows); break;
                            }
                        }
                    }
                    var runnable = sharedInputMode ? definitions.Where(skill => !resourceOnly && !orderedOptions.SequenceOnly
                        && !orderedSkills.Contains(skill.SkillId) && planBySkill.TryGetValue(skill.SkillId, out var plan)
                        && plan.Requested && plan.InputSupported && !plan.PairedMarkerChoiceOnly && !plan.ResonanceChoiceOnly).ToArray()
                        : definitions.Where(s => role.partyLearned.ContainsKey(s.SkillId) && s.Targeting is { TargetMode: <= 4 }
                        && !IsBookReleaseController(s, variables)
                        && !(variables.GetByClientId(s.SkillId) is { DefinitionSelectorRaw: 28 } controller
                            && controller.WeaponClassMask == lanceMask)
                        && (filter is null || filter.Contains(s.SkillId))).ToArray();
                    if (repeatExhaustionProbe)
                    {
                        Require(runnable.Length == 1, "The exact actual learned repeat-window input is unavailable.");
                        var definition = runnable.Single();
                        repeatExhaustionResult = await role.ProbeRemainingRepeatExhaustion(definition,
                            planBySkill[definition.SkillId], targets, variables, RemainingReadyOwner, Write);
                        foreach (var attempt in repeatExhaustionResult.Attempts)
                            await Record(definition, attempt.Receipt, targets[0], false);
                        await Write("repeat-exhaustion-result.json", repeatExhaustionResult);
                        Require(repeatExhaustionResult.NativeSequencePassed,
                            repeatExhaustionResult.Error ?? "The actual repeat sequence remains unproven.");
                        // Keep the deliberately refused fifth input rejected in
                        // the matrix. This option never falls through to casts.
                        runnable = [];
                    }
                    foreach (var definition in Enumerable.Range(0, repetitions).SelectMany(_ => runnable))
                    {
                        if (sharedInputMode) await RemainingReadyOwner();
                        else await Ready();
                        if (sharedInputMode && role.partyLearned.GetValueOrDefault(definition.SkillId) == 0)
                        {
                            rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                                definition.SkillId, definition.Name, Phase = "before-native-input", Status = "SkippedNotRegistered",
                                Reason = "actual-positive-native-registration-absent", Plan = planBySkill[definition.SkillId] });
                            await Write("matrix.json", rows); await RemainingReadyOwner(); continue;
                        }
                        if (waitHolyFull)
                        {
                            using var chargeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                            while (Volatile.Read(ref holyChargeObserved) != 1000)
                                await Task.Delay(20, chargeDeadline.Token);
                            await Write($"holy-charge-{member.Character.Id}-{definition.SkillId}.json",
                                new { Character = member.Character.Id, Skill = definition.SkillId, NativeCharge = Volatile.Read(ref holyChargeObserved),
                                    Utc = DateTimeOffset.UtcNow, Source = "actual S8034 mask4096 before input; no resource mutation" });
                        }
                        var recovery = definition.Source!.RawFields[54] == "7" && (definition.Targeting?.TargetMode is 3 or 4
                            || prepareSelfRecovery && definition.Targeting?.TargetMode == 1);
                        var actualTargets = recovery || sharedInputMode && planBySkill[definition.SkillId].SelfTarget
                            ? new[] { checked((uint)member.Character.Id) } : targets;
                        if (recovery)
                            await role.PrepareNativeProbeHealth("gm hp 1", hp => hp == 1, "six-profession-recovery-room/" + definition.SkillId);
                        PartyCastReceipt receipt;
                        RemainingProfessionInputEvidence? nativeInput = null;
                        if (sharedInputMode)
                        {
                            nativeInput = await role.CastRemainingProfessionInput(definition, planBySkill[definition.SkillId],
                                targets, "remaining-profession/branch" + branch, observeMilliseconds, skills, variables, starballPoints,
                                waitCooldown: !repeatWindowProbe, explicitHoldMilliseconds: explicitHoldMilliseconds,
                                selectHostileAfterHeld: selectHostileAfterHeld,
                                selectorPreparationProbe: selectorPreparationOptions.Enabled ? resourceProbe : null);
                            await Write($"input-{member.Character.Id}-{definition.SkillId}-{receipts.Count}.json", nativeInput);
                            if (nativeInput.Receipt is null)
                            {
                                rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                                    definition.SkillId, definition.Name, Phase = "native-input-prerequisite",
                                    Status = nativeInput.Outcome, nativeInput.Error, nativeInput.Plan });
                                await Write("matrix.json", rows);
                                if (nativeInput.Error is not null) throw new InvalidDataException(nativeInput.Error);
                                await RemainingReadyOwner();
                                continue;
                            }
                            receipt = nativeInput.Receipt;
                        }
                        else if (variables.GetByClientId(definition.SkillId)?.DefinitionSelectorRaw is 4 or 6)
                        {
                            var resource = await role.CastWithCasterResourceEvidence(definition, variables, programs, actualTargets,
                                "six-profession/branch" + branch, observeMilliseconds, preparePositivePosition: !recovery);
                            receipt = resource.Receipt;
                            await Write($"resource-{member.Character.Id}-{definition.SkillId}-{receipts.Count}.json", resource);
                        }
                        else receipt = await role.PartyCast(definition, actualTargets, "six-profession/branch" + branch, observeMilliseconds,
                            preparePositivePosition: !recovery);
                        await Record(definition, receipt, actualTargets[0], recovery, nativeInput);
                        if (nativeInput?.Error is not null) throw new InvalidDataException(nativeInput.Error);
                        if (sharedInputMode) await RemainingReadyOwner();
                        for (var releaseIndex = 0; releaseIndex < 3; releaseIndex++)
                        {
                            var tail = role.CurrentBookTail(skills, variables, out _);
                            if (tail is null || filter is not null && !filter.Contains(tail.SkillId)
                                && !filter.Any(id => skills.GetByClientId(id) is { } selected && IsBookReleaseController(selected, variables))) break;
                            var released = await role.CastCurrentBookTail(skills, variables, targets, "six-profession/actual-book-tail", observeMilliseconds);
                            foreach (var controllerId in variables.BookVoid.Definition.ReleaseControls
                                .Where(id => role.partyLearned.GetValueOrDefault(id) > 0))
                                controllersUsedThroughActualChoice.Add(controllerId);
                            await Write($"book-tail-{member.Character.Id}-{receipts.Count}.json", released);
                            var heals = tail.Source!.RawFields[54] == "7" && tail.Targeting?.TargetMode is 3 or 4;
                            await Record(tail, released.Receipt, heals ? checked((uint)member.Character.Id) : targets[0], heals);
                            if (!released.ExactTailConsumed) break;
                        }
                        foreach (var controller in definitions.Where(s => role.partyLearned.ContainsKey(s.SkillId)
                            && variables.GetByClientId(s.SkillId) is { DefinitionSelectorRaw: 28 } data
                            && data.WeaponClassMask == lanceMask))
                        {
                            // Modern acceptance sends only its explicitly requested typed
                            // child above. Preserve the historical diagnostic auto route.
                            if (releaseAcceptance) break;
                            var choices = variables.Lance.ReleaseChoices(controller.SkillId);
                            var nativeBefore = role.CaptureCasterNative();
                            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                            var choice = choices.FirstOrDefault(id =>
                            {
                                var candidate = variables.Lance.Get(id);
                                return nativeBefore.Buffs.Where(b => b.Effect == candidate.Markers.FirstEffect && b.ExpiresUtcMs > now)
                                        .Sum(b => b.Stacks) == candidate.FirstRequired
                                    && nativeBefore.Buffs.Where(b => b.Effect == candidate.Markers.SecondEffect && b.ExpiresUtcMs > now)
                                        .Sum(b => b.Stacks) == candidate.SecondRequired;
                            });
                            if (choice == 0 || filter is not null && !filter.Contains(choice) && !filter.Contains(controller.SkillId)) continue;
                            var releaseSkill = skills.GetByClientId(choice) ?? throw new InvalidDataException("Actual lance release source is absent.");
                            var released = await role.PartyCast(releaseSkill, targets, "six-profession/actual-lance-choice", observeMilliseconds,
                                allowPrimaryMissRetry: false);
                            controllersUsedThroughActualChoice.Add(controller.SkillId);
                            var nativeAfter = role.CaptureCasterNative();
                            var markerDefinition = variables.Lance.Get(choice);
                            var markerIds = new[] { markerDefinition.Markers.FirstEffect, markerDefinition.Markers.SecondEffect };
                            var markerRemovals = released.BuffFrames.Where(frame => frame.Opcode == BuffPackets.RemoveMessage
                                && frame.Actor == member.Character.Id && markerIds.Contains(frame.Effect)
                                && nativeBefore.Buffs.Any(buff => buff.Effect == frame.Effect && buff.Source == frame.SourceKey)).ToArray();
                            await Write($"lance-choice-{member.Character.Id}-{receipts.Count}.json", new { Controller = controller.SkillId,
                                Choice = choice, Before = nativeBefore, After = nativeAfter, Receipt = released,
                                Required = new { markerDefinition.FirstRequired, markerDefinition.SecondRequired },
                                ActualMarkerRemovals = markerRemovals,
                                Boundary = "Acceptance is not marker-consumption proof. Unchanged state without exact removal/regrant evidence remains consumption-not-established; a legitimate rebate needs its own source graph evidence." });
                            await Record(releaseSkill, released, targets[0], false);
                        }
                    }
                    foreach (var step in resourceOptions.Sequence)
                    {
                        await RemainingReadyOwner();
                        var resourceInput = await role.CastRemainingResourceInput(resourceProbe!, skills, variables,
                            step.Skill, checked((ushort)profile.Level), targets, "remaining-resource/branch" + branch,
                            resourceOptions.ObserveMilliseconds, step.NegativeProbe, step.WaitCooldown);
                        resourceInputs.Add(resourceInput);
                        await Write($"resource-input-{member.Character.Id}-{resourceInputs.Count:D3}-{step.Skill}.json", resourceInput);
                        if (releaseAcceptance && resourceInput.Receipt is { } resourceReceipt)
                        {
                            var execution = skills.GetByClientId(resourceInput.Plan.ExpectedExecutionSkill)
                                ?? throw new InvalidDataException("Actual resource execution has no current definition.");
                            castCostEvidence?.Register(execution, resourceReceipt, "resource/" + resourceInput.Plan.Family);
                            if (castCostEvidence is { HasCosts: true })
                                await Write($"cast-cost-before-{member.Character.Id}.json", castCostEvidence.BeforeEvidence());
                            releaseAttempts.Add(DescribeRemainingRelease(member.Character.Id, branch, execution,
                                "resource/" + resourceInput.Plan.Family, resourceReceipt, resourceInput.ReleaseObservation));
                            await SaveReleaseAcceptance();
                        }
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            SkillId = step.Skill, Phase = "resource-native-input", Status = resourceInput.Outcome,
                            resourceInput.Plan, resourceInput.NegativeProbe, resourceInput.Error,
                            Boundary = "Indirect requests retain their actual parent registration and resource prerequisite. Resource observations are separate from direct input coverage and gameplay acceptance." });
                        await Write("matrix.json", rows);
                        if (resourceInput.Error is not null) throw new InvalidDataException(resourceInput.Error);
                        await RemainingReadyOwner();
                        if (!step.NegativeProbe && (!resourceInput.Plan.CanSend
                            || resourceInput.Receipt is { Rejected: true } or { Failures: > 0 } or { Cancellations: > 0 }))
                        {
                            rows.Add(new { member.Character.Id, Phase = "resource-native-sequence",
                                Status = "stopped-after-positive-prerequisite-or-admission-failure",
                                SkillId = step.Skill, CompletedSteps = resourceInputs.Count,
                                Boundary = "Dependent resource steps were not sent; retain the original failed/blocked evidence." });
                            break;
                        }
                    }
                    if (resourceProbe is not null)
                        await Write($"resource-observation-{member.Character.Id}.json", new { resourceProbe.Frames,
                            Resource = resourceProbe.Current(checked((uint)member.Character.ClassId)),
                            Effects = resourceProbe.OwnEffects, resourceProbe.DroppedFrames,
                            Boundary = "Real self state frames and Buff sources; no resource or permanent registration was fabricated." });
                    if (tailObserveMilliseconds > 0)
                    {
                        var tail = await role.ObserveRemainingTail(orderedPlan, orderedInputs, targets, tailObserveMilliseconds);
                        tailObservations.Add(tail);
                        await Write($"tail-observation-{member.Character.Id}.json", tail);
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            Phase = "ordered-native-tail", Status = tail.Outcome, tail.Reason,
                            tail.ElapsedMilliseconds, tail.ObservedFrameCount, tail.DroppedFrameCount, tail.Boundary });
                        await Write("matrix.json", rows);
                        if (tail.Reason is not null && tail.StartedTimestamp is not null)
                            throw new InvalidDataException(tail.Reason);
                    }
                    if (resourceTailOptions.ObserveMilliseconds > 0)
                    {
                        var probeForTail = resourceProbe ?? throw new InvalidDataException("resource-tail-probe-not-attached");
                        var tail = await role.ObserveRemainingResourceTail(probeForTail, resourceOptions,
                            resourceInputs, targets, resourceTailOptions.ObserveMilliseconds);
                        resourceTailObservations.Add(tail);
                        await Write($"resource-tail-observation-{member.Character.Id}.json", tail);
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                            Phase = "resource-native-tail", Status = tail.Outcome, tail.Reason,
                            tail.Observation.ElapsedMilliseconds, tail.Observation.ObservedFrameCount,
                            tail.Observation.DroppedFrameCount, tail.Boundary });
                        await Write("matrix.json", rows);
                        if (resourceTailOptions.AfterTailSkill is { } afterTailSkill)
                        {
                            if (role.CanSendRemainingResourceAfterTail(probeForTail, tail)) await RemainingReadyOwner();
                            var afterTail = await role.CastRemainingResourceAfterTail(probeForTail, tail,
                                afterTailSkill, skills, variables, checked((ushort)profile.Level), targets,
                                "remaining-resource-after-tail/branch" + branch, resourceOptions.ObserveMilliseconds);
                            resourceAfterTailInputs.Add(afterTail);
                            await Write($"resource-after-tail-input-{member.Character.Id}-{afterTailSkill}.json", afterTail);
                            rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch,
                                SkillId = afterTailSkill, Phase = "resource-after-tail-native-input", Status = afterTail.Outcome,
                                afterTail.Reason, afterTail.Input, afterTail.Boundary });
                            await Write("matrix.json", rows);
                            if (afterTail.Outcome == "post-tail-native-input-error" || afterTail.Input?.Error is not null)
                                throw new InvalidDataException(afterTail.Reason ?? afterTail.Input?.Error);
                        }
                        await Write($"resource-observation-after-tail-{member.Character.Id}.json", new { probeForTail.Frames,
                            Resource = probeForTail.Current(checked((uint)member.Character.ClassId)),
                            Effects = probeForTail.OwnEffects, probeForTail.DroppedFrames,
                            Boundary = "Actual same-wire observations through the optional independent post-tail input; no resource or registration was written." });
                        if (tail.Reason is not null && tail.Observation.StartedTimestamp is not null)
                            throw new InvalidDataException(tail.Reason);
                    }
                    if (!sharedInputMode) foreach (var definition in definitions.Where(s => !runnable.Contains(s)
                        && !receipts.Any(r => r.Character == member.Character.Id && r.Skill == s.SkillId)))
                        rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch, definition.SkillId, definition.Name,
                            Status = IsBookReleaseController(definition, variables)
                                || variables.GetByClientId(definition.SkillId)?.DefinitionSelectorRaw == 28 ? "client-release-controller-use-actual-choice"
                                : variables.GetByClientId(definition.SkillId)?.DefinitionSelectorRaw == 27 ? "temporary-lance-choice-not-executed"
                                : !role.partyLearned.ContainsKey(definition.SkillId) ? "not-registered-in-this-source" : "not-requested-or-input-unmapped" });
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                primary = error;
                if (tailObserveMilliseconds > 0 && tailObservations.Count == 0)
                {
                    var blockedTail = BlockedRemainingTail(tailObserveMilliseconds, "earlier-native-sequence-failed: " + error.Message);
                    tailObservations.Add(blockedTail);
                    await Write($"tail-observation-{member.Character.Id}.json", blockedTail);
                }
                if (resourceTailOptions.ObserveMilliseconds > 0 && resourceTailObservations.Count == 0)
                {
                    var blockedTail = BlockedRemainingResourceTail(resourceTailOptions.ObserveMilliseconds,
                        "earlier-native-resource-sequence-failed: " + error.Message);
                    resourceTailObservations.Add(blockedTail);
                    await Write($"resource-tail-observation-{member.Character.Id}.json", blockedTail);
                    rows.Add(new { member.Character.Id, Phase = "resource-native-tail",
                        Status = blockedTail.Outcome, blockedTail.Reason });
                }
                if (resourceTailOptions.AfterTailSkill is { } afterTailSkill && resourceAfterTailInputs.Count == 0)
                {
                    var blockedAfter = new RemainingResourceAfterTailEvidence(afterTailSkill,
                        "blocked-earlier-native-resource-failure", error.Message, null);
                    resourceAfterTailInputs.Add(blockedAfter);
                    await Write($"resource-after-tail-input-{member.Character.Id}-{afterTailSkill}.json", blockedAfter);
                }
                await Write($"failure-{member.Character.Id}.json", new { Error = error.ToString() });
                throw;
            }
            finally
            {
                Exception? cleanup = null;
                try { if (role.AdmissionAttempted && !admissionOnly) await role.ClearWhipDummies(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup = error; }
                try { await role.Close(); }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                foreach (var capture in captures) capture.Dispose();
                resourceProbe?.Dispose();
                if (role.remainingScytheSummons is { } summonObservation)
                    await Write($"scythe-summon-observation-{member.Character.Id}.json", summonObservation.Snapshot());
                try
                {
                    await WaitReleased(roster.Target, member.Character);
                    var after = roster.ReadOwner(member.Character);
                    Require(!after.OwnerPresent && (!role.AdmissionAttempted || after.OwnerEpoch == before.OwnerEpoch + 1),
                        "Native batch release differs from its actual admitted epoch.");
                    await Write($"release-{member.Character.Id}.json", new { Confirmed = true, Owner = after, Retained = true });
                    if (releaseAcceptance)
                    {
                        releaseConfirmed.Add(member.Character.Id);
                        await SaveReleaseAcceptance();
                    }
                    if (castCostEvidence is { HasCosts: true })
                    {
                        // WaitReleased above proves the real current-epoch
                        // Confirmed receipt before this one cost-only PG read.
                        var persisted = ReadRemainingInventoryBaseline(inventoryStore, member.Character, after);
                        var ownerAfterRead = roster.ReadOwner(member.Character);
                        var cost = castCostEvidence.Complete(persisted.Snapshot, after, ownerAfterRead,
                            persisted.ReadStartedUtc, persisted.ReadStartedAt, persisted.ReadEndedUtc, persisted.ReadEndedAt);
                        await Write($"cast-cost-after-{member.Character.Id}.json", cost.Evidence);
                        Require(cost.Established,
                            "Actual cast material source/native quantity updates/Confirmed persisted instances remain unmatched; retained cost evidence was saved.");
                    }
                    if (roadSelection is not null)
                    {
                        var persistedRoad = new CharacterProgressStore(roster.Target).GetOrCreate(member.Character).AdventureRoadNodes;
                        await Write($"road-persisted-{member.Character.Id}.json", new { Expected = expectedRoad, Actual = persistedRoad,
                            Matched = persistedRoad.Order().SequenceEqual(expectedRoad.Order()), Retained = true });
                        Require(persistedRoad.Order().SequenceEqual(expectedRoad.Order()), "Confirmed release did not retain the native Road selection.");
                    }
                }
                catch (Exception error) when (error is not OutOfMemoryException) { cleanup ??= error; }
                await Write("matrix.json", rows);
                await SavePartyEvidence(evidence, receipts, frames);
                await SaveReleaseAcceptance();
                if (cleanup is not null)
                {
                    await Write($"cleanup-failure-{member.Character.Id}.json", new { Error = cleanup.ToString() });
                    if (primary is null) throw cleanup;
                }
            }

            async Task Record(PlayerSkillDefinition definition, PartyCastReceipt receipt, uint requestTarget, bool recovery,
                RemainingProfessionInputEvidence? nativeInput = null)
            {
                var selectorPreparationInput = nativeInput?.Plan.InputKind is "selector8-early-key-up" or "selector8-full-key-up";
                var pairedMarkerChoiceInput = nativeInput?.TemporaryExecutionQualification?.PairedMarkers is not null;
                var resonanceChoiceInput = nativeInput?.TemporaryExecutionQualification?.ResonanceOrderedNotes is not null;
                var executionDefinition = selectorPreparationInput ? skills.GetByClientId(receipt.Skill)
                    ?? throw new InvalidDataException("The actual preparation execution has no current definition.") : definition;
                if (role.remainingScytheSummons is { } summonObservation && nativeInput is not null)
                {
                    await RemainingReadyOwner();
                    await summonObservation.Complete(definition, nativeInput, Write);
                }
                if (castCostEvidence is not null)
                {
                    castCostEvidence.Register(definition, receipt, nativeInput?.Plan.InputKind ?? "actual-party-cast");
                    if (nativeInput is not null)
                        foreach (var preparation in nativeInput.ResourcePreparation.OfType<PartyCastReceipt>())
                            castCostEvidence.Register(skills.GetByClientId(preparation.Skill)
                                ?? throw new InvalidDataException("Actual resource producer cost source is absent."), preparation,
                                "actual-native-resource-preparation");
                    if (castCostEvidence.HasCosts)
                        await Write($"cast-cost-before-{member.Character.Id}.json", castCostEvidence.BeforeEvidence());
                }
                receipts.Add(receipt);
                if (releaseAcceptance)
                {
                    releaseAttempts.Add(DescribeRemainingRelease(member.Character.Id, branch, executionDefinition,
                        nativeInput?.TemporaryExecutionQualification?.PairedMarkers is not null
                            ? "lance-paired-marker-choice" : resonanceChoiceInput ? "resonance-ordered-note-choice"
                            : nativeInput?.Plan.InputKind ?? "legacy-input-without-release-window",
                        receipt, nativeInput?.ReleaseObservation));
                    await SaveReleaseAcceptance();
                }
                // Centered attacks name self in the logical input, while
                // their damage belongs to the actual hostile. Keep both IDs.
                uint? evidenceTarget = nativeInput?.ReleaseObservation?.Context is not null
                    ? receipt.ObservationTargetActorId
                    : !recovery && definition.Targeting?.TargetMode is <= 3
                        && definition.Source?.RawFields[54] != "7" ? observationHostiles[0] : requestTarget;
                var hp = receipt.HpFrames.Where(h => h.Actor == evidenceTarget && !h.Absolute).Sum(h => h.Value);
                var damage = receipt.ResultFrames.Where(r => r.Skill == executionDefinition.SkillId && r.Target == evidenceTarget
                    && r.Value > 0 && (r.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0).Sum(r => (long)r.Value);
                var misses = receipt.ResultFrames.Count(r => r.Skill == executionDefinition.SkillId && r.Target == evidenceTarget
                    && (r.Flags & SkillResultPackets.MissPresentation) != 0);
                var selectionClear = nativeInput?.Plan.Selector == 34 && receipt.Accepted && !receipt.Rejected
                    && receipt.Failures == 0 && nativeInput.Inputs.Any(input => Id(Convert.FromHexString(input.Hex)) == CombatRequests.ReleasePreparationMessage)
                    && receipt.StopFrames.Any(frame => frame.Skill == definition.SkillId && frame.Reason == 0);
                var status = selectorPreparationInput
                    ? nativeInput?.Error is not null ? "selector8-preparation-error-pending-independent-review"
                        : "selector8-preparation-observed-pending-independent-review"
                    : pairedMarkerChoiceInput
                        ? nativeInput?.Error is not null ? "paired-marker-choice-error-pending-independent-review"
                            : "paired-marker-choice-observed-pending-independent-review"
                    : resonanceChoiceInput
                        ? nativeInput?.Error is not null ? "ordered-note-choice-error-pending-independent-review"
                            : "ordered-note-choice-observed-pending-independent-review"
                    : nativeInput?.Error is not null ? "input-error-with-original-receipt"
                    : selectionClear ? "selection-preparation-and-clear-observed"
                    : receipt.Rejected || receipt.Failures > 0 || receipt.Cancellations > 0 ? "rejected-or-cancelled"
                    : recovery && hp > 0 ? "positive-recovery-hp-observed"
                    : damage > 0 && hp < 0 ? "damage-and-hp-observed"
                    : misses > 0 && damage == 0 ? "miss-result-observed"
                    : receipt.BuffFrames.Count > 0 || receipt.EffectResults.Count > 0 ? "effect-observed-needs-semantic-acceptance"
                    : receipt.Actions > 0 ? "action-only" : receipt.Accepted ? "accepted-only" : "no-acceptance-observed";
                rows.Add(new { member.Character.Id, member.Character.ClassId, Branch = branch, definition.SkillId, definition.Name,
                    receipt.Phase, Status = status, MatchingDamage = damage, SharedTargetHpDelta = hp,
                    ActualRequestTarget = requestTarget, DamageEvidenceTarget = evidenceTarget, RecoveryRoomPrepared = recovery,
                    RequestedSkillId = receipt.RequestedSkillId ?? definition.SkillId,
                    ExpectedExecutionSkillId = executionDefinition.SkillId, ExpectedExecutionName = executionDefinition.Name,
                    receipt.NativeRequestTargetActorId, receipt.ObservationTargetActorId, receipt.ObservationTargetKind,
                    ExecutionIsSelfEffectCast = nativeInput?.ReleaseObservation?.Context.ExecutionIsSelfEffectCast,
                    PositiveDamageRequired = selectorPreparationInput ? false : (bool?)null,
                    ReleasePassed = selectorPreparationInput || pairedMarkerChoiceInput || resonanceChoiceInput ? false : (bool?)null,
                    NeedsIndependentReview = selectorPreparationInput || pairedMarkerChoiceInput || resonanceChoiceInput ? true : (bool?)null,
                    TemporaryExecutionQualification = nativeInput?.TemporaryExecutionQualification,
                    NativeInputKind = nativeInput?.Plan.InputKind, NativeInputOutcome = nativeInput?.Outcome,
                    ExpectedLinkedChildren = nativeInput?.Plan.LinkedChildren,
                    ActualLinkedResults = nativeInput is null ? null : receipt.ResultFrames
                        .Where(frame => nativeInput.Plan.LinkedChildren.Contains(frame.Skill)).ToArray(),
                    Boundary = "HP window can include earlier periodic effects and MaxHP clamping. Exact root, child, resource and buff semantics require separate verification." });
                await Write("matrix.json", rows);
                await SavePartyEvidence(evidence, receipts, frames);
            }
            async Task RemainingReadyOwner()
            {
                await Ready();
                var currentOwner = roster.ReadOwner(member.Character);
                Require(currentOwner.OwnerPresent && currentOwner.OwnerEpoch == before.OwnerEpoch + 1,
                    "Remaining native input stopped: the exact admitted owner epoch is no longer authoritative.");
                role.remainingScytheSummons?.VerifyOwner(currentOwner);
            }
        }
        bool SubmittedRequested(long actor, ushort requested) => receipts.Any(receipt => receipt.Character == actor && receipt.Skill == requested)
            || selectorPreparationOptions.Enabled && releaseAttempts.Any(attempt => attempt.Character == actor
                && attempt.RequestedSkill == requested && attempt.InputSent);
        var requestedCovered = sharedInputMode
            ? remainingInputMatrices.Any(pair => pair.Value.Any(plan => plan.Requested && !plan.ChoiceControllerOnly && !plan.ResourceQueueControllerOnly))
                && remainingInputMatrices.All(pair => pair.Value.Where(plan => plan.Requested && !plan.ChoiceControllerOnly && !plan.ResourceQueueControllerOnly).All(plan =>
                SubmittedRequested(pair.Key, plan.Skill)))
            : filter is null || filter.All(id => receipts.Any(r => r.Skill == id) || controllersUsedThroughActualChoice.Contains(id));
        await Write("complete.json", new { Completed = true, Retained = true, Casts = receipts.Count,
            DedicatedRouteCandidates = dedicatedCandidateCount,
            DedicatedRouteBoundary = "Only actual completed dedicated native state transitions are counted; final per-input acceptance still requires exact release and raw/Map review. Ordinary spell receipt coverage remains separate.",
            ReleaseAcceptanceMode = releaseAcceptance,
            RepeatExhaustion = repeatExhaustionResult,
            InputMatrices = sharedInputMode ? remainingInputMatrices.Select(pair => new { Character = pair.Key,
                SourceRows = pair.Value.Length, Requested = pair.Value.Count(plan => plan.Requested),
                DirectInputRequested = pair.Value.Count(plan => plan.Requested && !plan.ChoiceControllerOnly && !plan.ResourceQueueControllerOnly),
                ChoiceControllers = pair.Value.Where(plan => plan.Requested && plan.ChoiceControllerOnly).ToArray(),
                ResourceQueueControllers = pair.Value.Where(plan => plan.Requested && plan.ResourceQueueControllerOnly).ToArray(),
                Unsupported = pair.Value.Count(plan => plan.Requested && !plan.InputSupported && !plan.ChoiceControllerOnly && !plan.ResourceQueueControllerOnly),
                InitiallyUnregistered = pair.Value.Count(plan => plan.Requested && plan.NativeRegisteredValue == 0),
                SubmittedDistinct = receipts.Where(receipt => receipt.Character == pair.Key).Select(receipt => receipt.Skill).Distinct().Count(),
                UnsubmittedRequested = pair.Value.Where(plan => plan.Requested && !plan.ChoiceControllerOnly && !plan.ResourceQueueControllerOnly
                    && !SubmittedRequested(pair.Key, plan.Skill)).ToArray() }).ToArray() : null,
            RequestedCoverageComplete = requestedCovered,
            RequestedCoverageBoundary = sharedInputMode
                ? "Direct input coverage excludes complete current typed choice and resource-queue controllers. Controller classification is separate from actual child input, resource consumption, accepted effects and GUI behavior; a controller-only request set has no direct-input coverage proof."
                : "The retained ten-profession path keeps its original receipt or actual-controller-choice coverage rule.",
            ResourceSequence = new { Requested = resourceOptions.Sequence.Count, Attempts = resourceInputs.Count,
                Sent = resourceInputs.Count(input => input.Inputs.Count > 0),
                Blocked = resourceInputs.Count(input => input.Inputs.Count == 0),
                Boundary = "Sequence completion and state observation never establish effective skill/resource semantics or replace the direct input matrix." },
            OrderedInputSequence = new { ConfiguredTokens = orderedOptions.Tokens, Attempts = orderedInputs.Count,
                Sent = orderedInputs.Count(input => input.NativeInput?.Inputs.Count > 0),
                Blocked = orderedInputs.Count(input => input.NativeInput is null),
                Boundary = "Expanded children come from current complete Catalog grant graphs; only actual positive registration after their real parent request permits input. Admission and observed effects remain separate acceptance boundaries." },
            TailObservation = new { RequestedMilliseconds = tailObserveMilliseconds,
                Attempts = tailObservations.Count, Outcomes = tailObservations.Select(tail => new { tail.Outcome, tail.Reason,
                    tail.ElapsedMilliseconds, tail.ObservedFrameCount, tail.DroppedFrameCount }).ToArray(),
                Boundary = "A passive native observation window never upgrades prior input, damage or lifecycle acceptance." },
            ResourceTailObservation = new { RequestedMilliseconds = resourceTailOptions.ObserveMilliseconds,
                Attempts = resourceTailObservations.Count,
                Outcomes = resourceTailObservations.Select(tail => new { tail.Outcome, tail.Reason,
                    tail.Observation.ElapsedMilliseconds, tail.Observation.ObservedFrameCount,
                    tail.Observation.DroppedFrameCount }).ToArray(),
                Boundary = "Only an actually admitted complete positive resource sequence may open this read-only tail; elapsed time is not lifecycle acceptance." },
            ResourceAfterTailInput = new { RequestedSkill = resourceTailOptions.AfterTailSkill,
                Attempts = resourceAfterTailInputs.Count,
                Sent = resourceAfterTailInputs.Count(input => input.Input is { Inputs.Count: > 0 }),
                Outcomes = resourceAfterTailInputs.Select(input => new { input.Requested, input.Outcome, input.Reason }).ToArray(),
                Boundary = "An optional independent real input; excluded from the original resource sequence and direct input coverage counts." },
            InputCoverageBoundary = sharedInputMode ? "Every requested current source row is declared, including unsupported and unregistered rows. Complete typed choice controllers are separately classified with their actual registration and candidate children, not sent as direct inputs or counted as accepted choices. Other unsubmitted rows remain uncovered as direct inputs; resource/linked-child observations remain separate. Sent/key-up/stop and diagnostic completion never establish gameplay acceptance." : null,
            ControllersUsedThroughActualChoice = controllersUsedThroughActualChoice.Order().ToArray(),
            ResourceQueueControllerInputs = bookQueueControlInputs.ToArray(),
            PairedMarkerChoiceInputs = lanceChoiceInputs.ToArray(),
            ResonanceChoiceInputs = resonanceChoiceInputs.ToArray(),
            ControllerCoverageBoundary = "Actual registered controller plus a recorded real choice input; it is not a direct controller skill cast or semantic success.",
            UncoveredRequestedSkills = filter?.Where(id => !receipts.Any(r => r.Skill == id)
                && !(selectorPreparationOptions.Enabled && releaseAttempts.Any(attempt => attempt.RequestedSkill == id && attempt.InputSent))
                && !controllersUsedThroughActualChoice.Contains(id)).ToArray(),
            Boundary = "A completed diagnostic batch is not complete profession, graphical-client or Boss acceptance." });
        if ((filter is not null || orderedOptions.Tokens.Count > 0) && receipts.Count == 0 && !resourceOnly
            && dedicatedCandidateCount == 0)
            throw new InvalidDataException("No selected native input was prepared or registered. This zero-cast batch is not skill coverage.");

        Task Write(string name, object value) => File.WriteAllTextAsync(Path.Combine(evidence, name),
            JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
        async Task Ready()
        {
            using var response = await http.GetAsync("/health");
            var body = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(body);
            Require(response.IsSuccessStatusCode && document.RootElement.GetProperty("status").GetString() == "ready",
                "Native batch stopped because the selected fleet is not Ready.");
        }
    }
}
