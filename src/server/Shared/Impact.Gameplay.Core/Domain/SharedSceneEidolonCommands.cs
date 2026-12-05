using Impact.Server.Protocol;

namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed class EidolonCommandControl
    {
        // Local initial stance; automatic skills require the native toolbar's
        // explicit mode1, rather than enabling every catalog skill on spawn.
        public bool AttackEnabled { get; set; } = true;
        public HashSet<ushort> AutomaticOperations { get; } = [];
    }

    private static EidolonCommandControl EidolonControlFor(Entry owner, ushort slot)
    {
        if (!owner.EidolonControls.TryGetValue(slot, out var control))
            owner.EidolonControls[slot] = control = new();
        return control;
    }

    public bool TrySetEidolonStance(ScenePlayerLease source, EidolonStanceRequest request, out string reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            reason = "eidolon-stance-owner-or-operation-unavailable";
            if (!TryPlayer(source, out var owner) || MapActorRetiring(owner) || request.TeamSlot >= 4
                || request.Operation is not (2 or 3)) return false;
            var pet = owner.EidolonSlot == request.TeamSlot ? owner.EidolonPet : null;
            reason = "eidolon-command-participant-reserved";
            if (ActorClockReserved(owner) || pet is not null && ActorClockReserved(pet)) return false;
            // Current14083ABA0 sends2 on defense,3 on attack. This preference
            // belongs to the Map owner/slot and survives actor replacement.
            EidolonControlFor(owner, request.TeamSlot).AttackEnabled = request.Operation == 3;
            if (request.Operation == 2 && pet?.Summon is { } summon)
            {
                CancelOwnedSummonAction(pet);
                summon.CommandedTarget = null;
                StopOwnedSummonMotion(pet);
                summon.LastMotionAt = elapsed;
            }
            reason = request.Operation == 3 ? "attack-enabled" : "defense-enabled";
            return true;
        }
    }

    public bool TryCommandEidolonSkill(ScenePlayerLease source, EidolonCommandRequest request,
        out ushort skillId, out string reason)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            skillId = 0;
            reason = "eidolon-command-owner-slot-or-mode-unavailable";
            if (!TryPlayer(source, out var preferenceOwner) || MapActorRetiring(preferenceOwner)
                || request.TeamSlot >= 4 || request.Mode > 2) return false;
            var preferencePet = preferenceOwner.EidolonSlot == request.TeamSlot ? preferenceOwner.EidolonPet : null;
            reason = "eidolon-command-participant-reserved";
            if (ActorClockReserved(preferenceOwner) || preferencePet is not null && ActorClockReserved(preferencePet)) return false;
            var control = EidolonControlFor(preferenceOwner, request.TeamSlot);
            if (request.Operation == 1 && request.Mode == 1)
            {
                control.AttackEnabled = true;
                reason = "attack-enabled";
                return true;
            }
            if (request.Operation is >= 101 and <= 103 && request.Mode < 2)
            {
                if (request.Mode == 1) control.AutomaticOperations.Add(request.Operation);
                else control.AutomaticOperations.Remove(request.Operation);
                if (request.Mode == 0 && preferencePet?.Summon is { } pending
                    && pending.Profile.OwnedCommandActions.TryGetValue(request.Operation, out skillId))
                {
                    CancelOwnedSummonAction(preferencePet, skillId);
                    pending.DisabledAutomaticSkills.Add(skillId);
                }
                else if (request.Mode == 1 && preferencePet?.Summon is { } enabled
                    && enabled.Profile.OwnedCommandActions.TryGetValue(request.Operation, out skillId))
                    enabled.DisabledAutomaticSkills.Remove(skillId);
                reason = request.Mode == 0 ? "automatic-disabled" : "automatic-enabled";
                return true;
            }
            reason = "eidolon-active-owner-slot-unavailable";
            if (!TryPlayer(source, out var owner) || !owner.Actor.IsAlive || MapActorRetiring(owner)
                || owner.EidolonSlot != request.TeamSlot || owner.EidolonPet is not { Summon: { } summon } pet
                || pet.EidolonOwner != source || summon.Owner != source || !pet.Actor.IsAlive
                || !actors.TryGetValue(pet.Actor.ActorId, out var actual) || !ReferenceEquals(pet, actual)) return false;
            reason = "eidolon-command-participant-reserved";
            if (ActorClockReserved(owner) || ActorClockReserved(pet)) return false;
            reason = "eidolon-command-operation-unavailable";
            if (request.Operation == 1 && request.Mode == 2)
            {
                reason = "eidolon-command-defense-stance";
                if (!control.AttackEnabled) return false;
                reason = "eidolon-command-target-unavailable";
                if (!actors.TryGetValue(request.TargetActorId, out var commanded) || !commanded.Actor.IsAlive
                    || !commanded.Actor.IsOffensiveTarget || MapActorRetiring(commanded) || ActorClockReserved(commanded)
                    || !EidolonWithinOwnerLeash(owner, commanded.Actor.Position)) return false;
                reason = "eidolon-command-automatic-skills-disabled";
                if (control.AutomaticOperations.Count == 0) return false;
                summon.CommandedTarget = Entity(commanded);
                reason = "attack-target-selected";
                return true;
            }
            if (!summon.Profile.OwnedCommandActions.TryGetValue(request.Operation, out skillId)
                || !summon.Profile.Actions.TryGetValue(skillId, out var action)) return false;
            reason = "eidolon-command-mode-unavailable";
            // Current toolbar14083E640: modes0/1 toggle automatic selection;
            // mode2 is a cast (manual click or the client's automatic poll).
            if (request.Mode > 2) return false;
            if (request.Mode != 2) return false;
            reason = "eidolon-command-defense-stance";
            if (!control.AttackEnabled && !action.IsOwnedUtility) return false;
            reason = "eidolon-command-controlled";
            if (summon.CoordinatedCast is { } coordinated && elapsed < coordinated.EndsAt)
            { reason = "eidolon-command-coordinated-action-active"; return false; }
            if (pet.IsMovingInvulnerable || !pet.CombatControls.IsComplete
                || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoAttack) > 0
                || pet.CombatControls.Counts.GetValueOrDefault(CandidateEffectControl.NoMagic) > 0) return false;
            reason = "eidolon-command-cooldown";
            if (!OwnedSkillReady(pet, action)) return false;
            reason = "eidolon-command-already-pending";
            if (summon.Forced is not null || summon.Cast?.Action == action) return false;
            var targetId = request.TargetActorId;
            if (action.IsOwnedUtility)
            {
                if (action.Definition.TargetMode is 1 or 3) targetId = pet.Actor.ActorId;
                else if (!actors.TryGetValue(targetId, out var selected) || !FriendlyPlayers(pet, selected))
                    targetId = source.ActorId;
            }
            reason = "eidolon-command-target-unavailable";
            if (!actors.TryGetValue(targetId, out var target) || !target.Actor.IsAlive || MapActorRetiring(target)
                || (action.IsOwnedUtility ? !FriendlyPlayers(pet, target) : !target.Actor.IsOffensiveTarget)
                || ActorClockReserved(target) || !EidolonWithinOwnerLeash(owner, target.Actor.Position)) return false;
            // This is a queued scene command, not a damage/success receipt.
            // The common dispatcher rechecks target incarnation and cooldown
            // before producing its real Started/CutCommitted events.
            summon.Forced = action;
            summon.ForcedTarget = Entity(target);
            summon.QueuedAction = null;
            reason = "queued";
            return true;
        }
    }

    private void CancelOwnedSummonAction(Entry pet, ushort? skill = null)
    {
        var summon = pet.Summon!;
        if (summon.Cast is { } cast && (skill is null || cast.Action.Definition.SkillId == skill))
        {
            RecordOwnedSummonSkill(pet, summon, cast, SceneOrdinaryCombatEventKind.Cancelled, -1, 0, null);
            summon.Cast = null;
        }
        if (skill is null || summon.Forced?.Definition.SkillId == skill)
        { summon.Forced = null; summon.ForcedTarget = null; }
        if (skill is null || summon.QueuedAction?.Definition.SkillId == skill) summon.QueuedAction = null;
        // A committed cut and an already started cooldown are never undone.
    }

    private bool OwnedSkillReady(Entry pet, SceneMonsterSkillAction action)
        => elapsed >= pet.MonsterCooldowns.GetValueOrDefault(checked((ushort)action.Definition.SkillId))
            && (action.Definition.SharedCooldownKey == 0
                || elapsed >= pet.MonsterGroupCooldowns.GetValueOrDefault(action.Definition.SharedCooldownKey));
}
