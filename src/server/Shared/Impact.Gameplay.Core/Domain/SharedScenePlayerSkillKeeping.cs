namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // Transport subscriptions only signal a bounded queue. They must not perform
    // IO or reenter scene operations while the committing scene gate is held.
    internal event Action<ScenePlayerLease>? KeepingPresentationAvailable;

    public TimeSpan NextKeepingSkillTickInterval(int maximumMilliseconds)
    {
        var interval = TimeSpan.FromMilliseconds(maximumMilliseconds);
        if (maximumMilliseconds <= 0) throw new ArgumentOutOfRangeException(nameof(maximumMilliseconds));
        lock (gate)
        {
            var now = timeProvider.GetElapsedTime(epoch, timeProvider.GetTimestamp());
            foreach (var (source, pending) in playerTargetSkills)
            {
                if (pending.Plan.Profile.KeepingInterval is null || PlayerResourcesPending(source)) continue;
                var due = pending.StartPublished ? pending.Due : pending.Plan.StartedAt;
                if (pending.KeepingUntil is { } deadline && deadline < due) due = deadline;
                var remaining = due - now;
                if (remaining < TimeSpan.FromMilliseconds(1)) remaining = TimeSpan.FromMilliseconds(1);
                if (remaining < interval) interval = remaining;
            }
        }
        return interval;
    }

    // V15 StopKeeping5EC8D0 marks an executing keeping cut for settlement;
    // KeepTestA9DFA0 and KeepingCutD0F820 revalidate at the next cycle.
    public bool StopPlayerSkillKeeping(ScenePlayerLease source)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(source, out _) || !playerTargetSkills.TryGetValue(source, out var pending)
                || pending.Plan.Profile.KeepingInterval is null) return false;
            pending.KeepingReleased = true;
            if (elapsed < pending.Plan.StartedAt) RemovePlayerTargetSkill(source);
            Console.WriteLine($"[{DateTimeOffset.Now:O}] skill keeping released: actor={source.ActorId}, cast={pending.Plan.CastId}, "
                + $"cycle={pending.KeepingCycle}, elapsed={elapsed.TotalSeconds:F7}");
            return true;
        }
    }

    public void StopPlayerSkillKeepingForDifferentSkill(ScenePlayerLease source, ushort skillId, uint targetId)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (playerTargetSkills.TryGetValue(source, out var pending) && pending.Plan.Profile.KeepingInterval is not null
                && (pending.Plan.Profile.Definition.SkillId != skillId
                    || !pending.Plan.Profile.KeepingArea && pending.RequestedTargetActorId != targetId))
                CancelPlayerTargetSkill(source);
        }
    }

    public bool ContinuePlayerSkillKeeping(ScenePlayerLease source, ushort skillId, uint targetId)
        => ContinuePlayerSkillKeeping(source, skillId, targetId, out _);

    public bool ContinuePlayerSkillKeeping(ScenePlayerLease source, ushort skillId, uint targetId, out bool retainsNativeLoop)
    {
        retainsNativeLoop = false;
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(source, out var player) || !playerTargetSkills.TryGetValue(source, out var pending)
                || pending.KeepingReleased || pending.Plan.Profile.KeepingInterval is null
                || pending.Plan.Profile.Definition.SkillId != skillId
                || !pending.Plan.Profile.KeepingArea && pending.RequestedTargetActorId != targetId
                || !CanKeepPlayerSkill(source, player, pending)) return false;
            retainsNativeLoop = pending.Plan.Profile.KeepingArea;
            return true;
        }
    }

    private bool CanKeepPlayerSkill(ScenePlayerLease source, Entry player, PendingPlayerTargetSkill pending)
    {
        var profile = pending.Plan.Profile;
        return player.Actor.IsAlive && !PlayerSkillControlBlocked(player, profile)
            && player.Actor.OffensiveCache == profile.SourceCache
            && (pending.KeepingUntil is null || elapsed < pending.KeepingUntil)
            && (profile.RequiredFormMask == 0 || profile.ProfessionRuntime?.ProfessionResource(new(source.ActorId, source.Token)) is { } resource
                && (resource.Forms & profile.RequiredFormMask) != 0)
            && (profile.KeepingArea || actors.TryGetValue(pending.Plan.TargetActorId, out var target)
            && (target.Token ?? target.Incarnation) == pending.Plan.TargetIncarnation && target.Actor.IsAlive
            && target.Actor.IsOffensiveTarget && !target.IsMovingInvulnerable
            && DistanceSquared(player.Actor.Position, target.Actor.Position) <= (double)profile.MaximumRange * profile.MaximumRange);
    }

    private static TimeSpan PlayerKeepingCycleEndAt(ScenePlayerTargetSkillPlan plan)
    {
        // Current Motion End is authoritative for the clip tail. Older pure
        // profiles already carry that same end as their keeping interval.
        var motionEnd = plan.Profile.AnimationDuration > TimeSpan.Zero
            ? plan.Profile.AnimationDuration : plan.Profile.KeepingInterval ?? TimeSpan.Zero;
        return plan.StartedAt + (motionEnd > plan.Profile.HitOffsets[^1]
            ? motionEnd : plan.Profile.HitOffsets[^1]);
    }

    private void AwaitPlayerKeepingCycleEnd(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.KeepingCycleEndAt is not null) return;
        var end = PlayerKeepingCycleEndAt(pending.Plan);
        pending.KeepingCycleEndAt = end;
        pending.Due = end;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] skill keeping cycle tail: actor={source.ActorId}, "
            + $"skill={pending.Plan.Profile.Definition.SkillId}, cast={pending.Plan.CastId}, cycle={pending.KeepingCycle}, "
            + $"elapsed={elapsed.TotalSeconds:F7}, startedAt={pending.Plan.StartedAt.TotalSeconds:F7}, "
            + $"lastHit={pending.Plan.Profile.HitOffsets[^1].TotalSeconds:F7}, "
            + $"motionEnd={pending.Plan.Profile.AnimationDuration.TotalSeconds:F7}, endAt={end.TotalSeconds:F7}");
    }

    private bool TryAdvancePlayerSkillKeeping(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.Plan.Profile.KeepingInterval is not { } interval || pending.KeepingReleased
            || !TryPlayer(source, out var player)
            || interval <= pending.Plan.Profile.HitOffsets[^1]
            || elapsed < PlayerKeepingCycleEndAt(pending.Plan)) return false;
        if (pending.Plan.Profile.KeepingTargets is { } targetSource)
        {
            if (!player.Actor.IsAlive || PlayerSkillControlBlocked(player, pending.Plan.Profile)
                || player.Actor.OffensiveCache != pending.Plan.Profile.SourceCache
                || pending.KeepingUntil is { } until && elapsed >= until) return false;
            // Reuse the ordinary scene's victim/template/attribute qualifications.
            // Only the selection is a local uniform candidate; no target IDs or
            // damage budgets come from the client, and dead victims are excluded.
            var probe = new PendingPlayerTargetSkill(pending.Plan with
            { SourcePosition = player.Actor.Position, Profile = pending.Plan.Profile with
                { Area = targetSource with { Center = player.Actor.Position } } }, elapsed, null, null);
            var candidates = SelectPlayerSkillVictims(probe, player)
                .Where(v => DistanceSquared(player.Actor.Position, v.Entry.Actor.Position)
                    <= (double)pending.Plan.Profile.MaximumRange * pending.Plan.Profile.MaximumRange
                    && pending.Plan.Profile.OrderedEffects!.Runtime.RegisteredOwners.Contains(new(v.Entry.Actor.ActorId, v.Entry.Incarnation)))
                .OrderBy(v => v.Entry.Actor.ActorId).ToArray();
            if (candidates.Length == 0 && !pending.Plan.Profile.KeepingArea) return false;
            if (candidates.Length != 0)
            {
                var next = candidates[combatRandom.Next(candidates.Length)];
                pending.Plan = pending.Plan with { TargetActorId = next.Entry.Actor.ActorId,
                    TargetIncarnation = next.Entry.Incarnation };
                pending.TargetAttributes = next.Attributes;
            }
        }
        if (!CanKeepPlayerSkill(source, player, pending)) return false;
        // V15 CEventSpellKeepingCut::Execute (D0F820) re-arms from the actual
        // dispatch instant (now + end_time - lastHit). That form assumes a fine
        // frame loop; at the local 100ms combat tick each late dispatch is
        // written into the next cycle's start, so the cadence compounds to a
        // ~1.0s fixed point and leaves ~0.44s of dead time after every swing
        // (measured 2026-10-13: interval 0.567s but advance spacing 1.003s).
        // Retain the scheduled boundary across ordinary tick lateness. Resync
        // only after a whole additional cycle was missed, avoiding a long burst.
        var ideal = pending.Plan.StartedAt + interval;
        var start = elapsed >= ideal + interval ? elapsed : ideal;
        if (pending.KeepingUntil is { } deadline && start + pending.Plan.Profile.HitOffsets[0] >= deadline) return false;
        pending.Plan = pending.Plan with { StartedAt = start, SourcePosition = player.Actor.Position,
            ActionPosition = null, Result = null, DamageSlices = new int[pending.Plan.Profile.HitOffsets.Count],
            SourceOffensiveRevision = player.Actor.OffensiveCacheRevision, KeepingCycle = pending.KeepingCycle + 1 };
        pending.Due = start + pending.Plan.Profile.HitOffsets[0];
        pending.KeepingCycleEndAt = null;
        pending.NextSlice = 0; pending.ResolvedTargets = null; pending.OrderedRandomReplay = null;
        pending.KeepingAreaPlans.Clear();
        pending.AttackEffectsProcessed = false;
        // Replay the action timeline, retaining the original input admission.
        // The publisher omits the input/preparation start for continuation cycles.
        // The native bit36 action already owns a looping animation/resource
        // timeline. Re-sending its scalar start reopens the local cast bar.
        pending.StartPublished = pending.Plan.Profile.KeepingArea;
        pending.KeepingCycle++;
        Console.WriteLine($"[{DateTimeOffset.Now:O}] skill keeping cycle scheduled: actor={source.ActorId}, "
            + $"skill={pending.Plan.Profile.Definition.SkillId}, cast={pending.Plan.CastId}, "
            + $"cycle={pending.KeepingCycle}, interval={interval.TotalSeconds:F3}, "
            + $"firstHit={pending.Plan.Profile.HitOffsets[0].TotalSeconds:F3}, "
            + $"lastHit={pending.Plan.Profile.HitOffsets[^1].TotalSeconds:F3}, "
            + $"elapsed={elapsed.TotalSeconds:F3}, startedAt={start.TotalSeconds:F3}, next={pending.Due.TotalSeconds:F3}");
        return true;
    }

    private bool RefreshKeepingAreaTargets(PendingPlayerTargetSkill pending)
    {
        var targets = SelectPlayerSkillVictims(pending, actors[pending.Plan.Source.ActorId]).ToArray();
        var runtime = pending.Plan.Profile.OrderedEffects!.Runtime;
        if (!TryEnsureCombatEffectOwners(runtime, targets.Select(t => new CombatEffectEntity(t.Entry.Actor.ActorId, t.Entry.Incarnation)), advanceActors: false))
            return false;
        pending.ResolvedTargets = targets.Select(t => pending.KeepingAreaPlans.GetValueOrDefault(new(t.Entry.Actor.ActorId, t.Entry.Incarnation))
            ?? pending.Plan with { TargetActorId = t.Entry.Actor.ActorId, TargetIncarnation = t.Entry.Incarnation,
                Result = null, DamageSlices = new int[pending.Plan.Profile.HitOffsets.Count] }).ToArray();
        return true;
    }
}
