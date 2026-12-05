using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossPacingStep(string Phase, string Kind, uint Boss, int ExpectedPhase,
        int HpThreshold, long At, long BeforeHp, long AfterHp, uint MaximumHp, BossNativeFrame[] Proof,
        string Boundary)
    {
        public long? HpSnapshotObservedAt { get; init; }
        public long? PhaseProofNotBefore { get; init; }
    }

    private static async Task StopBossTeamDamage(IReadOnlyList<Role> roles)
    {
        // These are real owner inputs. Selection0 removes the shared summon
        // target, and ordinary mode2 stops pending ordinary slices. This does
        // not dispel committed DOTs or invent cancellation of effect graphs.
        await Task.WhenAll(roles.Select(async role =>
        {
            await role.SelectPartyTarget(0);
            await role.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build());
        }));
    }

    private static bool IsBossOrdinaryOutcome(BossNativeFrame frame, uint source, uint target)
    {
        if (frame.Opcode != OrdinaryMeleePackets.Message) return false;
        var result = ReadBossOrdinary(frame);
        return result.Source == source && result.Target == target && result.Amount >= 0
            && result.Animation == ushort.MaxValue && (result.Flags & HealingPackets.RecoveryFlag) == 0;
    }

    private static double BossNominalActionCycleWindow(SceneMonsterSkillProfile profile,
        IEnumerable<ushort> skills, double scheduleMilliseconds)
    {
        // A Miss is a completed real cast. Allow independent later selections
        // using sourced action/timer periods, without resetting any deadline
        // or promising that the AI will actually select four such casts.
        return skills.Distinct().Select(skill =>
        {
            var action = profile.Actions[skill];
            var tail = Math.Max(action.End.TotalMilliseconds,
                action.Hits.Select(hit => hit.TotalMilliseconds).DefaultIfEmpty(0).Max());
            return Math.Max(action.Cooldown.TotalMilliseconds + action.Preparation.TotalMilliseconds + tail,
                scheduleMilliseconds);
        }).DefaultIfEmpty(0).Max() * 4 + 5000;
    }

    private static async Task ObserveBossPhasesSerially(IReadOnlyList<Role> roles,
        ConcurrentQueue<BossNativeFrame> wire, uint boss, SceneMonsterSkillProfile profile, long encounterAt,
        int budgetSeconds, string phase, ConcurrentQueue<BossEngagement> engagements,
        ConcurrentQueue<BossPacingStep> pacing, Func<int, Task> pauseHealing, BossTacticalFormation formation)
    {
        var leader = roles[0];
        var players = roles.Select(role => checked((uint)role.Character.Id)).ToHashSet();
        var maximumPulses = int.TryParse(Environment.GetEnvironmentVariable("HXSY_BOSS_PHASE_MAX_PULSES"), out var configuredPulses)
            ? configuredPulses : 128;
        Require(maximumPulses is >= 16 and <= 256, "Boss phase discovery input bound must be16..256.");
        var started = Stopwatch.GetTimestamp();
        var active = profile.Phases.Select((value, index) => (Definition: value, Index: index))
            .Where(value => value.Definition.BattleSkillId != 0 || value.Definition.TimedSkills.Count != 0
                || value.Definition.StageEffectId != 0).ToArray();
        var pulses = 0;
        var phaseStarts = new Dictionary<int, long>();
        if (active.Length > 0) phaseStarts[active[0].Index] = encounterAt;
        await StopBossTeamDamage(roles);
        try
        {
            foreach (var expected in active)
            {
                formation.SelectPhase(expected.Index, phaseStarts.GetValueOrDefault(expected.Index, long.MaxValue));
                var priorSkills = profile.Phases.Take(expected.Index)
                    .SelectMany(value => value.TimedSkills.Append(value.BattleSkillId)).ToHashSet();
                var distinctSkills = expected.Definition.TimedSkills.Append(expected.Definition.BattleSkillId)
                    .Where(skill => skill != 0 && !priorSkills.Contains(skill)).ToHashSet();
                Require(distinctSkills.Count > 0 || expected.Definition.StageEffectId != 0,
                    "Current Boss phase has no unique native action or stage Buff to observe; a threshold alone cannot pass: " + expected.Index);
                var requiredSkills = expected.Definition.TimedSkills.Append(expected.Definition.BattleSkillId)
                    .Where(skill => skill != 0).ToHashSet();
                BossNativeFrame[] Proof()
                {
                    var boundary = phaseStarts.GetValueOrDefault(expected.Index, long.MaxValue);
                    var after = wire.Where(frame => frame.At >= boundary).ToArray();
                    var preparations = after.Where(frame => players.Contains(checked((uint)frame.Observer))
                        && frame.Opcode == MonsterSkillEventPackets.PreparationMessage
                        && Convert.FromHexString(frame.Hex) is { Length: >= 26 } packet
                        && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)) == boss
                        && requiredSkills.Contains(BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)))).ToArray();
                    return ObserveBossActionFrames(after, boss, players).Where(frame =>
                        {
                            var skill = BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6));
                            if (!requiredSkills.Contains(skill)) return false;
                            if (!priorSkills.Contains(skill)) return true;
                            // An older phase can select a shared timed skill
                            // before crossing HP, then publish its action later.
                            // Its new-phase proof also needs an actual new-phase
                            // preparation, paired only by sourced finite timing.
                            return preparations.Any(prepared => prepared.Observer == frame.Observer && prepared.At <= frame.At
                                && BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(prepared.Hex).AsSpan(2)) == skill
                                && Stopwatch.GetElapsedTime(prepared.At, frame.At).TotalMilliseconds
                                    <= profile.Actions[skill].Preparation.TotalMilliseconds + 500);
                        })
                        .Concat(preparations)
                        .Concat(after.Where(frame => frame.Observer == leader.Character.Id && expected.Definition.StageEffectId != 0
                            && frame.Opcode == BuffPackets.AddMessage && Convert.FromHexString(frame.Hex) is { Length: >= 10 } packet
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == boss
                            && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(6)) == expected.Definition.StageEffectId)).ToArray();
                }
                bool Complete(BossNativeFrame[] frames)
                {
                    var actions = frames.Where(frame => frame.Opcode == MonsterSkillEventPackets.ActionMessage)
                        .Select(frame => BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6))).ToHashSet();
                    var stage = expected.Definition.StageEffectId == 0 || frames.Any(frame => frame.Opcode == BuffPackets.AddMessage);
                    return requiredSkills.All(actions.Contains) && stage
                        && (distinctSkills.Any(actions.Contains) || expected.Definition.StageEffectId != 0 && stage);
                }
                void RecordPhaseCrossing(BossNativeActor before, BossNativeActor after, long afterObservedAt,
                    IEnumerable<BossNativeFrame> observedFrames, string kind, string origin)
                {
                    var threshold = expected.Definition.HpThreshold;
                    var negativeHp = observedFrames.Where(frame => frame.Observer == leader.Character.Id
                            && frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                        .Where(frame => NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss) < 0)
                        .OrderBy(frame => frame.At).ToArray();
                    Require(negativeHp.Length > 0 && after.Maximum > 0 && after.Maximum == before.Maximum
                        && after.Hp > 0 && before.Hp * 100L > (long)after.Maximum * threshold
                        && after.Hp * 100L <= (long)after.Maximum * threshold
                        && CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * before.Hp / before.Maximum) < expected.Index
                        && CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * after.Hp / after.Maximum) == expected.Index,
                        "A real phase crossing lacks exact own-view negative Boss HP, compatible same-Max before/after snapshots or the exact expected phase; no skipped-phase/static/sent-time proof is substituted.");
                    // The native cache is updated before its raw HP frame is
                    // enqueued. Fence after both observed facts, regardless of
                    // whether a real ordinary input or existing DOT crossed.
                    var notBefore = checked(Math.Max(negativeHp[^1].At, afterObservedAt) + 1);
                    Require(phaseStarts.TryAdd(expected.Index, notBefore),
                        "A phase already owns a different native HP boundary; ambiguous crossing remains incomplete.");
                    pacing.Enqueue(new(phase, kind, boss, expected.Index, threshold, negativeHp[^1].At,
                        before.Hp, after.Hp, after.Maximum, negativeHp,
                        origin + " Own leader stream only: exact Boss S53742/key0 or parsed S45144 HP negative values, unchanged maximum, before strictly above and after at/below this threshold and exactly this phase. Future actions/stage Buffs must arrive after both the below-threshold snapshot and every captured negativeHP frame. No unique damage source or first-crossing instant is inferred.")
                    { HpSnapshotObservedAt = afterObservedAt, PhaseProofNotBefore = notBefore });
                }
                var proof = Proof();
                while (!Complete(proof) || !formation.PhaseAreaEvidenceComplete())
                {
                    Require(Stopwatch.GetElapsedTime(started).TotalSeconds < budgetSeconds,
                        "Serial real Boss mechanism observation exceeded its bounded total budget; no missing phase was accepted.");
                    var current = leader.bossNativeActors[boss];
                    var currentObservedAt = Stopwatch.GetTimestamp();
                    Require(current.Hp > 0 && (current.Flags & BiologyDeathPackets.DeadActorFlag) == 0,
                        "Actual Boss died during controlled phase discovery before all phase actions/Buffs were observed; no HP was changed to repair coverage.");
                    Require(roles.All(role => role.BossOwnHp > 0),
                        "A real member died during the damage pause; no in-battle GM heal or god input was used.");
                    var beforeStoppedWork = current;
                    var beforeStoppedWorkObservedAt = currentObservedAt;
                    await formation.Refresh(phase + "/phase" + expected.Index + "/real-formation");
                    // A full sourced ordinary interval can make phase discovery
                    // last minutes. Keep the same real team alive through its
                    // registered recovery, with all damage orders stopped.
                    //60% is this test's explicit local tactic, not a combat rule.
                    if (roles.Any(role => role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } health
                        && health.Hp * 5 < health.Maximum * 3))
                    {
                        await StopBossTeamDamage(roles);
                        var remaining = (int)Math.Floor(budgetSeconds * 1000d - Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                        Require(remaining > 0, "No phase budget remains for real tactical healing; missing phase proof stays incomplete.");
                        await pauseHealing(remaining);
                        proof = Proof();
                        if (Complete(proof) && formation.PhaseAreaEvidenceComplete()) break;
                        current = leader.bossNativeActors[boss];
                        Require(current.Hp > 0 && roles.All(role => role.BossOwnHp > 0),
                            "A real actor died during tactical healing; no success or HP repair is inferred.");
                    }
                    // Refresh/healing and the ordinary clock can consume real
                    // DOT time. Never keep the pre-await HP as the next input's
                    // before snapshot or silently accept an unproven crossing.
                    current = leader.bossNativeActors[boss];
                    currentObservedAt = Stopwatch.GetTimestamp();
                    var actualPhase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * current.Hp / current.Maximum);
                    if (actualPhase > expected.Index)
                    {
                        pacing.Enqueue(new(phase, "phase-skipped-before-proof", boss, expected.Index, expected.Definition.HpThreshold,
                            Stopwatch.GetTimestamp(), current.Hp, current.Hp, current.Maximum, [],
                            "Actual native HP already selected a later phase while this phase had no unique action/Buff. Existing DOT and one-cut overshoot remain real failures; no static threshold pass."));
                        throw new InvalidOperationException("Real one-cut or existing periodic damage skipped a Boss phase before observable mechanism proof.");
                    }
                    if (actualPhase == expected.Index && !phaseStarts.ContainsKey(expected.Index))
                    {
                        RecordPhaseCrossing(beforeStoppedWork, current, currentObservedAt,
                            wire.Where(frame => frame.At >= beforeStoppedWorkObservedAt && frame.At <= currentObservedAt),
                            "native-hp-stopped-wait-crossing-phase-boundary", "Existing committed health changed while actual tactical/recovery work waited; no ordinary input or pulse was sent.");
                        formation.SelectPhase(expected.Index, phaseStarts[expected.Index]);
                        proof = Proof();
                        continue;
                    }
                    if (actualPhase == expected.Index)
                    {
                        await StopBossTeamDamage(roles);
                        var paused = Stopwatch.GetTimestamp();
                        var longestCooldown = profile.Actions.Values.Select(action => action.Cooldown + action.End)
                            .DefaultIfEmpty(TimeSpan.FromSeconds(10)).Max().TotalMilliseconds;
                        // A real multi-victim cast may legitimately Miss one
                        // member. Preserve that result and allow a bounded four
                        // nominal sourced cycles for new, independent casts;
                        // neither a new preparation nor a Miss resets this
                        // original pause deadline or the whole300s budget.
                        // Include the phase timer and retain the finite cap:
                        // this does not guarantee four actual AI selections.
                        var areaCycles = BossNominalActionCycleWindow(profile, formation.RequiredAreas(),
                            expected.Definition.TimingSeconds * 1000d);
                        var window = Math.Clamp(Math.Max(longestCooldown + 3000,
                            Math.Max(expected.Definition.TimingSeconds * 1000d + 5000, areaCycles)), 15000, 90000);
                        var originalDeadline = checked(paused + (long)Math.Ceiling(window * Stopwatch.Frequency / 1000d));
                        long CompleteStartedActionDeadline()
                        {
                            // Only actions already started within the original
                            // window receive their sourced full End+500ms. Later
                            // random casts cannot keep extending this pause.
                            return ObserveBossActionFrames(wire.ToArray(), boss, players)
                                .Where(frame => frame.At >= paused && frame.At <= originalDeadline)
                                .Select(frame => (Frame: frame, Skill: BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(frame.Hex).AsSpan(6))))
                                .Where(value => requiredSkills.Contains(value.Skill))
                                .Select(value => checked(value.Frame.At + (long)Math.Ceiling(
                                    (profile.Actions[value.Skill].End.TotalMilliseconds + 500) * Stopwatch.Frequency / 1000d)))
                                .Append(originalDeadline).Max();
                        }
                        pacing.Enqueue(new(phase, "damage-paused-await-real-phase-action-or-buff", boss, expected.Index,
                            expected.Definition.HpThreshold, paused, current.Hp, current.Hp, current.Maximum, [],
                            "All five owners sent selection0 plus ordinary mode2. No new damage input until proof. Committed DOT can still tick; reaching this HP threshold is not proof. "
                            + $"Fixed initial pause window={window:F1}ms; sourced area cycle budget={areaCycles:F1}ms. Later casts/Misses never reset its deadline or the original whole-encounter budget."));
                        while (!Complete(proof = Proof()) || !formation.PhaseAreaEvidenceComplete())
                        {
                            var observed = leader.bossNativeActors[boss];
                            if (observed.Hp <= 0 || CandidateMonsterSkillSchedule.SelectPhase(profile.Phases,
                                100f * observed.Hp / observed.Maximum) > expected.Index)
                                throw new InvalidOperationException("Existing committed damage advanced or killed the actual Boss during the mechanism pause before the expected action/Buff.");
                            Require(roles.All(role => role.BossOwnHp > 0), "Actual team member died while waiting for a Boss phase mechanism.");
                            var deadline = CompleteStartedActionDeadline();
                            Require(Stopwatch.GetTimestamp() < deadline
                                && Stopwatch.GetElapsedTime(started).TotalSeconds < budgetSeconds,
                                "Paused Boss phase action/Buff or two-victim HP proof remained incomplete within the fixed sourced timing window.");
                            var remaining = Math.Min(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds,
                                budgetSeconds * 1000d - Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                            await pauseHealing(Math.Max(1, (int)remaining));
                            await Task.Delay(25);
                        }
                        break;
                    }

                    await WaitBossOrdinaryReady(leader, wire, boss, started, budgetSeconds, phase + "/serial-phase" + expected.Index);
                    var beforeGuard = current;
                    var beforeGuardObservedAt = currentObservedAt;
                    long before = 0, sent = 0; var waitingCrossed = false;
                    var request = new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build();
                    try
                    {
                        await formation.SendOrdinaryInput(leader, phase + "/serial-phase" + expected.Index + "/gated-send", async () =>
                        {
                            Require(Stopwatch.GetElapsedTime(started).TotalSeconds < budgetSeconds
                                && roles.All(role => role.BossOwnHp > 0), "The original phase budget or a real owner ended before gated ordinary send.");
                            var observed = leader.bossNativeActors[boss];
                            var observedAt = Stopwatch.GetTimestamp();
                            var observedPhase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * observed.Hp / observed.Maximum);
                            Require(observed.Hp > 0 && observedPhase <= expected.Index,
                                "Existing committed health skipped the expected phase or killed the Boss during the ordinary gate; no late pulse is sent.");
                            if (observedPhase == expected.Index)
                            {
                                RecordPhaseCrossing(beforeGuard, observed, observedAt,
                                    wire.Where(frame => frame.At >= beforeGuardObservedAt && frame.At <= observedAt),
                                    "native-hp-ordinary-gate-wait-crossing-phase-boundary",
                                    "Existing committed health crossed during ordinary readiness/hazard/recovery wait. No ordinary request was sent and no pulse is counted.");
                                waitingCrossed = true;
                                return;
                            }
                            Require(pulses < maximumPulses, $"Serial phase discovery reached{maximumPulses} actual single-cut inputs without complete phase proof.");
                            current = observed;
                            actualPhase = observedPhase;
                            before = current.Hp;
                            sent = Stopwatch.GetTimestamp();
                            pulses++;
                            await leader.PartyWire.Send(request);
                        }, pauseHealing);
                        Require(sent != 0 || waitingCrossed, "The ordinary phase gate returned without input or a strict real waiting crossing.");
                        if (sent != 0)
                            await WaitBossOrdinaryFirstOutcome(leader, wire, boss, sent, 10000,
                                () => Stopwatch.GetElapsedTime(started).TotalSeconds < budgetSeconds);
                    }
                    finally
                    {
                        try { await StopBossTeamDamage(roles); }
                        finally { formation.EndOrdinaryInput(leader); }
                    }
                    if (waitingCrossed)
                    {
                        formation.SelectPhase(expected.Index, phaseStarts[expected.Index]);
                        proof = Proof();
                        continue;
                    }
                    var ended = Stopwatch.GetTimestamp();
                    var pulseFrames = wire.Where(frame => frame.Observer == leader.Character.Id && frame.At >= sent && frame.At <= ended).ToArray();
                    var ordinary = pulseFrames.Where(frame => IsBossOrdinaryDamage(frame, checked((uint)leader.Character.Id), boss))
                        .Select(ReadBossOrdinary).ToArray();
                    var hpLoss = pulseFrames.Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                        .Sum(frame => Math.Min(0, NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss)));
                    engagements.Enqueue(new(leader.Character.Id, boss, sent, Convert.ToHexString(request), ordinary, hpLoss,
                        "One serialized real C31053 input; stop after the first own-source native outcome, including a real Miss. Positive results/HP are not fabricated on Miss. No skill retry receipt or GM damage operation."));
                    var after = leader.bossNativeActors[boss];
                    var afterObservedAt = Stopwatch.GetTimestamp();
                    var afterPhase = CandidateMonsterSkillSchedule.SelectPhase(profile.Phases, 100f * after.Hp / after.Maximum);
                    if (actualPhase < expected.Index && afterPhase >= expected.Index)
                    {
                        RecordPhaseCrossing(current, after, afterObservedAt, pulseFrames,
                            "native-hp-post-crossing-phase-boundary", "A real ordinary input and any already-committed health inside its original observation window are retained without attributing anonymous HP exclusively to that input.");
                    }
                    formation.SelectPhase(expected.Index, phaseStarts.GetValueOrDefault(expected.Index, long.MaxValue));
                    pacing.Enqueue(new(phase, ordinary.Length > 0 ? "one-real-ordinary-cut-then-stop" : "real-miss-then-stop",
                        boss, expected.Index, expected.Definition.HpThreshold, sent, before, after.Hp, after.Maximum,
                        pulseFrames.Where(frame => frame.Opcode is OrdinaryMeleePackets.Message
                            or ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message).ToArray(),
                        "No concurrent player rotation in phase discovery. The next input is a separate recorded real input. In-flight/periodic HP beyond this cut is preserved, not undone."));
                    proof = Proof();
                }
                var qualified = leader.bossNativeActors[boss];
                pacing.Enqueue(new(phase, "unique-native-phase-mechanism-observed", boss, expected.Index,
                    expected.Definition.HpThreshold, Stopwatch.GetTimestamp(), qualified.Hp, qualified.Hp, qualified.Maximum,
                    proof, "All current-phase battle/timed actions AND nonzero stage Buff are required after this phase's conservative native-HP/snapshot boundary, plus a unique action/Buff identity. The initial phase starts at the actual encounter boundary. Native threshold alone never passes; request-send time and earlier phase/encounter/round frames are excluded."));
            }
            var final = leader.bossNativeActors[boss];
            formation.CompletePhases();
            await formation.Refresh(phase + "/all-area-proofs-real-safe-withdrawal");
            pacing.Enqueue(new(phase, "all-phase-proofs-release-concurrent-stability-rotation", boss, -1, 0,
                Stopwatch.GetTimestamp(), final.Hp, final.Hp, final.Maximum, [],
                "The five-player concurrent rotation starts only after this encounter's own native phase proofs. Each profession and each exact pet still needs separate contribution evidence."));
        }
        finally { await StopBossTeamDamage(roles); }
    }
}
