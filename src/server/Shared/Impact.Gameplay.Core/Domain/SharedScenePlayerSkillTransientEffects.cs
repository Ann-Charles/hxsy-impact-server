namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillTransientEffectScope(CandidateCombatEffectRuntime Runtime, Guid ScopeId);

public sealed partial class SharedSceneInstance
{
    private readonly Dictionary<ScenePlayerLease, (ScenePlayerSkillTransientEffectScope Scope, TimeSpan Next)> pendingCastEffectCleanups = new();
    private bool advancingCastEffectCleanups;

    private void ClearPlayerSkillTransientEffects(ScenePlayerLease source, PendingPlayerTargetSkill pending)
    {
        if (pending.Plan.Profile.TransientEffects is not { } scope) return;
        var proposal = scope.Runtime.PrepareTransientEffectScopeRemoval(new(source.ActorId, source.Token), scope.ScopeId, elapsed);
        if (TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) return;
        RecordPlayerSkillFault(pending.Plan, "transient-cast-effect-cleanup-rejected");
        pendingCastEffectCleanups[source] = (scope, elapsed + TimeSpan.FromMilliseconds(250));
    }

    private void AdvancePlayerSkillTransientEffectCleanups()
    {
        if (advancingCastEffectCleanups) return;
        advancingCastEffectCleanups = true;
        try
        {
            foreach (var (source, pending) in pendingCastEffectCleanups.ToArray())
            {
                if (!TryPlayer(source, out _)) { pendingCastEffectCleanups.Remove(source); continue; }
                if (elapsed < pending.Next || PlayerEffectsReserved(source)) continue;
                var proposal = pending.Scope.Runtime.PrepareTransientEffectScopeRemoval(new(source.ActorId, source.Token), pending.Scope.ScopeId, elapsed);
                if (TryCommitCombatEffectStateCore(proposal, null, null, false, advanceActors: false)) pendingCastEffectCleanups.Remove(source);
                else pendingCastEffectCleanups[source] = pending with { Next = elapsed + TimeSpan.FromMilliseconds(250) };
            }
        }
        finally { advancingCastEffectCleanups = false; }
    }
}
