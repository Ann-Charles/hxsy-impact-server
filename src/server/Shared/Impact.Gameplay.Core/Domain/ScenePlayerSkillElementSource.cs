namespace Impact.Server.Domain;

public sealed record ScenePlayerSkillElementContext(ScenePlayerLease Source,
    SceneBiologyCombatTarget Target, short SpellElement, PlayerOffensiveCacheSnapshot SourceCache,
    TimeSpan At);

// A read-only scene/equipment/effect adapter resolves each exact incarnation
// at first impact, after attack effects and weapon resources. Returning null
// means the complete branch is unavailable; it never means all modifiers=0.
public sealed record ScenePlayerSkillElementSource(
    Func<ScenePlayerSkillElementContext, CandidatePlayerSkillElementModifiers?> Resolve,
    string Provenance);
