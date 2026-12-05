using System.Collections.Concurrent;
using System.Diagnostics;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    private static readonly Lazy<BossRecoveryGraphs> sharedBossPauseRecoveryGraphs = new(() => new(new(Resources())));

    // Existing controlled probes reuse the same pause tactic; retain their
    // signature while applying the same current graph/recipient-own rules.
    private static Task HealDuringBossPause(IReadOnlyList<Role> roles, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables, ConcurrentQueue<BossNativeFrame> wire,
        ConcurrentQueue<PartyCastReceipt> casts, ConcurrentQueue<BossCastObservation> observations,
        ConcurrentQueue<BossLocalFailure> failures, string phase, int castMs, int remainingMs)
        => HealDuringBossPause(roles, skills, variables, sharedBossPauseRecoveryGraphs.Value,
            wire, casts, observations, failures, phase, castMs, remainingMs);

    private static async Task HealDuringBossPause(IReadOnlyList<Role> roles, ClientSkillCatalog skills,
        ClientSpellVariableCatalog variables, BossRecoveryGraphs recoveryGraphs, ConcurrentQueue<BossNativeFrame> wire,
        ConcurrentQueue<PartyCastReceipt> casts, ConcurrentQueue<BossCastObservation> observations,
        ConcurrentQueue<BossLocalFailure> failures, string phase, int castMs, int remainingMs,
        IReadOnlySet<long>? protectedContributionOwners = null, Func<bool>? sourceInputStillCurrent = null,
        bool allowSustainProfessionRecovery = true)
    {
        var workStarted = Stopwatch.GetTimestamp();
        if (remainingMs < 1000) return;
        var preserving = protectedContributionOwners is not null;
        var recoveryInput = preserving ? "actual-contribution-preserving-friendly-recovery" : "actual-paused-friendly-recovery";
        var recoveryPhase = phase + (preserving ? "/contribution-preserving-friendly-recovery" : "/paused-friendly-recovery");
        bool CasterReady(Role role)
        {
            try { return role.BossCommonCastGate(skills, wire).Ready; }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
            {
                var unavailable = phase + "/paused-recovery-current-caster-timing-unavailable";
                if (!failures.Any(f => f.Character == role.Character.Id && f.Phase == unavailable))
                    failures.Enqueue(new(role.Character.Id, null, unavailable, Stopwatch.GetTimestamp(), error.ToString(),
                        "No input sent. Missing current caster timing/native action remains incomplete; candidate skill cooldown alone cannot qualify the source."));
                return false;
            }
        }
        if (await TryBossPotion(roles.Where(role => role.BossOwnHp > 0 && CasterReady(role)).ToArray(), wire,
            phase + "/natural-owned-potion", Math.Max(0, remainingMs - (int)Stopwatch.GetElapsedTime(workStarted).TotalMilliseconds),
            protectedContributionOwners, sourceInputStillCurrent)) return;
        // A controlled pause may use a profession recovery only after its
        // complete graph is qualified as friendly-only and free of autonomous
        // damage. Positive top-level HP alone does not exclude an attacking
        // summon, deferred enemy effect or unknown participant.
        // Normal rotation/rest retain their existing recovery choices.
        // PartyCast selects its own friendly target before sending the cast.
        // Exclude an owner whose ordinary or owned-pet selection is currently
        // being observed; another owner's input is never stopped or restored.
        var options = roles.Where(role => role.BossOwnHp > 0
                && protectedContributionOwners?.Contains(role.Character.Id) != true && CasterReady(role)).SelectMany(role =>
            BossRecoveryChoices(role, skills, variables, recoveryGraphs)
                .Where(choice => allowSustainProfessionRecovery || recoveryGraphs.IsControlledFriendlyRecovery(choice.Skill))
                .Where(choice => role.BossNativeSkillReady(skills.GetByClientId(choice.ResourceInput?.Parent ?? choice.Skill.SkillId) ?? choice.Skill))
                .Select(choice => (Role: role, Choice: choice, Skill: choice.Skill, Targets: SelectBossHealingRecipients(role, roles, choice.Skill))))
            .Where(value => value.Targets.Length > 0).OrderByDescending(value => value.Skill.Targeting!.TargetMode == 3)
            .ThenBy(value => value.Targets.Min(target => (double)target.Hp / target.Maximum)).ToArray();
        if (options.Length == 0) return;
        var chosen = options[0];
        var healer = chosen.Role;
        var targets = chosen.Targets.Select(value => value.Actor).ToArray();
        BossHealth[] before = [];
        CasterNativeState? resource = null;
        // One genuine registered friendly recovery at a time. Candidate-group
        // cooldown and the caster's preceding native global gate/action are
        // separate checks, both revalidated before sending the actual input.
        // No offensive skill, enemy selection, GM health or pet order here.
        using var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(Math.Max(1,
            remainingMs - Stopwatch.GetElapsedTime(workStarted).TotalMilliseconds)));
        try
        {
            var sourceTiming = sharedBossCastTiming.Value.Get(healer, chosen.Skill);
            if (preserving && sourceTiming.SourceObservationMilliseconds > remainingMs - Stopwatch.GetElapsedTime(workStarted).TotalMilliseconds)
                return; // No input fits the original deadline; do not shorten it or turn each poll into a failed cast.
            Require(sourceTiming.SourceObservationMilliseconds <= remainingMs - Stopwatch.GetElapsedTime(workStarted).TotalMilliseconds,
                "The sourced full recovery observation does not fit the remaining same-encounter budget; no shortened/unknown input is sent.");
            var initial = await healer.CastBossNativeChoice(chosen.Choice, targets, recoveryPhase, sourceTiming.SourceObservationMilliseconds,
                skills, variables, beforeSend: () =>
                {
                    Require(sourceInputStillCurrent?.Invoke() != false,
                        "The original encounter ended before this recovery input; no new post-encounter cast is sent.");
                    Require(healer.BossCommonCastGate(skills, wire).Ready,
                        "The caster's preceding native admission/action/global gate changed before this input.");
                    Require(protectedContributionOwners?.Contains(healer.Character.Id) != true,
                        "A protected contribution owner cannot change its target for parallel healing.");
                    resource = healer.CaptureCasterNative();
                    RequireBossInputStillCurrent(healer, chosen.Choice, skills, variables, resource);
                    Require(IsBossUsableRecovery(healer, chosen.Skill, recoveryGraphs),
                        "Paused recovery lost its actual native friendly registration.");
                    Require(allowSustainProfessionRecovery || recoveryGraphs.IsControlledFriendlyRecovery(chosen.Skill),
                        "Controlled recovery lost its complete friendly-only graph qualification.");
                    before = roles.Where(role => targets.Contains(checked((uint)role.Character.Id))).Select(role => role.CaptureBossHealth()).ToArray();
                    Require(before.Length == targets.Length && before.All(value => value.Hp > 0)
                        && before.Any(value => value.Hp < value.Maximum)
                        && SelectBossHealingRecipients(healer, roles, chosen.Skill).Any(value => targets.Contains(value.Actor)),
                        "Paused friendly target died, became full or left real recovery range before input.");
                    healer.BeginBossRecoveryInput(chosen.Skill.SkillId);
                }, cancellation: limit.Token);
            // The first PartyCast window is sourced, but native admission can
            // still arrive late. Keep this same input and extend only its raw
            // observation through actual native accepted/action timing.
            var captured = await healer.CompleteBossRecoveryWindow(initial, targets, skills, wire, limit.Token);
            var receipt = captured.Receipt;
            casts.Enqueue(receipt);
            if (!captured.Complete && !receipt.Rejected)
                failures.Enqueue(new(healer.Character.Id, chosen.Skill.SkillId, phase + "/paused-recovery-observation-incomplete",
                    Stopwatch.GetTimestamp(), captured.Boundary,
                    "The actual input and partial receipt are retained. No retry or later paused input for this unresolved caster is fabricated."));
            var after = roles.Where(role => targets.Contains(checked((uint)role.Character.Id))).Select(role => role.CaptureBossHealth()).ToArray();
            var positiveRecipientHp = ObserveBossRecipientRecovery(wire.ToArray(), targets,
                receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp);
            var hp = positiveRecipientHp.Sum(frame => frame.Delta);
            var recovery = ObserveBossRecipientRecoveryPresentations(wire.ToArray(), targets,
                receipt.RequestSentTimestamp, receipt.ObservationEndTimestamp);
            var source = hp > 0 && (receipt.ResultFrames.Any(result => result.Skill == chosen.Skill.SkillId
                    && targets.Contains(result.Target) && result.Value > 0 && (result.Flags & SkillResultPackets.HealingPresentation) != 0)
                || receipt.EffectResults.Any(result => targets.Contains(result.Target) && result.Property == ActorStatePackets.CurrentHpProperty
                    && result.RawValues.Any(value => value > 0)));
            var status = receipt.Rejected || receipt.Failures > 0 || receipt.Cancellations > 0 ? "paused-recovery-rejected-or-cancelled"
                : !captured.Complete ? "paused-recovery-observation-incomplete"
                : source ? "source-qualified-recovery-and-positive-hp"
                : hp > 0 ? "paused-friendly-positive-hp-with-source-attribution-boundary"
                : receipt.Actions > 0 ? "paused-recovery-action-only" : "paused-recovery-no-effect-observed";
            observations.Enqueue(new(healer.Character.Id, chosen.Skill.SkillId, recoveryInput, null, true,
                status, targets, before, after, resource!, healer.CaptureCasterNative(), receipt, recovery, positiveRecipientHp, hp, source));
        }
        catch (Exception error) when (error is OperationCanceledException or InvalidOperationException or InvalidDataException or TimeoutException)
        {
            failures.Enqueue(new(healer.Character.Id, chosen.Skill.SkillId, recoveryPhase, Stopwatch.GetTimestamp(),
                error.ToString(), "Actual friendly input/local gate only; no synthetic healing, enemy damage or phase proof. An accepted input's interrupted receipt is retained by PartyCast."));
        }
        finally
        {
            // Paused callers retain their existing all-owner stop. Parallel
            // contribution recovery changes only the independent healer's own
            // selection; its caller keeps the original outcome/deadline and
            // stops the protected source at its actual first outcome.
            if (!preserving) await StopBossTeamDamage(roles);
        }
    }

    private static async Task WaitBossPauseWithHealing(Func<bool> ready, string error, int milliseconds,
        Func<int, Task> pauseHealing)
    {
        var started = Stopwatch.GetTimestamp();
        while (!ready())
        {
            var remaining = milliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            Require(remaining > 0, error);
            await pauseHealing(Math.Max(1, (int)remaining));
            await Task.Delay(25);
        }
    }

    private sealed partial class Role
    {
        internal bool BossNativeSkillReady(PlayerSkillDefinition skill)
        {
            Require(skill.Source is not null, "Paused healing cooldown readiness requires current native source.");
            var definition = ReadNativeProbeCooldownDefinition(skill.SkillId, skill.Source!.RawFields);
            return nativeProbeCooldownTracker.Ready(zone, definition.Key);
        }
    }
}
