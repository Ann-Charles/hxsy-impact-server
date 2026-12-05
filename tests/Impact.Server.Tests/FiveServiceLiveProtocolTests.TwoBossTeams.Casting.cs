using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossCastTiming(ushort Skill, ushort Registered, bool Actionless, int PreparationMilliseconds,
        int LastHitMilliseconds, int EndMilliseconds, int CastGateMilliseconds, string? Model, uint Action,
        string? MotionSha256, string? KfmSha256)
    {
        public int SourceObservationMilliseconds => checked(PreparationMilliseconds
            + Math.Max(LastHitMilliseconds, Math.Max(EndMilliseconds, CastGateMilliseconds)) + 1500);
    }
    private sealed record BossCasterGate(bool Ready, string Reason, long? ReadyAfter, BossNativeFrame? Accepted,
        BossNativeFrame? Action, BossNativeFrame? Cleared, BossCastTiming? Timing);
    private sealed record BossRecoveryCapture(PartyCastReceipt Receipt, bool Complete, string Boundary);
    private static readonly Lazy<BossCastTimingCatalog> sharedBossCastTiming = new(() => new(Resources()));

    private sealed class BossCastTimingCatalog(ClientResourceCatalog resources)
    {
        private readonly ClientTargetedSkillCatalog targeted = new(resources);
        private readonly ClientPlayerSkillTimingCatalog timing = new(resources);
        private readonly ClientModelActionCatalog actions = new(resources);
        private readonly ClientMotionCatalog motions = new(resources);
        private readonly ConcurrentDictionary<(ushort Skill, ushort Registered, string Appearance), BossCastTiming> cache = new();
        private readonly ClientSkillCatalog skills = new(resources);

        internal BossCastTiming Get(Role role, PlayerSkillDefinition skill, long? acceptedAt = null,
            ushort? actualParentRegisteredRank = null)
        {
            if (role.BossExpectedExecutionSkill(skill.SkillId, acceptedAt) is var execution && execution != skill.SkillId)
                skill = skills.GetByClientId(execution) ?? throw new InvalidDataException("Current controller execution lacks its exact source timing definition.");
            var registered = role.partyLearned.GetValueOrDefault(skill.SkillId);
            if (registered == 0) registered = role.BossDerivedTimingRank(skill.SkillId, acceptedAt);
            // The explicit remaining-resource probe already qualifies the
            // exact real parent and its current marker/resource entitlement.
            // Reading its rank does not add a native/permanent learned key.
            if (registered == 0 && actualParentRegisteredRank is > 0) registered = actualParentRegisteredRank.Value;
            Require(registered > 0 && role.Character.Appearance.Length >= 32, "Boss cast timing needs this owner's actual native registered value and appearance.");
            return cache.GetOrAdd((skill.SkillId, registered, Convert.ToHexString(role.Character.Appearance)), _ => Read());
            BossCastTiming Read()
            {
                var definition = targeted.Get(skill.SkillId, registered, out var reason) ?? throw new InvalidDataException(reason);
                Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason),
                    reason ?? "Current independent caster gate is unavailable.");
                var source = skill.Source ?? throw new InvalidDataException("Current Boss cast source is unavailable.");
                Require(source.RawFields.Count == 87, "Boss cast source layout is incomplete.");
                var prepared = source.RawFields[31] is "8" or "34" || (skill.Flags & (1UL << 34)) != 0
                    || PlayerSkillPreparationPolicy.IsOrdinary(skill.Kind, skill.Flags, source.RawFields);
                var preparation = 0;
                if (prepared)
                {
                    Require(timing.TryCreatePreparation(role.Character.Appearance, skill, out var value, out reason),
                        reason ?? "Current Boss cast preparation is unavailable.");
                    preparation = checked(value!.Tenths * 100);
                }
                // Explicit complete actionless categories need no Motion; an
                // unknown or missing Motion never gets a zero-time fallback.
                if (definition.IsActionlessSelfEffect || definition.IsActionlessTargetCommand)
                    return new(skill.SkillId, registered, true, preparation, 0, 0, checked(gate * 100), null,
                        definition.AnimationSelector, null, null);
                var body = (BinaryPrimitives.ReadUInt64LittleEndian(role.Character.Appearance.AsSpan(24, 8)) >> 36) & 3;
                var path = body switch { 0 => "char/g.kfm", 1 => "char/b.kfm", 2 => "char/l.kfm", _ => "char/s.kfm" };
                var model = actions.Get(path).Definition ?? throw new InvalidDataException("Current Boss caster model is unavailable.");
                var action = checked((int)definition.AnimationSelector);
                Require(model.FindAction(action) is not null, "Current Boss caster model lacks the actual action.");
                var motion = motions.Get(model.Source.Prefix.ModelKey, action).Definition
                    ?? throw new InvalidDataException("Current Boss caster action timeline is unavailable.");
                Require(motion.DeclaredKeyCount == motion.Keys.Count
                    && motion.Keys.All(key => float.IsFinite(key.TimeSeconds) && key.TimeSeconds >= 0),
                    "Boss cast timing requires all declared finite current text keys.");
                var ends = motion.Keys.Where(key => key.Name == "end").ToArray();
                var hits = motion.Keys.Where(key => key.Name.Contains("hit", StringComparison.Ordinal)).OrderBy(key => key.TimeSeconds).ToArray();
                if (definition.IsSelfEffectCast && definition.Damage.Attribute == 7 && hits.Length == 0 && ends.Length == 1) hits = ends;
                Require(ends.Length == 1 && ends[0].TimeSeconds is > 0 and <= 600 && hits.Length > 0
                    && hits.All(key => key.TimeSeconds <= ends[0].TimeSeconds), "Boss cast needs a complete current hit/end schedule.");
                Require(CandidatePlayerSkillHitExpansion.TryCreate(definition, hits, out var expanded, out reason) && expanded.Count > 0,
                    reason ?? "Current Boss cast hit expansion is unavailable.");
                var lastHit = Math.Max(checked(expanded.Max(key => key.Tenths) * 100),
                    checked((int)Math.Ceiling(expanded.Max(key => key.Source.TimeSeconds) * 1000d)));
                return new(skill.SkillId, registered, false, preparation, lastHit,
                    checked((int)Math.Ceiling(ends[0].TimeSeconds * 1000d)), checked(gate * 100),
                    model.Source.Prefix.ModelKey, definition.AnimationSelector, motion.SourceSha256, model.Source.Sha256);
            }
        }
    }

    private sealed partial class Role
    {
        private (ushort Skill, long BeforeSend)? bossUnresolvedRecovery;
        private string? bossLastGateDiagnostic;

        internal BossCasterGate BossCommonCastGate(ClientSkillCatalog skills, ConcurrentQueue<BossNativeFrame> wire)
        {
            var own = wire.Where(frame => frame.Observer == Character.Id).ToArray();
            var accepted = own.Where(frame => IsAccepted(frame)).MaxBy(frame => frame.At);
            BossCasterGate gate;
            if (bossUnresolvedRecovery is not null)
                gate = new(false, "previous-paused-input-remains-unresolved", null, accepted, null, null, null);
            else if (accepted is null) gate = new(true, "no-prior-native-accepted-cast-in-this-connection", null, null, null, null, null);
            else gate = GateFor(accepted, own, skills);
            var diagnostic = $"{gate.Accepted?.At}/{gate.ReadyAfter}/{gate.Reason}";
            if (!gate.Ready && diagnostic != bossLastGateDiagnostic)
            {
                bossLastGateDiagnostic = diagnostic;
                Console.WriteLine("BOSS CAST GATE " + JsonSerializer.Serialize(new { Character.Id, Gate = gate,
                    Boundary = "Own-stream native accepted/preparation/action and current sourced timing. Requested send time and candidate-only skill cooldown do not prove global caster readiness." }));
            }
            return gate;
        }
        private static bool IsAccepted(BossNativeFrame frame)
            => frame.Opcode == SkillCastPackets.StartMessage && Convert.FromHexString(frame.Hex) is { Length: 14 } packet && packet[12] != 0;

        private BossCasterGate GateFor(BossNativeFrame accepted, BossNativeFrame[] own, ClientSkillCatalog skills)
        {
            var packet = Convert.FromHexString(accepted.Hex);
            var skillId = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
            var skill = skills.GetByClientId(skillId) ?? throw new InvalidDataException("Prior native accepted cast has no current definition.");
            var plan = sharedBossCastTiming.Value.Get(this, skill, accepted.At);
            var nativePreparation = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4));
            Require(nativePreparation <= short.MaxValue && nativePreparation * 100L == plan.PreparationMilliseconds,
                "Native accepted preparation disagrees with the current qualified timing; caster remains incomplete.");
            var later = own.Where(frame => frame.At >= accepted.At).ToArray();
            var action = later.FirstOrDefault(frame => PartyAction(Convert.FromHexString(frame.Hex)) is { } value
                && (value.Skill == skillId || value.Skill == BossExpectedExecutionSkill(skillId, accepted.At)));
            var cleared = later.FirstOrDefault(frame => frame.Opcode == SkillCastPackets.CancellationMessage
                && Convert.FromHexString(frame.Hex) is { Length: 9 } p
                && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == Character.Id
                && BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(6)) == skillId);
            if (!plan.Actionless && action is null && cleared is null)
                return new(false, "accepted-cast-awaits-actual-action-or-native-clear", null, accepted, null, null, plan);
            var gateEnd = checked(accepted.At + (long)Math.Ceiling((nativePreparation * 100d + plan.CastGateMilliseconds) * Stopwatch.Frequency / 1000d));
            if (action is not null)
                gateEnd = Math.Max(gateEnd, checked(action.At + (long)Math.Ceiling(Math.Max(plan.LastHitMilliseconds,
                    plan.EndMilliseconds) * Stopwatch.Frequency / 1000d)));
            gateEnd = checked(gateEnd + (long)Math.Ceiling(500d * Stopwatch.Frequency / 1000d));
            return new(Stopwatch.GetTimestamp() > gateEnd, "native-global-gate-and-complete-action-plus-local-guard",
                gateEnd, accepted, action, cleared, plan);
        }

        internal void BeginBossRecoveryInput(ushort skill) => bossUnresolvedRecovery = (skill, Stopwatch.GetTimestamp());

        internal async Task<BossRecoveryCapture> CompleteBossRecoveryWindow(PartyCastReceipt original, uint[] targets,
            ClientSkillCatalog skills, ConcurrentQueue<BossNativeFrame> wire, CancellationToken cancellation)
        {
            BossCasterGate? lastGate = null;
            var complete = false;
            var boundary = "incomplete-native-admission-or-action";
            var input = BossRecoveryInputIdentity(original);
            try
            {
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var own = wire.Where(frame => frame.Observer == Character.Id && frame.At >= original.RequestSentTimestamp).ToArray();
                    var starts = own.Where(frame => frame.Opcode == SkillCastPackets.StartMessage
                        && Convert.FromHexString(frame.Hex) is { Length: 14 } p
                        && (BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == input.Requested
                            || BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)) == input.Execution)).ToArray();
                    var rejected = starts.Any(frame => Convert.FromHexString(frame.Hex)[12] == 0)
                        || own.Any(frame => frame.Opcode == RequestFailurePackets.FailureMessage
                            && Convert.FromHexString(frame.Hex) is { Length: 10 } p
                            && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(2)) == original.RequestOpcode);
                    if (rejected) { bossUnresolvedRecovery = null; boundary = "actual-native-rejection-terminal"; break; }
                    var accepted = starts.Where(IsAccepted).ToArray();
                    Require(accepted.Length <= 1, "The paused input has multiple native admissions; no ambiguous cast completion is invented.");
                    if (accepted.Length == 1)
                    {
                        lastGate = GateFor(accepted[0], own, skills);
                        // GateFor already includes 500ms. Retain a total 1500ms
                        // local publication margin after actual action/end,
                        // rather than truncating from an earlier request send.
                        if (lastGate.ReadyAfter is { } ready && Stopwatch.GetTimestamp() > checked(ready + Stopwatch.Frequency))
                        { complete = true; bossUnresolvedRecovery = null; boundary = "actual-native-admission-and-full-action-observation"; break; }
                    }
                    await Task.Delay(25, cancellation);
                }
            }
            catch (Exception error) when (error is OperationCanceledException or InvalidDataException or InvalidOperationException)
            { boundary = "incomplete-retained-without-retry: " + error.Message; }
            var ended = Stopwatch.GetTimestamp();
            var receipt = CaptureBossRecoveryWindow(original, targets, wire, ended, !complete && bossUnresolvedRecovery is not null);
            Console.WriteLine("BOSS RECOVERY WINDOW " + JsonSerializer.Serialize(new { Character.Id, original.Skill,
                original.RequestHex, original.RequestSentTimestamp, InitialEnd = original.ObservationEndTimestamp, EndedAt = ended,
                InputIdentity = new { input.Requested, input.Execution }, Complete = complete, Gate = lastGate, Boundary = boundary,
                receipt.Accepted, receipt.Rejected, receipt.Actions, receipt.Failures, receipt.Cancellations,
                receipt.TargetHpDelta, receipt.ObservationMilliseconds, receipt.ObservationInterrupted,
                Policy = "Same one real input, current native admission/action-driven observation. Original input/frames and incomplete flag retained; no retry, fabricated source, healing or acceptance." }));
            return new(receipt, complete, boundary);
        }

        private PartyCastReceipt CaptureBossRecoveryWindow(PartyCastReceipt original, uint[] targets,
            ConcurrentQueue<BossNativeFrame> wire, long end, bool incomplete)
        {
            var frames = wire.Where(frame => frame.Observer == Character.Id && frame.At >= original.RequestSentTimestamp && frame.At <= end)
                .Select(frame => (frame.At, Packet: Convert.FromHexString(frame.Hex))).ToArray();
            double Ms(long at) => Stopwatch.GetElapsedTime(original.RequestSentTimestamp, at).TotalMilliseconds;
            var input = BossRecoveryInputIdentity(original);
            var starts = frames.Where(f => Id(f.Packet) == SkillCastPackets.StartMessage && f.Packet.Length == 14
                && (BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(2)) == input.Requested
                    || BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(2)) == input.Execution)).ToArray();
            var actions = frames.Select(f => PartyAction(f.Packet) is { } a ? new PartyActionFrame(Id(f.Packet), a.Cast, a.Skill, f.At, Ms(f.At)) : null)
                .OfType<PartyActionFrame>().Where(a => a.Skill == input.Execution || a.Skill == input.Requested).ToArray();
            var results = frames.Where(f => Id(f.Packet) == SkillResultPackets.Message && f.Packet.Length >= 20
                    && BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(8)) == Character.Id)
                .Select(f => new PartyResultFrame(BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(2)),
                    BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(4)),
                    BinaryPrimitives.ReadInt32LittleEndian(f.Packet.AsSpan(12)), BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(16)), Ms(f.At))).ToArray();
            var buffs = frames.Select(f => PartyBuff(f.Packet, Ms(f.At))).OfType<PartyBuffFrame>().ToArray();
            var effects = frames.Where(f => Id(f.Packet) == MeleeAttributeResultPackets.Message).Select(f =>
            { var r = MeleeAttributeResultPackets.Parse(f.Packet[2..]); return new PartyEffectResultFrame(r.SourceActorId, r.TargetActorId, r.Field40, r.AttributeKey, r.RawValues, r.Flags, Ms(f.At)); })
                .Where(r => r.Source == Character.Id).ToArray();
            var hp = frames.Where(f => Id(f.Packet) == ActorStatePackets.PropertyDeltaMessage && f.Packet.Length == 12
                    && (BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)) == Character.Id || targets.Contains(BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2))))
                    && BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(6)) == ActorStatePackets.CurrentHpProperty)
                .Select(f => new PartyHpFrame(BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)), ActorStatePackets.CurrentHpProperty, false,
                    BinaryPrimitives.ReadInt32LittleEndian(f.Packet.AsSpan(8)), Ms(f.At)))
                .Concat(frames.Where(f => Id(f.Packet) == MeleeAttributeResultPackets.Message).SelectMany(f =>
                { var r = MeleeAttributeResultPackets.Parse(f.Packet[2..]); return r.AttributeKey == ActorStatePackets.CurrentHpProperty
                    && (r.TargetActorId == Character.Id || targets.Contains(r.TargetActorId))
                    ? r.RawValues.Select(v => new PartyHpFrame(r.TargetActorId, r.AttributeKey, false, v, Ms(f.At))) : []; })).ToArray();
            var failures = frames.Where(f => Id(f.Packet) == RequestFailurePackets.FailureMessage && f.Packet.Length == 10
                    && BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)) == original.RequestOpcode)
                .Select(f => new PartyFailureFrame(BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(6)), Ms(f.At))).ToArray();
            var stops = frames.Where(f => Id(f.Packet) == SkillCastPackets.CancellationMessage && f.Packet.Length == 9
                    && BinaryPrimitives.ReadUInt32LittleEndian(f.Packet.AsSpan(2)) == Character.Id)
                .Select(f => new PartyStopFrame(BinaryPrimitives.ReadUInt16LittleEndian(f.Packet.AsSpan(6)), f.Packet[8], Ms(f.At))).ToArray();
            return original with { Accepted = starts.Any(f => f.Packet[12] != 0), Rejected = starts.Any(f => f.Packet[12] == 0) || failures.Length > 0,
                Actions = actions.Length, DamageResults = results.Count(r => r.Skill == original.Skill && targets.Contains(r.Target) && r.Value > 0
                    && (r.Flags & (SkillResultPackets.MissPresentation | SkillResultPackets.HealingPresentation)) == 0),
                Buffs = buffs.Count(b => b.Opcode == BuffPackets.AddMessage && b.Actor == Character.Id), Failures = failures.Length,
                Cancellations = stops.Count(s => (s.Skill == input.Execution || s.Skill == input.Requested) && s.Reason != 10),
                TargetHpDelta = hp.Where(h => !h.Absolute && targets.Contains(h.Actor)).Sum(h => h.Value), BloodAfter = Volatile.Read(ref whipBloodEnergy),
                ObservationEndTimestamp = end, ObservationMilliseconds = checked((int)Math.Ceiling(Ms(end))),
                ObservationInterrupted = original.ObservationInterrupted || incomplete, ActionFrames = actions, ResultFrames = results,
                EffectResults = effects, BuffFrames = buffs, HpFrames = hp, FailureFrames = failures, StopFrames = stops,
                WireDamage = frames.Select(f => WhipReadDamage(f.Packet, Ms(f.At))).OfType<WhipWireResult>().ToArray() };
        }

        private (ushort Requested, ushort Execution) BossRecoveryInputIdentity(PartyCastReceipt receipt)
        {
            var requested = BossRequestedInputSkill(receipt);
            Require(receipt.Character == Character.Id, "Native Boss receipt belongs to another owner.");
            // Only the immutable plan captured for this exact sent input can
            // authorize a different execution key. A newer planned choice or
            // an earlier admission of the same skill cannot supply it.
            var admissions = bossDerivedTimingAdmissions.Where(value => value.Requested == requested
                && value.Sent == receipt.RequestSentTimestamp).ToArray();
            Require(admissions.Length <= 1, "Native Boss input has ambiguous exact admission plans.");
            var execution = admissions.Length == 1 ? admissions[0].Execution : requested;
            Require(receipt.Skill == execution, "Native Boss receipt execution differs from its exact sent input plan.");
            return (requested, execution);
        }

        private static ushort BossRequestedInputSkill(PartyCastReceipt receipt)
        {
            var request = Convert.FromHexString(receipt.RequestHex);
            Require(request.Length >= 4 && Id(request) is CombatRequests.CenteredSkillMessage or CombatRequests.TargetedSkillMessage,
                "Native Boss skill receipt lost its exact original request identity.");
            return BinaryPrimitives.ReadUInt16LittleEndian(request.AsSpan(2));
        }
    }
}
