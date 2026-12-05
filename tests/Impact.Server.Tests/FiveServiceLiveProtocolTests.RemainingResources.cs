using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record RemainingResourceSequenceStep(ushort Skill, bool NegativeProbe, bool WaitCooldown);
    private sealed record RemainingResourceProbeOptions(bool Enabled, bool ResourceOnly, int ObserveMilliseconds,
        IReadOnlyList<RemainingResourceSequenceStep> Sequence);

    private static RemainingResourceProbeOptions ReadRemainingResourceProbeOptions()
    {
        var enabled = Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_PROBE") == "1";
        var resourceOnly = Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_ONLY") == "1";
        var durationRaw = Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_OBSERVE_MS");
        var duration = string.IsNullOrEmpty(durationRaw) ? 2500 : int.Parse(durationRaw, System.Globalization.CultureInfo.InvariantCulture);
        if (duration is < 100 or > 30000) throw new InvalidDataException("resource-probe-observation-bound-is100..30000ms");
        var steps = (Environment.GetEnvironmentVariable("HXSY_REMAINING_RESOURCE_SEQUENCE") ?? "")
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(raw =>
            {
                var negative = raw.StartsWith('!');
                var token = negative ? raw[1..] : raw;
                var nowait = token.EndsWith(":nowait", StringComparison.Ordinal);
                if (nowait) token = token[..^7];
                if (!ushort.TryParse(token, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var skill)
                    || skill == 0 || nowait && !negative)
                    throw new InvalidDataException("resource-probe-sequence-token-invalid/" + raw);
                return new RemainingResourceSequenceStep(skill, negative, !nowait);
            }).ToArray();
        if (resourceOnly && (!enabled || steps.Length == 0))
            throw new InvalidDataException("resource-only-requires-enabled-probe-and-explicit-ordered-sequence");
        return new(enabled, resourceOnly, duration, steps);
    }

    private sealed record RemainingResourceState(ushort Opcode, long At, IReadOnlyList<uint> Slots,
        int FirstValue, int SecondValue, float? TimerSeconds, string Hex);
    private sealed record RemainingResourceEffect(uint Effect, uint SourceKey, ushort Stack, long ExpiresUtcMs, string Hex);
    private sealed record RemainingResourceInputPlan(ushort Requested, ushort ExpectedExecutionSkill, string Family,
        string Status, string Reason, bool CanSend, bool Indirect, ushort Parent, ushort ParentRegisteredValue,
        string ParentKind, uint Selector, uint TargetMode, bool ResourcePrerequisiteObserved,
        IReadOnlyList<uint> RequiredEffects, IReadOnlyList<RemainingResourceEffect> ObservedEffectSources,
        RemainingResourceState? ResourceBefore)
    {
        public string InputBoundary => "Protocol-driven candidate from the current complete controller/base graph. "
            + "No partyLearned mutation, borrowed permanent registration, scene resource write or UI acceptance is implied. "
            + "Native Buff sources are observable prerequisites; the server still owns the exact caster/incarnation gate.";
    }
    private sealed record RemainingResourceInputEvidence(RemainingResourceInputPlan Plan,
        PartyCastReceipt? Receipt, string Outcome, string? Error, IReadOnlyList<RemainingNativeInput> Inputs,
        IReadOnlyList<ShieldProbeFrame> Frames, RemainingResourceState? ResourceAfter,
        IReadOnlyList<RemainingResourceEffect> EffectsAfter, bool NegativeProbe, long DroppedFrameCount)
    {
        public RemainingReleaseObservation? ReleaseObservation { get; init; }
        public string Boundary => "Actual retained Role wire only. Resource frames establish displayed state, not effective damage, "
            + "healing, hidden-skill execution or lifecycle success; use exact C_Spell/C_Enchant results, source keys and committed HP separately.";
    }

    // Attach from this Role's onZoneOpened callback to retain initial state, or
    // after Ready and record missing initial state explicitly. Never seed this
    // observer with synthesized resource values or carry it across zone leases.
    private sealed class RemainingResourceProbe : IDisposable
    {
        private readonly IDisposable observation;
        private readonly ConcurrentQueue<ShieldProbeFrame> frames = new();
        private long droppedFrames;
        private readonly ConcurrentDictionary<(uint Actor, uint Effect, uint Source), RemainingResourceEffect> effects = new();
        internal Role Owner { get; }
        internal Native Wire { get; }
        internal RemainingResourceProbe(Role owner, Native wire)
        {
            Owner = owner; Wire = wire;
            observation = wire.Observe(packet =>
            {
                var opcode = Id(packet);
                if (!IsWhipFrame(opcode) && opcode is not (8034 or 49261 or 51698 or 39648)
                    && opcode != RequestFailurePackets.FailureMessage) return false;
                var hex = Convert.ToHexString(packet);
                frames.Enqueue(new(Stopwatch.GetTimestamp(), opcode, hex));
                while (frames.Count > 4096 && frames.TryDequeue(out _)) Interlocked.Increment(ref droppedFrames);
                if (opcode == RequestFailurePackets.FailureMessage) wire.AcknowledgeExpectedFailure(packet);
                if (owner.ReadRemainingResourceBuff(packet) is { } buff)
                {
                    var key = (buff.Actor, buff.Effect, buff.SourceKey);
                    if (opcode == BuffPackets.AddMessage && buff.RemainingTenths is { } remaining)
                        effects[key] = new(buff.Effect, buff.SourceKey, buff.Stacks ?? 1,
                            remaining < 0 ? long.MaxValue : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + remaining * 100L, hex);
                    else if (opcode is BuffPackets.RemoveMessage or BuffPackets.RemovalRefreshMessage) effects.TryRemove(key, out _);
                }
                return false;
            }, 1);
        }
        internal ShieldProbeFrame[] Frames => frames.ToArray();
        internal long DroppedFrames => Interlocked.Read(ref droppedFrames);
        internal RemainingResourceEffect[] OwnEffects => effects.Where(pair => pair.Key.Actor == Owner.Character.Id
            && pair.Value.ExpiresUtcMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 100)
            .Select(pair => pair.Value).ToArray();
        internal RemainingResourceState? Current(uint mask)
        {
            foreach (var frame in frames.Reverse())
            {
                var p = Convert.FromHexString(frame.Hex);
                if (mask is 4096 or 262144 && frame.Opcode == 8034 && p.Length == 10
                    && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == mask)
                {
                    var value = BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(6));
                    if (mask == 4096 && value is < 0 or > 1000)
                        throw new InvalidDataException("Current own Holy class-resource value is outside0..1000.");
                    return new(frame.Opcode, frame.At, [], value, 0, null, frame.Hex);
                }
                if (mask == 32768 && frame.Opcode == 51698 && p.Length >= 4)
                {
                    var count = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2));
                    if (count > 3 || p.Length != 4 + count * 2) continue;
                    var notes = Enumerable.Range(0, count).Select(i => (uint)BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(4 + i * 2))).ToArray();
                    if (notes.Any(note => note is < 1 or > 3)) continue;
                    return new(frame.Opcode, frame.At, notes, 0, 0, null, frame.Hex);
                }
                if (mask == 65536 && frame.Opcode == 39648 && p.Length >= 6)
                {
                    var count = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2));
                    if (count > 2 || p.Length != 6 + count) continue;
                    var wings = p.Skip(4).Take(count).Select(value => (uint)value).ToArray();
                    if (wings.Any(wing => wing is < 1 or > 2) || p[4 + count] + p[5 + count] > 100) continue;
                    return new(frame.Opcode, frame.At, wings, p[4 + count], p[5 + count], null, frame.Hex);
                }
                if (mask == 16 && frame.Opcode == 49261 && p.Length >= 8)
                {
                    var count = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2));
                    if (count > 4 || p.Length != 8 + count * 4) continue;
                    var loaded = Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4 + i * 4))).ToArray();
                    var timer = BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4 + count * 4)));
                    if (loaded.Any(id => id == 0) || !float.IsFinite(timer) || timer < 0) continue;
                    return new(frame.Opcode, frame.At, loaded, 0, 0, timer, frame.Hex);
                }
            }
            return null;
        }
        public void Dispose() => observation.Dispose();
    }

    private sealed partial class Role
    {
        internal PartyBuffFrame? ReadRemainingResourceBuff(byte[] packet) => PartyBuff(packet, 0);

        internal RemainingResourceProbe ObserveRemainingResources(Native? actualWire = null)
        {
            var wire = actualWire ?? PartyWire;
            Require(ReferenceEquals(wire, PartyWire), "Resource observation must bind this exact current Role wire.");
            return new(this, wire);
        }

        internal async Task<RemainingResourceInputEvidence[]> RunRemainingResourceSequence(RemainingResourceProbe probe,
            RemainingResourceProbeOptions options, ClientSkillCatalog skills, ClientSpellVariableCatalog variables,
            ushort actualLevel, uint[] hostileTargets, string phase)
        {
            var evidence = new List<RemainingResourceInputEvidence>();
            if (!options.Enabled) return [];
            foreach (var step in options.Sequence)
            {
                var row = await CastRemainingResourceInput(probe, skills, variables, step.Skill, actualLevel,
                    hostileTargets, phase + "/step" + evidence.Count, options.ObserveMilliseconds, step.NegativeProbe, step.WaitCooldown);
                evidence.Add(row);
                if (row.Error is not null || !row.Plan.CanSend || row.DroppedFrameCount != 0
                    || !step.NegativeProbe && row.Receipt?.Rejected == true) break;
            }
            return evidence.ToArray();
        }

        internal RemainingResourceInputPlan PlanRemainingResourceInput(RemainingResourceProbe probe,
            ClientSkillCatalog skills, ClientSpellVariableCatalog variables, ushort requested, ushort actualLevel,
            bool negativeProbe = false)
        {
            Require(ReferenceEquals(probe.Owner, this) && ReferenceEquals(probe.Wire, PartyWire),
                "Resource evidence belongs to another Role or retired zone wire.");
            var data = variables.GetByClientId(requested) ?? throw new InvalidDataException("resource-input-current-row-missing");
            var skill = skills.GetByClientId(requested) ?? throw new InvalidDataException("resource-input-has-no-player-definition");
            if (data.WeaponClassMask != Character.ClassId || data.WeaponClassMask is not (16 or 32768 or 65536 or 262144))
                throw new InvalidDataException("resource-input-current-profession-family-mismatch");
            var state = probe.Current(data.WeaponClassMask);
            var observed = probe.OwnEffects;
            bool Held(uint effect) => observed.Any(value => value.Effect == effect && value.SourceKey != 0);
            ushort parent = requested, expected = requested;
            var parentKind = "actual-positive-native-registration";
            var family = ""; var indirect = false; var gated = false; var resourceReady = true;
            var reason = "current-source-direct-input";
            IReadOnlyList<uint> required = [];
            if (data.WeaponClassMask == 16)
            {
                family = "dual-pistol";
                if (data.DefinitionSelectorRaw != 5 || data.Variables.Count != 0)
                    throw new InvalidDataException("resource-input-not-selector5-magazine-cast");
                _ = variables.DualPistol.Definition;
                reason = state is null ? "ordinary-positive-input; magazine-before-not-observed" : "actual-S49261-magazine-before-observed";
            }
            else if (data.WeaponClassMask == 32768)
            {
                family = "resonance";
                var definition = variables.Resonance.Get(requested);
                if (definition.Selector == 27)
                {
                    var controllers = variables.Resonance.ReleaseControllers(requested)
                        .Where(id => partyLearned.GetValueOrDefault(id) > 0).ToArray();
                    if (controllers.Length != 1) throw new InvalidDataException("resource-input-unique-positive-controller-unavailable");
                    parent = controllers[0]; parentKind = "current-controller-choice-graph"; indirect = gated = true;
                    resourceReady = state is not null && state.Slots.SequenceEqual(definition.Notes.Select(note => (uint)note));
                    reason = "current-controller + exact-ordered-native-notes";
                }
            }
            else if (data.WeaponClassMask == 65536)
            {
                family = "dragon-puppet";
                var catalog = variables.DragonPuppet;
                var definition = catalog.Find(requested) ?? throw new InvalidDataException("resource-input-no-puppet-resource-gate");
                var markers = catalog.Markers;
                if (definition.IsRelease)
                {
                    required = [definition.RequiredEffect]; gated = true;
                    resourceReady = state is not null && state.FirstValue + state.SecondValue == catalog.Policy.MaximumEnergy
                        && (!definition.RequiresBalancedEnergy || state.FirstValue == state.SecondValue) && Held(definition.RequiredEffect);
                    reason = "actual-native-full/ratio-state + live-required-effect";
                }
                else
                {
                    var boost = definition.Mode == 1 ? markers.HammerBoost : markers.CannonBoost;
                    var enhanced = Held(boost) || Held(markers.EnhancedCarrier);
                    if (definition.Enhanced)
                    {
                        parent = definition.BaseSkillId; parentKind = "current-paired-selector-and-spell-group";
                        indirect = gated = true; required = [boost, markers.EnhancedCarrier];
                        resourceReady = state is not null && enhanced;
                        reason = "actual-positive-base + native-resource + one-live-enhancement-source";
                    }
                    else if (enhanced) expected = definition.EnhancedSkillId;
                }
            }
            else
            {
                family = "dragon-staff";
                var definition = variables.DragonStaff.Get(requested);
                if (definition.Selector == 32)
                {
                    parent = definition.BaseSkill; parentKind = "current-base-variant-vector"; indirect = gated = true;
                    required = [definition.RequiredEffect]; resourceReady = state is not null && Held(definition.RequiredEffect);
                    reason = "actual-positive-base + native-power + live-exact-required-effect";
                }
            }
            // This is the actual server registration snapshot only. In
            // particular, do not insert requested into partyLearned/context.
            var assessment = skills.AssessLearning(parent, new(actualLevel, checked((uint)Character.ClassId), 0, partyLearned));
            var rank = partyLearned.GetValueOrDefault(parent);
            var canSend = rank > 0 && assessment.MeetsKnownConditions && (!gated || resourceReady || negativeProbe);
            var status = !canSend ? "blocked-input-prerequisite" : indirect
                ? negativeProbe ? "planned-indirect-negative-input" : "planned-indirect-input"
                : negativeProbe ? "planned-direct-negative-input" : "planned-direct-input";
            if (rank == 0 || !assessment.MeetsKnownConditions) reason = "actual-parent-registration-or-learning-" + assessment.Status;
            else if (gated && !resourceReady) reason += "; native-prerequisite-not-established";
            return new(requested, expected, family, status, reason, canSend, indirect, parent, rank, parentKind,
                data.DefinitionSelectorRaw, data.TargetModeRaw, resourceReady, required,
                observed.Where(value => required.Contains(value.Effect)).ToArray(), state);
        }

        internal async Task<RemainingResourceInputEvidence> CastRemainingResourceInput(RemainingResourceProbe probe,
            ClientSkillCatalog skills, ClientSpellVariableCatalog variables, ushort requested, ushort actualLevel,
            uint[] hostileTargets, string phase, int observationMilliseconds, bool negativeProbe = false,
            bool waitCooldown = true)
        {
            Require(observationMilliseconds is >= 100 and <= 30000 && (waitCooldown || negativeProbe),
                "Resource observation must be bounded; skipping real cooldown is an explicit negative probe only.");
            var inputs = new List<RemainingNativeInput>();
            var plan = PlanRemainingResourceInput(probe, skills, variables, requested, actualLevel, negativeProbe);
            PartyCastReceipt? receipt = null; string outcome = plan.Status; string? error = null;
            RemainingReleaseObservation? releaseObservation = null;
            if (!plan.CanSend) return Evidence();
            await combatCastInput.WaitAsync();
            try
            {
                var parent = skills.GetByClientId(plan.Parent) ?? throw new InvalidDataException("resource-input-parent-definition-unavailable");
                if (waitCooldown) await WaitNativeProbeCooldown(parent);
                var requestedDefinition = skills.GetByClientId(requested)!;
                var source = requestedDefinition.Source?.RawFields;
                if ((requestedDefinition.Flags & (1UL << 34)) != 0)
                    throw new InvalidDataException("resource-input-held-shape-use-qualified-remaining-input-driver");
                var recovery = source is { Count: 87 } && source[54] == "7" && plan.TargetMode is 3 or 4;
                var self = plan.TargetMode is 1 or 2 or 3 || recovery;
                var target = self ? checked((uint)Character.Id)
                    : hostileTargets.Length > 0 ? hostileTargets[0] : throw new InvalidDataException("resource-input-live-hostile-target-unavailable");
                PartyPositionPreparation? position = null;
                if (!self) position = await PreparePartyPosition(requestedDefinition, target, phase);
                await SelectPartyTarget(target);
                // Movement/waiting can change resource clocks and finite
                // marker lifetimes. Re-evaluate the actual latest evidence.
                plan = PlanRemainingResourceInput(probe, skills, variables, requested, actualLevel, negativeProbe);
                if (!plan.CanSend) { outcome = plan.Status; return Evidence(); }
                if (probe.DroppedFrames != 0) throw new InvalidDataException("resource-probe-frame-budget-exceeded; no completeness/absence claim");
                var opcode = plan.TargetMode <= 3 ? CombatRequests.CenteredSkillMessage : CombatRequests.TargetedSkillMessage;
                var packet = new PacketWriter(opcode).U16(requested).U32(plan.TargetMode <= 3 ? 0 : target).U16(0).Build();
                var actual = skills.GetByClientId(plan.ExpectedExecutionSkill) ?? requestedDefinition;
                var releaseContext = RemainingReleaseAcceptanceEnabled ? PrepareRemainingReleaseContext(actual, plan.Parent) : null;
                var input = new RemainingNativeInput(phase + "/" + plan.Status, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, Convert.ToHexString(packet));
                inputs.Add(input); await PartyWire.Send(packet); Volatile.Write(ref partyLastCastAt, input.At);
                if (releaseContext is null) await Task.Delay(observationMilliseconds);
                else releaseObservation = await ObserveRemainingReleaseWindow(releaseContext, input, requested,
                    plan.TargetMode <= 3 ? checked((uint)Character.Id) : target, () => probe.Frames,
                    () => probe.DroppedFrames, observationMilliseconds);
                if (probe.DroppedFrames != 0) throw new InvalidDataException("resource-probe-frame-budget-exceeded; no completeness/absence claim");
                receipt = CaptureNativeSkillInput(actual, target, phase, input.At, input.Utc, input.Hex, probe.Frames, Stopwatch.GetTimestamp())
                    with { PositionPreparation = position,
                        ObservationInterrupted = RemainingReleaseAcceptanceEnabled && releaseObservation is not { WindowComplete: true, DroppedFrames: 0 } };
                outcome = "native-resource-input-sent; outcome-not-auto-promoted";
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            { outcome = "resource-input-error"; error = failure.ToString(); }
            finally { combatCastInput.Release(); }
            return Evidence();

            RemainingResourceInputEvidence Evidence() => new(plan, receipt, outcome, error, inputs.ToArray(), probe.Frames,
                probe.Current(checked((uint)Character.ClassId)), probe.OwnEffects, negativeProbe, probe.DroppedFrames)
                { ReleaseObservation = releaseObservation };
        }
    }
}
