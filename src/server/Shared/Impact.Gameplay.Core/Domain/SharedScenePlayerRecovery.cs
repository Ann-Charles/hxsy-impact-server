namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    public bool TryGetFriendlySkillTarget(ScenePlayerLease source, uint targetActorId, out CombatEffectEntity target)
    {
        lock (gate)
        {
            target = default;
            if (!TryPlayer(source, out var caster) || !caster.Actor.IsAlive || !actors.TryGetValue(targetActorId, out var recipient)
                || recipient.Token is not { } token || !recipient.Actor.IsAlive || MapActorRetiring(recipient)
                || !FriendlyPlayers(caster, recipient)) return false;
            target = new(targetActorId, token); return true;
        }
    }

    public IReadOnlyList<CombatEffectEntity> SelectPlayerRecoveryRecipients(ScenePlayerLease source,
        CurrentTargetedSkillDefinition definition, CombatEffectEntity? friendlyTarget, float maximumRange)
    {
        lock (gate)
        {
            if (!TryPlayer(source, out var caster) || !caster.Actor.IsAlive)
                throw new InvalidDataException("recovery-caster-unavailable");
            if (definition.TargetMode == 3) return SelectCenteredFriendlySpellTargets(source, definition);
            if (!definition.IsFriendlyTargetEffectCast) return [new(source.ActorId, source.Token)];
            using var admission = teamMemberships.EnterAdmission();
            if (friendlyTarget is not { } friend || !TryControlOwner(friend, out var recipient)
                || !recipient!.Actor.IsAlive || recipient.Token != friend.Incarnation || MapActorRetiring(recipient)
                || !FriendlyPlayers(caster, recipient) || !float.IsFinite(maximumRange) || maximumRange < 0
                || LocalScenePatrolPosition.DistanceSquared(caster.Actor.Position, recipient.Actor.Position)
                    > (double)maximumRange * maximumRange)
                throw new InvalidDataException("recovery-exact-friendly-target-unavailable");
            return [friend];
        }
    }
}
