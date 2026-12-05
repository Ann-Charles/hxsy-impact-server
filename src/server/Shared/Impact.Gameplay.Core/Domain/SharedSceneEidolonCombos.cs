namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record OwnedCoordinatedCast(ScenePlayerLease Owner, uint CastId, TimeSpan EndsAt);

    public uint ReadMapEidolonComboCooldownTenths(ScenePlayerLease source)
    {
        lock (gate)
            return TryPlayer(source, out var player)
                ? checked((uint)Math.Max(0, Math.Ceiling((player.EidolonComboCooldownUntil - elapsed).TotalMilliseconds / 100))) : 0;
    }

    private bool CanUseEidolonCombo(ScenePlayerLease source, SceneEidolonComboSource combo,
        bool admission, out string? reason)
    {
        reason = "eidolon-combo-source-no-longer-current";
        if (!TryPlayer(source, out var player) || !player.Actor.IsAlive || player.EidolonPet is not { Summon: { } summon } pet
            || pet.EidolonOwner != source || summon.Owner != source || !pet.Actor.IsAlive || MapActorRetiring(player)
            || !actors.TryGetValue(pet.Actor.ActorId, out var actual) || !ReferenceEquals(actual, pet)
            || EidolonState(player, pet) != combo.Eidolon || combo.Binding.PartnerClientId != player.EidolonPartner
            || combo.Binding.SkillId == 0) return false;
        reason = "eidolon-combo-partner-controlled-or-moving";
        if (pet.IsMovingInvulnerable || !pet.CombatControls.IsComplete
            || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoAttack) > 0
            || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) > 0) return false;
        reason = "eidolon-combo-partner-outside-scene-range";
        if (LocalScenePatrolPosition.DistanceSquared(player.Actor.Position, pet.Actor.Position) > policy.SpawnRadius * policy.SpawnRadius)
            return false;
        if (admission)
        {
            reason = "eidolon-combo-shared-owner-cooldown";
            if (elapsed < player.EidolonComboCooldownUntil) return false;
            reason = "eidolon-combo-partner-busy";
            if (ActorReserved(pet) || summon.Cast is not null || summon.Forced is not null || elapsed < summon.NextAt
                || pet.Actor.BirthMotion is { } birth && elapsed < birth.EndsAt
                || summon.CoordinatedCast is { } coordinated && elapsed < coordinated.EndsAt) return false;
        }
        reason = null;
        return true;
    }

    private void BeginEidolonCombo(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.Profile.EidolonCombo is not { } combo) return;
        var owner = actors[plan.Source.ActorId];
        var pet = owner.EidolonPet!;
        var summon = pet.Summon!;
        StopOwnedSummonMotion(pet);
        summon.Forced = null; summon.ForcedTarget = null; summon.QueuedAction = null;
        summon.CoordinatedCast = new(plan.Source, plan.CastId, plan.StartedAt + plan.Profile.AnimationDuration);
        summon.LastMotionAt = elapsed;
        // Local owner-wide combo policy, supported by S554's same remaining
        // cooldown on main/sub combo entries. Recall/replacement cannot reset it.
        owner.EidolonComboCooldownUntil = plan.StartedAt + TimeSpan.FromMilliseconds(plan.Profile.CooldownTenths * 100L);
        Console.WriteLine($"[{DateTimeOffset.Now:O}] eidolon combo started: owner={plan.Source.ActorId}, "
            + $"partner={combo.Binding.PartnerClientId}, actor={pet.Actor.ActorId}, slot={combo.Eidolon.Slot}, "
            + $"skill={plan.Profile.Definition.SkillId}, cast={plan.CastId}, cooldown={plan.Profile.CooldownTenths}");
    }

    private void CancelEidolonCombo(ScenePlayerTargetSkillPlan plan)
    {
        if (plan.Profile.EidolonCombo is not { } combo || !TryControlOwner(new(combo.Eidolon.ActorId, combo.Eidolon.Incarnation), out var pet)
            || pet!.Summon is not { CoordinatedCast: { } current } summon
            || current.Owner != plan.Source || current.CastId != plan.CastId) return;
        summon.CoordinatedCast = null;
        summon.LastMotionAt = elapsed;
    }
}
