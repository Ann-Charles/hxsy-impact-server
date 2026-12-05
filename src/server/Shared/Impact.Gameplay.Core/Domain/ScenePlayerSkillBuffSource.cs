using Impact.Server.Protocol;

namespace Impact.Server.Domain;

// Called under the effect-preparation guard; no transport, persistence or scene reentry.
public sealed record ScenePlayerSkillBuffSource(
    Func<CandidateEffectBatchResult, TimeSpan, IReadOnlyList<CurrentEffectBuffBinding>?> Resolve,
    string Provenance);
