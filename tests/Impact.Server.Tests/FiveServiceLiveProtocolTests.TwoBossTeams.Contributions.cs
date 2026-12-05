using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private sealed record BossContributionStep(long Character, uint Pet, uint Boss, string Kind, int Attempt,
        long SentAt, long EndedAt, long BeforeBossHp, long AfterBossHp, bool ContributionEstablished,
        BossNativeFrame[] Proof, string Boundary)
    {
        public BossEidolonAction? ActualPetAction { get; init; }
        public double? CurrentActionEndMilliseconds { get; init; }
        public double? CurrentCooldownMilliseconds { get; init; }
        public long? PriorCastNotBefore { get; init; }
        public BossNativeFrame[]? CurrentCastOutcomeFrames { get; init; }
    }

    private static async Task EstablishBossContributionsSerially(IReadOnlyList<Role> roles,
        BossEidolonBinding[] bindings, ConcurrentQueue<BossNativeFrame> wire, uint boss, long encounterAt,
        long combatStartedAt, int budgetSeconds, string phase, ConcurrentQueue<BossEngagement> engagements,
        ConcurrentQueue<BossContributionStep> steps, Func<int, Task> pauseHealing,
        Func<Role, int, Task> contributionHealing, BossTacticalFormation formation)
    {
        var leader = roles[0];
        var players = roles.Select(role => checked((uint)role.Character.Id)).ToHashSet();
        Task? activeRecovery = null;
        int Remaining() => Math.Max(0, (int)(budgetSeconds * 1000d - Stopwatch.GetElapsedTime(combatStartedAt).TotalMilliseconds));
        async Task RecoverWhileStopped()
        {
            Check();
            // Only between stopped ordinary/pet inputs. Keep rechecking the
            // existing65percent tactic through real cooldown waits: one poll
            // with no ready healer is not completed recovery or permission to
            // leave a critically wounded front exposed to another contribution.
            while (roles.Any(role => role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } hp
                    && hp.Hp * 100d / hp.Maximum < 65))
            {
                await pauseHealing(Math.Min(10000, Remaining()));
                Check();
                await Task.Delay(25);
            }
            Check();
        }
        void Check()
        {
            formation.ThrowIfAvoidanceFaulted();
            Require(Remaining() > 0, "Serial member/pet contribution establishment exhausted the same real encounter budget.");
            Require(roles.All(role => role.BossOwnHp > 0), "A real member died during serial contribution establishment; no GM health repair.");
            Require(leader.bossNativeActors.TryGetValue(boss, out var actor) && actor.Hp > 0
                && actor.RemovedAt is null && (actor.Flags & BiologyDeathPackets.DeadActorFlag) == 0,
                "Actual Boss died before all five members/pets contributed. Missing members/pets remain unobserved for this encounter.");
        }
        BossNativeFrame[] Own(Role role, long from) => wire.Where(frame => frame.Observer == role.Character.Id && frame.At >= from).ToArray();
        bool MemberEstablished(Role role)
        {
            var own = Own(role, encounterAt);
            return own.Any(frame => IsBossOrdinaryDamage(frame, checked((uint)role.Character.Id), boss)
                    || frame.Opcode == SkillResultPackets.Message && WhipReadDamage(Convert.FromHexString(frame.Hex)) is { } result
                        && result.Source == role.Character.Id && result.Target == boss && IsPositiveBossPetDamage(result))
                && own.Any(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message
                    && NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss) < 0);
        }
        bool PetEstablished(BossEidolonBinding binding)
        {
            var all = wire.ToArray();
            return ObserveBossEidolons([binding], all.Where(frame => frame.At >= encounterAt).ToArray(), all, boss, players)
                .Single().ActualActionAndDamageWithHpObserved;
        }
        BossNativeFrame[] Proof(Role role, long from, long to) => Own(role, from).Where(frame => frame.At <= to
            && frame.Opcode is OrdinaryMeleePackets.Message or MonsterSkillEventPackets.ActionMessage or SkillResultPackets.Message
                or ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message).ToArray();
        async Task PumpRecovery(Role protectedOwner, int remaining)
        {
            if (activeRecovery is { IsCompleted: true })
            {
                await activeRecovery;
                activeRecovery = null;
            }
            if (activeRecovery is null && remaining > 0 && roles.Any(role => role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } hp
                    && hp.Hp * 100d / hp.Maximum < 65))
                // This task is not awaited here. A full healer observation
                // must not delay detecting/stopping the original first cut.
                activeRecovery = contributionHealing(protectedOwner, Math.Min(10000, Math.Min(remaining, Remaining())));
        }
        async Task FinishRecovery()
        {
            if (activeRecovery is not { } pending) return;
            activeRecovery = null;
            await pending;
        }
        async Task StopContribution(Role role, bool ordinary = false)
        {
            try
            {
                // Stop only this original owner immediately. An independent
                // healer may still be observing its one real friendly action.
                await role.SelectPartyTarget(0);
                await role.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build());
            }
            finally
            {
                if (ordinary) formation.EndOrdinaryInput(role);
                try { await FinishRecovery(); }
                finally { await StopBossTeamDamage(roles); }
            }
        }
        async Task WaitFirst(Func<bool> ready, Role protectedOwner, long sent, string error)
        {
            while (!ready())
            {
                Check();
                var remaining = (int)Math.Floor(20000 - Stopwatch.GetElapsedTime(sent).TotalMilliseconds);
                Require(remaining > 0, error);
                await PumpRecovery(protectedOwner, remaining);
                await Task.Delay(10);
            }
        }
        async Task ObserveWhileRecovering(Task observation, Role protectedOwner, long? sent = null)
        {
            // The existing ordinary helper retains its own rejection, exact
            // source, clock and first-outcome gates. No new input or retry is
            // substituted while the other owner may heal independently.
            try
            {
                while (!observation.IsCompleted)
                {
                    Check();
                    var remaining = sent is { } at ? (int)Math.Floor(20000 - Stopwatch.GetElapsedTime(at).TotalMilliseconds) : Remaining();
                    Require(remaining > 0, "The original ordinary observation/contribution deadline expired during independent recovery.");
                    await PumpRecovery(protectedOwner, remaining);
                    await Task.Delay(10);
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // A different member may die while the existing ordinary
                // helper still awaits its own source. Stop this original
                // source immediately, then retain both failures if its bounded
                // original observation also ends unsuccessfully.
                try { await StopContribution(protectedOwner, ordinary: true); }
                catch (Exception stopping) when (stopping is not OutOfMemoryException)
                { throw new AggregateException(error, stopping); }
                try { await observation; }
                catch (Exception original) when (original is not OutOfMemoryException)
                { throw new AggregateException(error, original); }
                throw;
            }
            await observation;
        }
        BossEidolonAction[] PetActions(Role role, BossEidolonBinding binding)
            => Own(role, binding.Birth.At).Where(frame => frame.Opcode == MonsterSkillEventPackets.ActionMessage)
                .Select(ReadBossEidolonAction).Where(action => action.Source == binding.Native.Actor)
                .DistinctBy(action => action.Cast).OrderBy(action => action.At).ToArray();
        BossEidolonSkill PetTiming(BossEidolonBinding binding, BossEidolonAction action)
        {
            var timing = binding.Plan.Skills.SingleOrDefault(skill => skill.Skill == action.Skill)
                ?? throw new InvalidDataException("Actual bound pet action has no exact current skill timing; no guessed cooldown is used.");
            Require(double.IsFinite(timing.EndMilliseconds) && timing.EndMilliseconds > 0
                && double.IsFinite(timing.CooldownMilliseconds) && timing.CooldownMilliseconds >= 0
                && timing.HitMilliseconds.Length > 0
                && timing.HitMilliseconds.All(hit => double.IsFinite(hit) && hit >= 0 && hit <= timing.EndMilliseconds),
                "Independent pet casts require the complete finite current expanded-hit/end/cooldown timeline.");
            return timing;
        }
        async Task WaitPriorPetCast(Role role, BossEidolonBinding binding)
        {
            var waitingAt = Stopwatch.GetTimestamp();
            var before = leader.bossNativeActors[boss].Hp;
            var waited = false;
            while (true)
            {
                var prior = PetActions(role, binding).LastOrDefault();
                if (prior is null) return;
                var timing = PetTiming(binding, prior);
                var fullMilliseconds = Math.Max(timing.CooldownMilliseconds,
                    Math.Max(timing.EndMilliseconds, timing.HitMilliseconds.DefaultIfEmpty(0).Max())) + 500;
                var notBefore = checked(prior.At + (long)Math.Ceiling(fullMilliseconds * Stopwatch.Frequency / 1000d));
                if (Stopwatch.GetTimestamp() > notBefore)
                {
                    if (waited)
                        steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "pet-prior-cast-complete-cooldown-wait", 0,
                            waitingAt, Stopwatch.GetTimestamp(), before, leader.bossNativeActors[boss].Hp, PetEstablished(binding),
                            Proof(role, waitingAt, Stopwatch.GetTimestamp()),
                            "No selection was sent during this wait. Previous own-source native cast and its current full expanded hit/end/cooldown plus500ms local guard must finish before another independent selection. Old in-flight outcomes remain original-cast evidence; this wait is not another attempt or a native cooldown receipt.")
                        { ActualPetAction = prior, CurrentActionEndMilliseconds = timing.EndMilliseconds,
                            CurrentCooldownMilliseconds = timing.CooldownMilliseconds, PriorCastNotBefore = notBefore });
                    return;
                }
                if (leader.bossNativeActors[boss].Hp <= 0 && PetEstablished(binding)) return;
                Check();
                waited = true;
                await RecoverWhileStopped();
                await Task.Delay(25);
            }
        }
        await StopBossTeamDamage(roles);
        try
        {
            foreach (var role in roles)
            {
                Check();
                var binding = bindings.Single(value => value.Plan.Character == role.Character.Id);
                if (MemberEstablished(role))
                    steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "same-encounter-member-proof-already-present", 0,
                        encounterAt, Stopwatch.GetTimestamp(), leader.bossNativeActors[boss].Hp, leader.bossNativeActors[boss].Hp, true, [],
                        "Only this encounter's exact own-source positive result and own-view Boss HP evidence is reused, never another Boss/round."));
                for (var attempt = 1; attempt <= 3 && !MemberEstablished(role); attempt++)
                {
                    Check();
                    await RecoverWhileStopped();
                    await formation.EnterContribution(role, phase + "/member-real-approach");
                    Check();
                    await ObserveWhileRecovering(WaitBossOrdinaryReady(role, wire, boss, combatStartedAt, budgetSeconds,
                        phase + "/member-contribution"), role);
                    // No original input has been sent. Finish this independent
                    // healer before the gate's own stopped/hazard recovery can
                    // select another action for that same healer.
                    await FinishRecovery();
                    long before = 0, sent = 0;
                    var request = new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build();
                    try
                    {
                        await formation.SendOrdinaryInput(role, phase + "/member-gated-ordinary-send", async () =>
                        {
                            Check();
                            before = leader.bossNativeActors[boss].Hp;
                            sent = Stopwatch.GetTimestamp();
                            await role.PartyWire.Send(request);
                        }, pauseHealing);
                        Require(sent != 0, "The ordinary send gate returned without the original native input.");
                        await ObserveWhileRecovering(WaitBossOrdinaryFirstOutcome(role, wire, boss, sent, 20000, () => Remaining() > 0), role, sent);
                    }
                    finally
                    {
                        var ended = Stopwatch.GetTimestamp();
                        await StopContribution(role, ordinary: true);
                        if (sent != 0)
                        {
                            var proof = Proof(role, sent, ended);
                            var hits = proof.Where(frame => IsBossOrdinaryDamage(frame, checked((uint)role.Character.Id), boss))
                                .Select(ReadBossOrdinary).ToArray();
                            var hp = proof.Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                                .Sum(frame => Math.Min(0, NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss)));
                            engagements.Enqueue(new(role.Character.Id, boss, sent, Convert.ToHexString(request), hits, hp,
                                "One real serial ordinary input sent inside the hazard/movement gate. Actual beforeHP and20s origin are captured immediately before this send. Its owner is stopped at first native outcome before movement protection is released; independent recovery is then drained. A real Miss/rejection is unchanged, never automatically retried."));
                            steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "member-single-ordinary-outcome-stop", attempt,
                                sent, ended, before, leader.bossNativeActors[boss].Hp, MemberEstablished(role), proof,
                                "No pet selection or skill burst during this member's ordinary pulse; all five ordinary attacks and selections are stopped afterward."));
                        }
                        else
                            steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "member-ordinary-local-gate-no-input", 0,
                                0, ended, leader.bossNativeActors[boss].Hp, leader.bossNativeActors[boss].Hp, false, [],
                                "No original ordinary request was sent. SentAt0 is a local gate diagnostic, not an actual attempt, engagement, accepted input or source/HP proof; the original exception is preserved without automatic retry."));
                        await formation.LeaveContribution(phase + "/member-real-safe-return");
                    }
                }
                Require(MemberEstablished(role), "Three actual serial ordinary inputs did not establish this member's positive damage/HP contribution; genuine misses are not promoted to damage.");

                for (var attempt = 1; attempt <= 3 && !PetEstablished(binding); attempt++)
                {
                    Check();
                    await WaitPriorPetCast(role, binding);
                    // A committed later cut from the preceding cast can be a
                    // genuine contribution while selection0 is already active.
                    // Keep that proof, without manufacturing another new cast.
                    if (PetEstablished(binding)) break;
                    Check();
                    await RecoverWhileStopped();
                    await formation.EnterContribution(role, phase + "/pet-owner-real-approach");
                    Require(role.eidolonNativeActors.TryGetValue(binding.Native.Actor, out var actual)
                        && actual.Owner == role.Character.Id && actual.Picture == binding.Native.Picture && actual.Hp > 0,
                        "The original exact owner-bound pet is no longer alive; no replacement actor is credited.");
                    var before = leader.bossNativeActors[boss].Hp;
                    var priorCasts = PetActions(role, binding).Select(action => action.Cast).ToHashSet();
                    var sent = Stopwatch.GetTimestamp();
                    BossEidolonAction? actualAction = null;
                    BossEidolonSkill? actualTiming = null;
                    BossNativeFrame[] CurrentCastOutcomes()
                    {
                        var action = actualAction;
                        var timing = actualTiming;
                        if (action is null || timing is null) return [];
                        var next = PetActions(role, binding).FirstOrDefault(candidate => candidate.Skill == action.Skill
                            && candidate.Cast != action.Cast && candidate.At > action.At);
                        return Own(role, action.At).Where(frame => frame.Opcode == SkillResultPackets.Message
                                && (next is null || frame.At < next.At)
                                && WhipReadDamage(Convert.FromHexString(frame.Hex)) is { } result
                                && result.Source == binding.Native.Actor && result.Target == boss && result.Skill == action.Skill)
                            .Where(frame => Stopwatch.GetElapsedTime(action.At, frame.At).TotalMilliseconds <= timing.EndMilliseconds + 500
                                && timing.HitMilliseconds.Any(hit => Math.Abs(Stopwatch.GetElapsedTime(action.At, frame.At).TotalMilliseconds - hit) <= 500))
                            .ToArray();
                    }
                    try
                    {
                        // Selection is an actual owner input. It does not cast
                        // a player skill or modify pet damage/CD/AI choice.
                        await role.SelectPartyTarget(boss);
                        await WaitFirst(() =>
                        {
                            actualAction = PetActions(role, binding).FirstOrDefault(action => action.At >= sent && !priorCasts.Contains(action.Cast));
                            return actualAction is not null;
                        }, role, sent, "One real pet selection produced no new exact-source native cast within20s; old in-flight results are not another attempt.");
                        actualTiming = PetTiming(binding, actualAction!);
                        await WaitFirst(() => CurrentCastOutcomes().Length > 0, role, sent,
                            "The new actual pet cast produced no matching source/skill/hit-window outcome within20s; old-cast or unrelated results do not finish it.");
                    }
                    finally
                    {
                        var ended = Stopwatch.GetTimestamp();
                        var establishedAtOutcome = PetEstablished(binding);
                        var outcomeFrames = CurrentCastOutcomes().Where(frame => frame.At <= ended).ToArray();
                        await StopContribution(role);
                        steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "pet-independent-cast-first-outcome-stop", attempt,
                            sent, ended, before, leader.bossNativeActors[boss].Hp, establishedAtOutcome, Proof(role, sent, ended),
                            "At most3 real independent casts, requiring a new own-source S47988 castID after this selection and its same-skill S8941 inside current sourced hit/end windows (+/-500ms local wire guard), truncated at the next same-skill action. S8941 has no castID; this is explicit timing correlation, not a reconstructed packet field. Independent recovery excludes this owner and never stops its selection. At first outcome only this owner is stopped; proof ends before draining the healer's original bounded action. A real Miss/utility remains unchanged. Before another selection the preceding full end/cooldown must finish; old in-flight positive damage/HP may still establish the original encounter contribution. All exact original-pet/action/positive-Boss-result/actual-HP gates remain mandatory.")
                        { ActualPetAction = actualAction, CurrentActionEndMilliseconds = actualTiming?.EndMilliseconds,
                            CurrentCooldownMilliseconds = actualTiming?.CooldownMilliseconds, CurrentCastOutcomeFrames = outcomeFrames });
                        await formation.LeaveContribution(phase + "/pet-owner-real-safe-return");
                    }
                }
                // The third first-cut Miss also cannot discard that cast's
                // later committed hits. Finish its full current timing before
                // deciding that all three real casts remained unestablished.
                if (!PetEstablished(binding)) await WaitPriorPetCast(role, binding);
                Require(PetEstablished(binding), "Three real independent pet casts did not establish this exact pet's action/damage with actual Boss HP. Utility/miss/absence stays incomplete for this encounter.");
                if (leader.bossNativeActors[boss].Hp <= 0)
                {
                    Require(roles.All(MemberEstablished) && bindings.All(PetEstablished),
                        "The last committed cut killed the Boss with one or more members/pets still unobserved; no other encounter fills the gap.");
                    break;
                }
                Check();
                await pauseHealing(Math.Min(10000, Remaining()));
            }
            steps.Enqueue(new(0, 0, boss, "all-five-members-and-original-pets-established-before-concurrent-rotation", 0,
                encounterAt, Stopwatch.GetTimestamp(), leader.bossNativeActors[boss].Hp, leader.bossNativeActors[boss].Hp, true, [],
                "Per-encounter evidence only. Final victory/mechanism/member/pet gates are unchanged and independently recomputed; this pacing record is not Boss victory or complete skill acceptance."));
        }
        finally
        {
            try { await FinishRecovery(); }
            finally { await StopBossTeamDamage(roles); }
        }
    }

    private sealed partial class Role
    {
        internal Task ArriveForBossContribution(uint boss)
        {
            Require(PartyTargetAlive(boss) && partyTargetPositions.TryGetValue(boss, out _), "Serial contribution needs a currently visible living target position.");
            var point = partyTargetPositions[boss];
            return BossDistanceSquared(CaptureBossHealth().Position, point) <= 4 ? Task.CompletedTask : ReturnToPartyBoss(point);
        }
    }
}
