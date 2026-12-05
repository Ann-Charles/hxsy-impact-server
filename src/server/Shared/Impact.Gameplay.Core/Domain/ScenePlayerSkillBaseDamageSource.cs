namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillBaseDamageContext(ScenePlayerLease Source,
    SceneBiologyCombatTarget Target, CandidatePlayerSkillDamageInputs Spell,
    CandidatePlayerSkillAttacker Attacker, PlayerOffensiveCacheSnapshot SourceCache, TimeSpan At);

// Resolve at first impact after equipment/resource commits. Providers must
// qualify current field semantics and owner values; source-table WORD width
// alone does not establish the candidate AttrPlus/group semantic mapping.
public sealed record ScenePlayerSkillBaseDamageSource(
    Func<ScenePlayerSkillBaseDamageContext, CandidatePlayerSkillBaseDamageModifiers?> Resolve,
    string Provenance);
