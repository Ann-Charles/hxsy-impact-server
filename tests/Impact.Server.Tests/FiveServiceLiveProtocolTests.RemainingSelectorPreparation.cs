using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingSelectorPreparationOptions(string Mode, int EarlyKeyUpMilliseconds,
        int WaitResourceMilliseconds)
    {
        public bool Enabled => Mode.Length != 0;
        public bool Early => Mode == "selector8-early-key-up";
    }

    private static RemainingSelectorPreparationOptions ReadRemainingSelectorPreparationOptions()
    {
        var mode = Environment.GetEnvironmentVariable("HXSY_REMAINING_PREPARATION_MODE") ?? "";
        Require(mode is "" or "selector8-early-key-up" or "selector8-full-key-up",
            "Preparation mode must explicitly name the current source-qualified early/full selector8 route.");
        static int Read(string key, int fallback) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } text
            ? int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture) : fallback;
        var early = Read("HXSY_REMAINING_PREPARATION_EARLY_MS", 25);
        var wait = Read("HXSY_REMAINING_PREPARATION_RESOURCE_WAIT_MS", 45000);
        Require(early is >= 1 and <= 30000 && wait is >= 1000 and <= 45000,
            "Preparation timing parameters are outside their bounded observation scope.");
        return new(mode, early, wait);
    }

    private sealed partial class Role
    {
        internal async Task<RemainingProfessionInputEvidence> CastRemainingSelectorPreparation(
            PlayerSkillDefinition masterSkill, RemainingProfessionInputPlan sourcePlan, uint[] hostileTargets,
            string phase, int milliseconds, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            RemainingSelectorPreparationOptions options, RemainingResourceProbe probe)
        {
            var plan = sourcePlan with { InputKind = options.Mode };
            var inputs = new List<RemainingNativeInput>();
            RemainingNativeInput? main = null, keyUp = null;
            RemainingResourceState? before = null, after = null;
            RemainingReleaseObservation? observation = null;
            ShieldProbeFrame? preparationFrame = null, fallbackFrame = null;
            PartyPositionPreparation? position = null;
            RemainingTargetGeometry? geometryBefore = null;
            NativeReceiptObservationScope? receiptObservationScope = null;
            PlayerSkillDefinition execution = masterSkill;
            ushort variantId = 0, rank = 0;
            int preparationMilliseconds = 0;
            uint target = 0;
            string? error = null;
            var outcome = "selector-preparation-not-sent";
            await combatCastInput.WaitAsync();
            try
            {
                Require(options.Enabled && RemainingReleaseAcceptanceEnabled && sourcePlan.InputSupported
                    && sourcePlan.Requested && sourcePlan.InputKind == "ordinary"
                    && Environment.GetEnvironmentVariable("HXSY_REMAINING_DIRECT_RELEASE") != "1"
                    && ReferenceEquals(probe.Owner, this) && ReferenceEquals(probe.Wire, PartyWire),
                    "Selector preparation requires the exact retained wire, ordinary source and explicit independent mode.");
                var family = variables.GetByClientId(masterSkill.SkillId);
                Require(family is { DefinitionSelectorRaw: 8, Variables.Count: 1 }
                    && family.Variables.TryGetValue(1, out var vector) && vector.Count == 1
                    && vector[0] is > 0 and <= ushort.MaxValue
                    && family.WeaponClassMask == Character.ClassId && masterSkill.ClassMask == Character.ClassId
                    && masterSkill.Source is { RawFields.Count: 87 } source
                    && source.SourceSha256 == family.SourceSha256 && source.SourceRow == family.SourceRow
                    && masterSkill.Flags == family.DefinitionFlagsRaw,
                    "Current complete selector8 master/key1 vector/source/owner is unavailable.");
                variantId = checked((ushort)family!.First(1)!.Value);
                rank = partyLearned.GetValueOrDefault(masterSkill.SkillId);
                Require(rank > 0 && variantId != masterSkill.SkillId, "Actual positive separate master registration is required.");
                var definitions = new ClientTargetedSkillCatalog(Resources());
                var normal = definitions.Get(masterSkill.SkillId, rank, out var reason)
                    ?? throw new InvalidDataException(reason);
                var variant = definitions.Get(variantId, normal.FormulaKey, out reason)
                    ?? throw new InvalidDataException(reason);
                Require(normal.Kind is 2 or 18 && normal.Kind == masterSkill.Kind && variant.Kind == normal.Kind
                    && normal.WeaponMask == family.WeaponClassMask && variant.WeaponMask == normal.WeaponMask
                    && normal.TargetMode == plan.TargetMode && variant.TargetMode == normal.TargetMode
                    && variant.SpellSha256 == normal.SpellSha256 && variant.FormulaKey == normal.FormulaKey,
                    "Current master/variant kind, weapon, target or inherited formula differs.");
                Require(new ClientPlayerSkillTimingCatalog(Resources()).TryCreatePreparation(Character.Appearance,
                    masterSkill, out var preparation, out reason), reason ?? "Current master preparation is unavailable.");
                preparationMilliseconds = checked(preparation!.Tenths * 100);
                Require(preparationMilliseconds is > 0 and <= 30000,
                    "Master source preparation exceeds this bounded input tool.");
                if (options.Early)
                    Require(options.EarlyKeyUpMilliseconds < preparationMilliseconds
                        && normal.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0"
                        && variant.RawFields[ClientSpellFieldEvidence.RequiredCastItemIndex] is "" or "0",
                        "Early fallback requires a real shorter hold and the public no-cast-item shape.");
                var programs = new CurrentSkillEffectCatalog(Resources()).Programs;
                Require(normal.EffectIds.Concat(variant.EffectIds).Distinct()
                    .All(id => programs.Get(id).Program is { Gaps.Count: 0 }),
                    "Current master/variant root program is incomplete.");
                execution = options.Early ? masterSkill : skills.GetByClientId(variantId)
                    ?? throw new InvalidDataException("Current variant has no execution timing definition.");
                var executionRank = partyLearned.GetValueOrDefault(execution.SkillId);
                Require(executionRank == 0 || executionRank == rank,
                    "An unrelated native variant rank cannot replace the current master's inherited formula.");
                var context = PrepareRemainingReleaseContext(execution,
                    options.Early ? null : masterSkill.SkillId);
                Require(context.ActualRank == rank && context.ConcurrentMovement is null,
                    "This initial selector preparation capability needs exact inherited rank and an ordinary action outlet.");
                context = context with { Timing = context.Timing with { PreparationMilliseconds = preparationMilliseconds } };
                Require(context.Timing.SourceObservationMilliseconds <= context.WindowBudgetMilliseconds,
                    "Master preparation plus the complete execution Motion/End exceeds the current observation budget.");
                receiptObservationScope = SelectRemainingReceiptObservationScope(context,
                    plan.TargetMode <= 3 ? checked((uint)Character.Id) : hostileTargets[0], hostileTargets);
                await WaitNativeProbeCooldown(masterSkill);
                target = plan.TargetMode <= 3 ? checked((uint)Character.Id)
                    : hostileTargets.Length == 1 ? hostileTargets[0]
                    : throw new InvalidDataException("Selector preparation needs one exact actual hostile observation target.");
                if (plan.TargetMode > 3) position = await PreparePartyPosition(masterSkill, target, phase);
                await SelectPartyTarget(target);
                var waitAt = Stopwatch.GetTimestamp();
                while ((before = probe.Current(family.WeaponClassMask))?.FirstValue != 1000)
                {
                    Require(BossOwnHp > 0, "The actual owner died while waiting for native full resource.");
                    Require(probe.DroppedFrames == 0, "Resource observer overflow; no resource eligibility claim.");
                    if (Stopwatch.GetElapsedTime(waitAt).TotalMilliseconds >= options.WaitResourceMilliseconds)
                        throw new TimeoutException("Actual own class-resource full value was not observed; no resource mutation.");
                    await Task.Delay(20);
                }
                Require(BossOwnHp > 0 && probe.DroppedFrames == 0
                    && partyLearned.GetValueOrDefault(masterSkill.SkillId) == rank,
                    "Actual owner, native rank or source observer changed before the real input.");
                geometryBefore = CaptureRemainingTargetGeometry(hostileTargets);
                main = await Send(new PacketWriter(plan.TargetMode <= 3 ? CombatRequests.CenteredSkillMessage
                    : CombatRequests.TargetedSkillMessage).U16(masterSkill.SkillId)
                    .U32(plan.TargetMode <= 3 ? 0 : target).U16(0).Build(), phase + "/actual-input");
                Volatile.Write(ref partyLastCastAt, main.At);
                var expectedContext = plan.TargetMode <= 3 ? checked((uint)Character.Id) : target;
                var waitPreparation = Stopwatch.GetTimestamp();
                while (preparationFrame is null)
                {
                    var local = probe.Frames.Where(frame => frame.At >= main.At).ToArray();
                    Require(!local.Any(frame => frame.Opcode == RequestFailurePackets.FailureMessage), "Actual native preparation was refused.");
                    foreach (var frame in local.Where(frame => frame.Opcode == SkillCastPackets.StartMessage))
                    {
                        var raw = Convert.FromHexString(frame.Hex);
                        if (raw.Length != 14 || U16(raw, 2) != masterSkill.SkillId) continue;
                        Require(raw[12] != 0, "The original master preparation was rejected.");
                        Require(U32(raw, 4) * 100L == preparationMilliseconds && U32(raw, 8) == expectedContext
                            && raw[12] == 1 && raw[13] == 1, "Exact positive master preparation/context/action flags differ.");
                        preparationFrame = frame; break;
                    }
                    if (preparationFrame is not null) break;
                    if (Stopwatch.GetElapsedTime(waitPreparation).TotalMilliseconds >= 5000)
                        throw new TimeoutException("The exact native master preparing frame was not observed.");
                    await Task.Delay(10);
                }
                var held = options.Early ? options.EarlyKeyUpMilliseconds : checked(preparationMilliseconds + 250);
                while (held - Stopwatch.GetElapsedTime(preparationFrame.At).TotalMilliseconds is > 0 and var remaining)
                    await Task.Delay(TimeSpan.FromMilliseconds(remaining));
                keyUp = await Send(new PacketWriter(CombatRequests.ReleasePreparationMessage).Build(), phase + "/actual-key-up");
                var actualHold = Stopwatch.GetElapsedTime(preparationFrame.At, keyUp.At).TotalMilliseconds;
                Require(actualHold >= held && (!options.Early || actualHold < preparationMilliseconds),
                    "Actual early key-up missed its bounded native preparation window; preserve the real input.");
                observation = await ObserveRemainingReleaseWindow(context, main, masterSkill.SkillId, expectedContext,
                    () => probe.Frames, () => probe.DroppedFrames, milliseconds);
                var window = probe.Frames.Where(frame => main.At <= frame.At && frame.At <= observation.EndedAt).ToArray();
                var starts = window.Where(frame => frame.Opcode == SkillCastPackets.StartMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 14 } raw
                    && (U16(raw, 2) == masterSkill.SkillId || U16(raw, 2) == variantId)).ToArray();
                if (options.Early)
                {
                    Require(starts.Length == 2 && starts[0] == preparationFrame && starts[1].At >= keyUp.At
                        && Convert.FromHexString(starts[1].Hex).SequenceEqual(SkillCastPackets.InstantStart(masterSkill.SkillId)),
                        "Early key-up needs both original master preparation and later exact master InstantStart.");
                    fallbackFrame = starts[1];
                }
                else Require(starts.Length == 1 && starts[0] == preparationFrame,
                    "Full preparation must not manufacture a separate variant Start.");
                var actions = window.Where(frame => PartyAction(Convert.FromHexString(frame.Hex)) is { } action
                    && (action.Skill == masterSkill.SkillId || action.Skill == variantId)).ToArray();
                Require(context.Timing.Actionless
                    ? context.ActionlessSelfEffect && observation.ActionlessRootEffects.Count > 0 && actions.Length == 0
                    : actions.Length > 0 && actions.All(frame => PartyAction(Convert.FromHexString(frame.Hex))!.Value.Skill == execution.SkillId)
                        && actions.Select(frame => PartyAction(Convert.FromHexString(frame.Hex))!.Value.Cast).Distinct().Count() == 1,
                    "One exact expected execution action/cast or newly installed actionless self root is required; positive damage is not required.");
                Require(observation.WindowComplete && !observation.TimedOut && observation.DroppedFrames == 0,
                    "Full current execution Motion/last-hit End and tail are incomplete.");
                after = probe.Current(family.WeaponClassMask);
                outcome = "selector-preparation-native-observed-pending-independent-review";
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                outcome = "selector-preparation-input-error"; error = failure.ToString();
                if (observation is not null) observation = observation with { WindowComplete = false,
                    Reason = "selector-preparation-input-error/" + failure.Message };
            }
            finally { combatCastInput.Release(); }
            var frames = probe.Frames;
            var receipt = main is null ? null : CaptureNativeSkillInput(execution, target, phase, main.At,
                main.Utc, main.Hex, frames, Stopwatch.GetTimestamp(), observationScope: receiptObservationScope)
                with { PositionPreparation = position,
                    ObservationInterrupted = observation is not { WindowComplete: true, DroppedFrames: 0 } };
            // Receipt.Accepted is left exactly as parsed. A full variant has no
            // independent S40994 Start; original master admission is separate.
            return new(plan, receipt, outcome, error, inputs, frames, [], StarballDestiny, StarballDestiny,
                preparationFrame is null ? null : U32(Convert.FromHexString(preparationFrame.Hex), 4))
            {
                CooldownWaited = true, ReleaseObservation = observation, AcceptedPreparationFrame = preparationFrame,
                ExpectedPreparationContextActor = plan.TargetMode <= 3 ? checked((uint)Character.Id) : target,
                PreparationKeyUpInput = keyUp, ExplicitHoldRequested = true,
                PreparationToKeyUpMs = preparationFrame is null || keyUp is null ? null
                    : Stopwatch.GetElapsedTime(preparationFrame.At, keyUp.At).TotalMilliseconds,
                HostileGeometryBeforeInput = geometryBefore, HostileGeometryAfterObservation = CaptureRemainingTargetGeometry(hostileTargets),
                SelectorPreparation = new { SchemaVersion = 1, options.Mode, RequestedMaster = masterSkill.SkillId,
                    ExpectedExecution = execution.SkillId, Variant = variantId, ActualParentNativeRank = rank,
                    QpcFrequency = Stopwatch.Frequency, ResourceClassMask = Character.ClassId, ResourceFullValue = 1000,
                    ResourceBefore = before, ResourceAfter = after,
                    MasterPreparationMilliseconds = preparationMilliseconds,
                    RequestedMasterAdmission = preparationFrame, MasterFallbackAdmission = fallbackFrame,
                    KeyUp = keyUp, ExactVariantStartNotAssumed = true, PositiveDamageRequired = false,
                    NativeRequestTargetActorId = receipt?.NativeRequestTargetActorId,
                    ObservationTargetActorId = receipt?.ObservationTargetActorId,
                    ObservationTargetKind = receipt?.ObservationTargetKind,
                    Boundary = "Native full-resource/prepare/keyup/action/End evidence only, pending typed raw replay. No learned/resource/cooldown writes; native Miss is a real result. Receiver QPC is not the server scheduler clock." }
            };

            async Task<RemainingNativeInput> Send(byte[] raw, string label)
            {
                var input = new RemainingNativeInput(label, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(raw));
                inputs.Add(input); await PartyWire.Send(raw); return input;
            }
            static ushort U16(byte[] raw, int at) => BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(at));
            static uint U32(byte[] raw, int at) => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(at));
        }
    }
}
