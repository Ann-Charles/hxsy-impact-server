namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    private sealed record SceneCharmSource(CombatEffectEntity Caster, CombatEffectEntity Bearer,
        CandidateCombatEffectRuntime Runtime, Guid Instance);
    private readonly Dictionary<CombatEffectEntity, List<SceneCharmSource>> charmedBiology = new();

    private static bool? CharmableBiology(Entry entry)
    {
        // A player-control branch has no admitted input-redirection owner.
        // Keep it explicitly unqualified, including monster-origin6026/2138;
        // it must not become an apparently accepted empty charm.
        if (entry.Actor.Kind != SceneActorKind.Biology) return null;
        if (!entry.Actor.IsOffensiveTarget
            || entry.Ai is null || entry.Summon is not null || entry.FixedEmitter is not null
            || entry.EidolonOwner is not null || !entry.Actor.IsAlive) return false;
        var category = entry.Placement?.CombatClassification?.TemplateCategory;
        // Current ordinary/elite/Boss categories already belong to the common
        // scene classification. Excluding Boss charm is a local control policy;
        // no unknown C_Biology bit is promoted to an immunity definition.
        return category is null ? null : category is not (4 or 11);
    }

    private bool IsCurrentCharm(SceneCharmSource source)
        => TryControlOwner(source.Bearer, out var bearer) && bearer!.Actor.IsAlive
            && TryControlOwner(source.Caster, out var caster) && caster!.Actor.IsAlive
            && !mapRetiringPlayers.Contains(new(source.Caster.ActorId, source.Caster.Incarnation))
            && source.Runtime.RegisteredOwners.Contains(source.Bearer)
            && source.Runtime.Snapshot(source.Bearer).Any(effect => effect.InstanceId == source.Instance
                && (effect.ExpiresAt is null || effect.ExpiresAt > elapsed));

    private void PruneSceneCharms()
    {
        foreach (var pair in charmedBiology.ToArray())
        {
            pair.Value.RemoveAll(source => !IsCurrentCharm(source));
            if (pair.Value.Count == 0) charmedBiology.Remove(pair.Key);
        }
    }

    private void InstallSceneCharm(CombatEffectEntity caster, CombatEffectEntity bearer,
        CandidateEffectCharmCommand command)
    {
        if (!charmedBiology.TryGetValue(bearer, out var sources)) charmedBiology.Add(bearer, sources = []);
        sources.RemoveAll(source => source.Instance == command.SourceInstance && source.Runtime == command.Runtime);
        sources.Add(new(caster, bearer, command.Runtime!, command.SourceInstance!.Value));
        if (TryControlOwner(bearer, out var entry))
        {
            // A target change must not let a captured old player hit survive.
            // Ordinary threat values stay intact for the end of the control.
            entry!.PendingAttack = null; entry.AutomaticAttack = null;
            CancelMonsterSkill(entry); scriptedNpcMelee.Remove(entry.Incarnation);
            if (scriptedNpcCombat.TryGetValue(entry.Incarnation, out var cast)) cast.Cast = null;
        }
    }

    private bool TrySelectCharmedEnemy(Entry owner, out SceneOrdinaryAiTarget? selected)
    {
        selected = null;
        var bearer = Entity(owner);
        if (!charmedBiology.TryGetValue(bearer, out var sources)) return false;
        sources.RemoveAll(source => !IsCurrentCharm(source));
        if (sources.Count == 0) { charmedBiology.Remove(bearer); return false; }
        var charm = sources[^1];
        var radius = owner.Ai?.Profile.EffectiveGuardRadius;
        if (radius is null or <= 0 || !float.IsFinite(radius.Value)) return true;
        bool Enemy(Entry entry) => entry != owner && entry.Actor.Kind == SceneActorKind.Biology
            && Entity(entry) != charm.Caster
            && entry.Actor.IsAlive && entry.Actor.IsOffensiveTarget && !entry.IsMovingInvulnerable
            && entry.Summon is null && entry.EidolonOwner is null
            && (!charmedBiology.TryGetValue(Entity(entry), out var other)
                || !other.Any(source => source.Caster == charm.Caster && IsCurrentCharm(source)))
            && LocalScenePatrolPosition.DistanceSquared(owner.Actor.Position, entry.Actor.Position) <= radius.Value * radius.Value;
        // Explicit local targeting policy: retain the controller's actually
        // selected hostile biology when eligible, otherwise take the nearest
        // qualified biology in the existing AI guard domain. Never substitute
        // a player, an owned pet or an unrelated incarnation.
        var commanded = TryResolvePlayerSelectedTargetCore(new(charm.Caster.ActorId, charm.Caster.Incarnation),
            out _, out var intended, out _);
        var victim = commanded && Enemy(intended!) ? intended
            : actors.Values.Where(Enemy).OrderBy(entry => LocalScenePatrolPosition.DistanceSquared(
                owner.Actor.Position, entry.Actor.Position)).ThenBy(entry => entry.Actor.ActorId).FirstOrDefault();
        if (victim is not null)
            selected = new(new(victim.Actor.ActorId, victim.Incarnation), victim.Actor.Position, victim.Placement?.BodyRadius ?? 0);
        return true;
    }
}
