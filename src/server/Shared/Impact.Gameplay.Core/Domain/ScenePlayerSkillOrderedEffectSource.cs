namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillOrderedDamageContext(ScenePlayerLease Source, SharedSceneActor SourceActor,
    SceneBiologyCombatTarget Target, ScenePlayerTargetSkillProfile Profile, int SliceIndex, TimeSpan At);

public sealed record ScenePlayerSkillOrderedDamageInputs(CandidatePlayerSkillAttacker Attacker,
    CandidatePlayerMeleeTarget Target, CandidatePlayerSkillElementModifiers Elements)
{
    public CandidatePlayerSkillBaseDamageModifiers? BaseDamageModifiers { get; init; }
    public AttributeCondition? Conditions { get; init; }
}

// Both adapters execute under the scene gate without mutating live owners.
// They must read execution's staged effects, not a separate runtime snapshot.
// ResolveApplications also qualifies the virtual post-damage target state.
public sealed record ScenePlayerSkillOrderedEffectSource(CandidateCombatEffectRuntime Runtime,
    Func<ScenePlayerSkillOrderedDamageContext, CandidateCombatEffectExecution, ScenePlayerSkillOrderedDamageInputs?> ResolveDamage,
    Func<ScenePlayerSkillEffectContext, CandidateCombatEffectExecution, IReadOnlyList<CandidateCombatEffectApplication>?> ResolveApplications,
    string Provenance);
