using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static async Task EstablishBossContributionsConcurrently(IReadOnlyList<Role> roles,
        BossEidolonBinding[] bindings, ConcurrentQueue<BossNativeFrame> wire, uint boss, long encounterAt,
        long combatStartedAt, int budgetSeconds, string phase, ConcurrentQueue<BossEngagement> engagements,
        ConcurrentQueue<BossContributionStep> steps, Func<int, Task> pauseHealing,
        Func<IReadOnlySet<long>, int, Task> contributionHealing, BossTacticalFormation formation, int expectedMemberCount)
    {
        // The serial pause delegate refreshes/stops the whole formation. Only
        // this method's one coordinator may call the preserving group healer.
        _ = pauseHealing;
        var leader = roles[0];
        var players = roles.Select(role => checked((uint)role.Character.Id)).ToHashSet();
        var pureRecoveryOwners = roles.Where(role => role.bossSustain is not null).Select(role => role.Character.Id).ToHashSet();
        var failures = new ConcurrentQueue<Exception>();
        var protectedOwners = new HashSet<long>();
        using var inputHealingGate = new SemaphoreSlim(1, 1);
        var stopNewInputs = 0;
        Task? activeHealing = null;
        Task[] ownerTasks = [];

        int Remaining() => Math.Max(0, (int)Math.Floor(budgetSeconds * 1000d
            - Stopwatch.GetElapsedTime(combatStartedAt).TotalMilliseconds));
        long BossHp() => leader.bossNativeActors.TryGetValue(boss, out var actual) ? actual.Hp : 0;
        BossNativeFrame[] Own(Role role, long from) => wire.Where(frame => frame.Observer == role.Character.Id
            && frame.At >= from).ToArray();
        BossNativeFrame[] Proof(Role role, long from, long to) => Own(role, from).Where(frame => frame.At <= to
            && frame.Opcode is OrdinaryMeleePackets.Message or MonsterSkillEventPackets.ActionMessage
                or SkillResultPackets.Message or ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message).ToArray();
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
            return ObserveBossEidolons([binding], all.Where(frame => frame.At >= encounterAt).ToArray(), all, boss, players, pureRecoveryOwners)
                .Single().IndependentContributionQualified;
        }
        bool AllEstablished() => roles.All(MemberEstablished) && bindings.All(PetEstablished);
        void Check(bool newInput = false)
        {
            formation.ThrowIfAvoidanceFaulted();
            Require(Volatile.Read(ref stopNewInputs) == 0,
                "Parallel contribution input stopped after another original task/observation failed; no new request is sent.");
            Require(Remaining() > 0, "Parallel contribution establishment exhausted the original real encounter budget.");
            Require(roles.All(role => role.BossOwnHp > 0),
                "A real member died during parallel contribution establishment; no revival or HP repair.");
            var alive = leader.bossNativeActors.TryGetValue(boss, out var actor) && actor.Hp > 0
                && actor.RemovedAt is null && (actor.Flags & BiologyDeathPackets.DeadActorFlag) == 0;
            Require(alive || !newInput && AllEstablished(),
                "Actual Boss died/retired before this input or before every declared original member/pet contributed; no other encounter fills a gap.");
        }
        void Failed(Exception error)
        {
            failures.Enqueue(error);
            Interlocked.Exchange(ref stopNewInputs, 1);
        }
        async Task GuardPause(int unused)
        {
            _ = unused;
            Check();
            // Never call the all-owner pause/reformation delegate here. The
            // coordinator observes ready healing independently of this wait.
            await Task.Delay(Math.Min(25, Math.Max(1, Remaining())));
            Check();
        }
        async Task BeginOwnerPreparation(Role role)
        {
            while (true)
            {
                Task? pending;
                await inputHealingGate.WaitAsync();
                try
                {
                    Check(newInput: true);
                    pending = activeHealing;
                    if (pending is { IsCompleted: true })
                    {
                        activeHealing = null;
                        await pending;
                        pending = null;
                    }
                    if (pending is null)
                    {
                        Require(protectedOwners.Add(role.Character.Id),
                            "The same real owner already has a protected parallel contribution input.");
                        return;
                    }
                }
                finally { inputHealingGate.Release(); }
                // An independently selected healer may be this owner. Its
                // complete original observation finishes before a new target
                // or ordinary/pet input can be selected for it.
                if (pending is not null) await pending;
            }
        }
        async Task StopOwner(Role role)
        {
            try
            {
                try { await role.SelectPartyTarget(0); }
                finally
                {
                    await role.PartyWire.Send(new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(0).Byte(2).Build());
                }
            }
            finally
            {
                // Pet selections also use the same source-only movement
                // protection; this does not turn them into ordinary inputs.
                formation.EndOrdinaryInput(role);
                await inputHealingGate.WaitAsync();
                try { protectedOwners.Remove(role.Character.Id); }
                finally { inputHealingGate.Release(); }
            }
        }
        async Task PumpHealing()
        {
            await inputHealingGate.WaitAsync();
            try
            {
                Check();
                var pending = activeHealing;
                if (pending is { IsCompleted: true })
                {
                    activeHealing = null;
                    await pending;
                }
                if (activeHealing is null && roles.Any(role => role.CaptureBossHealth() is { Hp: > 0, Maximum: > 0 } hp
                        && hp.Hp < hp.Maximum))
                {
                    // Immutable snapshot, and no other owner may enter input
                    // preparation until this one complete healer task ends.
                    // Existing protected observations keep running and only
                    // their own first-outcome stops may release protection.
                    activeHealing = contributionHealing(protectedOwners.ToHashSet(), Math.Min(10000, Remaining()));
                }
            }
            finally { inputHealingGate.Release(); }
        }
        async Task FinishHealing()
        {
            Task? pending;
            await inputHealingGate.WaitAsync();
            try { pending = activeHealing; activeHealing = null; }
            finally { inputHealingGate.Release(); }
            if (pending is not null) await pending;
        }
        BossEidolonAction[] PetActions(Role role, BossEidolonBinding binding)
            => Own(role, binding.Birth.At).Where(frame => frame.Opcode == MonsterSkillEventPackets.ActionMessage)
                .Select(ReadBossEidolonAction).Where(action => action.Source == binding.Native.Actor)
                .DistinctBy(action => action.Cast).OrderBy(action => action.At).ToArray();
        BossEidolonSkill PetTiming(BossEidolonBinding binding, BossEidolonAction action)
        {
            var timing = binding.Plan.Skills.SingleOrDefault(skill => skill.Skill == action.Skill)
                ?? throw new InvalidDataException("Actual original pet cast lacks its exact current skill timing; no guessed cooldown is used.");
            Require(double.IsFinite(timing.EndMilliseconds) && timing.EndMilliseconds > 0
                && double.IsFinite(timing.CooldownMilliseconds) && timing.CooldownMilliseconds >= 0
                && timing.HitMilliseconds.Length > 0
                && timing.HitMilliseconds.All(hit => double.IsFinite(hit) && hit >= 0 && hit <= timing.EndMilliseconds),
                "Independent pet casts require the complete finite current expanded hit/end/cooldown timeline.");
            return timing;
        }
        long PetNotBefore(BossEidolonBinding binding, BossEidolonAction action)
        {
            var timing = PetTiming(binding, action);
            var duration = Math.Max(timing.CooldownMilliseconds,
                Math.Max(timing.EndMilliseconds, timing.HitMilliseconds.Max())) + 500;
            return checked(action.At + (long)Math.Ceiling(duration * Stopwatch.Frequency / 1000d));
        }
        async Task WaitPriorPetCast(Role role, BossEidolonBinding binding)
        {
            var started = Stopwatch.GetTimestamp();
            var before = BossHp();
            var waited = false;
            while (true)
            {
                Check();
                var prior = PetActions(role, binding).LastOrDefault();
                if (prior is null) return;
                var timing = PetTiming(binding, prior);
                var notBefore = PetNotBefore(binding, prior);
                if (Stopwatch.GetTimestamp() > notBefore)
                {
                    if (waited)
                        steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "parallel-pet-prior-cast-complete-cooldown-wait", 0,
                            started, Stopwatch.GetTimestamp(), before, BossHp(), PetEstablished(binding),
                            Proof(role, started, Stopwatch.GetTimestamp()),
                            "No new selection and no protected owner during cooldown. Exact previous cast full max(CD,End,lastHit)+500ms is required before another independent input. Old later cuts may establish the original encounter contribution, including after the third first-cut Miss; this wait is not another attempt.")
                        { ActualPetAction = prior, CurrentActionEndMilliseconds = timing.EndMilliseconds,
                            CurrentCooldownMilliseconds = timing.CooldownMilliseconds, PriorCastNotBefore = notBefore });
                    return;
                }
                await Task.Delay(25);
            }
        }
        async Task WaitPetFirst(Role role, long sent, Func<bool> ready, string error)
        {
            while (true)
            {
                var rejection = Own(role, sent).FirstOrDefault(frame => frame.Opcode == RequestFailurePackets.FailureMessage
                    && Convert.FromHexString(frame.Hex) is { Length: 10 } packet
                    && BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(2)) == TargetSelectionRequests.SelectionMessage);
                Require(rejection is null,
                    $"The original native pet target-selection request was explicitly rejected: owner={role.Character.Id}, frame={rejection?.Hex}. No retry or acceptance is inferred.");
                if (ready()) return;
                Check();
                Require(Stopwatch.GetElapsedTime(sent).TotalMilliseconds < 20000, error);
                await Task.Delay(10);
            }
        }

        async Task RunOwner(Role role)
        {
            try
            {
                var binding = bindings.Single(value => value.Plan.Character == role.Character.Id);
                Check();
                if (MemberEstablished(role))
                    steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "parallel-same-encounter-member-proof-already-present", 0,
                        encounterAt, Stopwatch.GetTimestamp(), BossHp(), BossHp(), true, [],
                        "Only this encounter's own positive source/result and own Boss HP proof is reused; never another Boss/round."));
                var ordinaryAttempts = 0;
                while (ordinaryAttempts < 3 && !MemberEstablished(role))
                {
                    Check();
                    // Clock waiting is unprotected so this owner can be the
                    // independent healer. BeginOwnerPreparation then waits for
                    // any such complete healer observation before changing it.
                    await WaitBossOrdinaryReady(role, wire, boss, combatStartedAt, budgetSeconds, phase + "/parallel-member");
                    Check();
                    await BeginOwnerPreparation(role);
                    long before = 0, sent = 0;
                    var request = new PacketWriter(CombatRequests.OrdinaryAttackMessage).U32(boss).Byte(0).Build();
                    try
                    {
                        await formation.SendOrdinaryInput(role, phase + "/parallel-member-gated-send", async () =>
                        {
                            if (MemberEstablished(role)) return;
                            Check(newInput: true);
                            before = BossHp();
                            sent = Stopwatch.GetTimestamp();
                            ordinaryAttempts++;
                            await role.PartyWire.Send(request);
                        }, GuardPause);
                        if (sent != 0)
                            await WaitBossOrdinaryFirstOutcome(role, wire, boss, sent, 20000, () =>
                            {
                                Check();
                                return Remaining() > 0;
                            });
                    }
                    finally
                    {
                        var ended = Stopwatch.GetTimestamp();
                        try { await StopOwner(role); }
                        finally
                        {
                            if (sent != 0)
                            {
                                var proof = Proof(role, sent, ended);
                                var hits = proof.Where(frame => IsBossOrdinaryDamage(frame, checked((uint)role.Character.Id), boss))
                                    .Select(ReadBossOrdinary).ToArray();
                                var hp = proof.Where(frame => frame.Opcode is ActorStatePackets.PropertyDeltaMessage or MeleeAttributeResultPackets.Message)
                                    .Sum(frame => Math.Min(0, NativeProbeHpDelta([Convert.FromHexString(frame.Hex)], boss)));
                                engagements.Enqueue(new(role.Character.Id, boss, sent, Convert.ToHexString(request), hits, hp,
                                    "One original parallel owner ordinary input: actual beforeHP/send/attempt inside the source-only native movement guard, same original20s first exact outcome, then only this owner mode2/selection0 stop. Another owner/healer is not stopped. Miss remains Miss; rejection/unknown aborts without retry."));
                                steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "parallel-member-first-ordinary-outcome-stop", ordinaryAttempts,
                                    sent, ended, before, BossHp(), MemberEstablished(role), proof,
                                    "At most3 independent actual inputs only after qualified real clocks. First exact outcome stops this owner immediately; other original owners continue. Exact positive source/target plus own Boss negative HP remains mandatory; no65percent health wait or all-owner refresh."));
                            }
                            else
                                steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "parallel-member-local-gate-no-input", 0,
                                    0, ended, BossHp(), BossHp(), MemberEstablished(role), [],
                                    "No original ordinary request was sent. A gate failure or already-arrived same-encounter proof is not an actual attempt, engagement or accepted input. Original errors remain fatal."));
                        }
                    }
                }
                Require(MemberEstablished(role),
                    "Three actual parallel ordinary inputs did not establish this member's exact positive damage/own Boss HP contribution; Miss is not promoted.");

                if (pureRecoveryOwners.Contains(role.Character.Id) && IsPureBossRecoveryEidolon(binding.Plan))
                {
                    // The original source already runs its own qualified utility AI.
                    // Observe real wounds/actions/recovery, never issue an offensive
                    // order for a pure healer or lower another member's damage gate.
                    var began = Stopwatch.GetTimestamp();
                    var before = BossHp();
                    var sourceWindow = binding.Plan.Skills.Sum(skill => Math.Max(skill.CooldownMilliseconds,
                        Math.Max(skill.EndMilliseconds, skill.HitMilliseconds.DefaultIfEmpty(0).Max())) + 500);
                    Require(double.IsFinite(sourceWindow) && sourceWindow > 0,
                        "Original pure-healing pet lacks its full current utility timing.");
                    while (!PetEstablished(binding) && Stopwatch.GetElapsedTime(began).TotalMilliseconds < sourceWindow)
                    { Check(); await Task.Delay(25); }
                    var all = wire.ToArray();
                    var observed = ObserveBossEidolons([binding], all.Where(frame => frame.At >= encounterAt).ToArray(),
                        all, boss, players, pureRecoveryOwners).Single();
                    steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss, "parallel-original-pure-healing-pet-exact-recovery", 0,
                        began, Stopwatch.GetTimestamp(), before, BossHp(), observed.IndependentContributionQualified,
                        all.Where(frame => frame.At >= began && players.Contains(checked((uint)frame.Observer))).ToArray(),
                        "No fabricated pet attack, damage, wound or healing. This exact retained all-utility pet needs an actual same-encounter source-owned utility action and exact pet-source recovery paired with the recipient's own positive HP, while original identity/lifetime and every player/Boss mechanism gate remain mandatory. Current timing and the original shared encounter budget both bound this wait."));
                    Require(observed.IndependentContributionQualified,
                        "The exact original pure-healing pet has no sourced same-encounter recovery/positive recipient HP proof; full HP or anonymous recovery is not contribution.");
                    return;
                }

                var petAttempts = 0;
                while (petAttempts < 3 && !PetEstablished(binding))
                {
                    Check();
                    await WaitPriorPetCast(role, binding);
                    if (PetEstablished(binding)) break;
                    await BeginOwnerPreparation(role);
                    long before = 0, sent = 0;
                    var priorCasts = new HashSet<uint>();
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
                        // Same source-only close/safe Move+ACK guard, but the
                        // actual callback is solely original pet selection.
                        // This produces no ordinary engagement/acceptance.
                        await formation.SendOrdinaryInput(role, phase + "/parallel-pet-selection-gated-send", async () =>
                        {
                            if (PetEstablished(binding)) return;
                            Check(newInput: true);
                            Require(role.eidolonNativeActors.TryGetValue(binding.Native.Actor, out var actual)
                                && actual.Owner == role.Character.Id && actual.Picture == binding.Native.Picture && actual.Hp > 0,
                                "The original bound pet is no longer alive; no replacement source is credited.");
                            var prior = PetActions(role, binding).LastOrDefault();
                            // A healer observation between the unprotected CD
                            // wait and this guard may have exposed a later pet
                            // action. Defer without selection/attempt, release
                            // protection, then wait that exact current timing.
                            if (prior is not null && Stopwatch.GetTimestamp() <= PetNotBefore(binding, prior)) return;
                            priorCasts = PetActions(role, binding).Select(action => action.Cast).ToHashSet();
                            before = BossHp();
                            sent = Stopwatch.GetTimestamp();
                            petAttempts++;
                            await role.SelectPartyTarget(boss);
                        }, GuardPause);
                        if (sent != 0)
                        {
                            await WaitPetFirst(role, sent, () =>
                            {
                                actualAction = PetActions(role, binding).FirstOrDefault(action => action.At >= sent && !priorCasts.Contains(action.Cast));
                                return actualAction is not null;
                            }, "One real parallel pet selection produced no new exact-source castID within20s; old in-flight actions are not another attempt.");
                            actualTiming = PetTiming(binding, actualAction!);
                            await WaitPetFirst(role, sent, () => CurrentCastOutcomes().Length > 0,
                                "The new pet cast has no matching source/skill/hit/end outcome within its original20s; unknown/old-cast outcomes are not retried.");
                        }
                    }
                    finally
                    {
                        var ended = Stopwatch.GetTimestamp();
                        BossNativeFrame[] outcomes = [];
                        try
                        {
                            try { outcomes = CurrentCastOutcomes().Where(frame => frame.At <= ended).ToArray(); }
                            finally { await StopOwner(role); }
                        }
                        finally
                        {
                            steps.Enqueue(new(role.Character.Id, binding.Native.Actor, boss,
                                sent == 0 ? "parallel-pet-local-gate-no-selection" : "parallel-pet-independent-cast-first-outcome-stop",
                                sent == 0 ? 0 : petAttempts, sent, ended, before, BossHp(), PetEstablished(binding),
                                sent == 0 ? [] : Proof(role, sent, ended),
                                "Only this original owner is stopped at its first sourced outcome. Selection is not ordinary acceptance. At most3 actual selections/new castIDs; matching exact source/skill/target results use current hit/end+500ms and next-same-skill truncation. Miss/utility does not establish positive damage/HP. Every new selection follows full max(CD,End,lastHit)+500ms; late original cuts remain original evidence. Local no-send is never an attempt.")
                            { ActualPetAction = actualAction, CurrentActionEndMilliseconds = actualTiming?.EndMilliseconds,
                                CurrentCooldownMilliseconds = actualTiming?.CooldownMilliseconds, CurrentCastOutcomeFrames = outcomes });
                        }
                    }
                }
                if (!PetEstablished(binding)) await WaitPriorPetCast(role, binding);
                Require(PetEstablished(binding),
                    "Three independent actual casts including the last original full tail did not establish this exact pet's action/positive damage/own Boss HP. No replacement or another encounter fills the gap.");
            }
            catch (Exception error) when (error is not OutOfMemoryException) { Failed(error); }
        }

        try
        {
            Check();
            Require(expectedMemberCount is >= 2 and <= 5 && roles.Count == expectedMemberCount && bindings.Length == roles.Count
                && bindings.Select(binding => binding.Plan.Character).Distinct().Count() == roles.Count
                && roles.All(role => bindings.Count(binding => binding.Plan.Character == role.Character.Id) == 1),
                "Parallel contribution requires every declared exact retained owner and its original distinct binding.");
            await StopBossTeamDamage(roles);
            ownerTasks = roles.Select(RunOwner).ToArray();
            var allOwners = Task.WhenAll(ownerTasks);
            while (!allOwners.IsCompleted)
            {
                Check();
                await PumpHealing();
                await Task.WhenAny(allOwners, Task.Delay(10));
            }
            await allOwners;
            Require(failures.IsEmpty, "One or more original parallel owner observations failed; no unobserved input is accepted.");
            Check();
            Require(AllEstablished(), "Parallel work ended without every declared member and original pet's exact same-encounter contribution proof.");
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Failed(error); }
        finally
        {
            Interlocked.Exchange(ref stopNewInputs, 1);
            // No task is abandoned when a sibling fails. Source callbacks
            // recheck the stop fence after any original bounded Move/ACK;
            // already-sent observations stop their own source and are awaited
            // before the final all-owner stop and normal character release.
            try { await Task.WhenAll(ownerTasks); }
            catch (Exception error) when (error is not OutOfMemoryException) { failures.Enqueue(error); }
            try { await FinishHealing(); }
            catch (Exception error) when (error is not OutOfMemoryException) { failures.Enqueue(error); }
            try { await StopBossTeamDamage(roles); }
            catch (Exception error) when (error is not OutOfMemoryException) { failures.Enqueue(error); }
        }
        if (!failures.IsEmpty)
            throw new AggregateException("Original parallel contribution input/observation failed; all original tasks were drained and sources stopped.", failures);
        steps.Enqueue(new(0, 0, boss, "all-declared-members-and-original-pets-established-before-concurrent-rotation", 0,
            encounterAt, Stopwatch.GetTimestamp(), BossHp(), BossHp(), true, [],
            "All declared retained owners progressed independently with one preserving healer coordinator, original real encounter budget and per-input native clocks/first outcomes. Final phase/timed/two-own-victim/every-member-and-pet/siphon/death/fault gates remain independently recomputed; this step is not Boss victory or full profession/pet acceptance."));
    }
}
