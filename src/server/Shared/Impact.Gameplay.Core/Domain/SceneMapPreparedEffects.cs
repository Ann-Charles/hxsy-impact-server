using Impact.Server.Protocol;

namespace Impact.Server.Domain;

// A fixed effect result retained by the actual Map reservation.
// Self items and class-change cleanup share validation, storage and publication.
public sealed class SceneMapPreparedEffects
{
    internal SharedSceneInstance Scene { get; }
    internal Guid Root { get; }
    internal CandidateEffectBatchProposal Original { get; }
    internal CandidateEffectCommitReservation Storage { get; }
    internal IReadOnlyList<CurrentEffectBuffBinding>? Bindings { get; }
    internal bool Installed;
    internal bool SceneEventsPersisted { get; init; } = true;
    public CandidateEffectBatchResult Result => Original.Result;
    public IReadOnlyDictionary<CombatEffectEntity, SceneKnownEnchantState> ProposedKnownStates => Original.ProposedKnownStates;
    public TimeSpan CapturedElapsed { get; }
    internal SceneMapPreparedEffects(SharedSceneInstance scene, Guid root,
        CandidateEffectBatchProposal original, CandidateEffectCommitReservation storage,
        IReadOnlyList<CurrentEffectBuffBinding>? bindings, TimeSpan capturedElapsed)
    { Scene = scene; Root = root; Original = original; Storage = storage; Bindings = bindings; CapturedElapsed = capturedElapsed; }
}
