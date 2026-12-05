namespace Impact.Server.Domain;

// Cast movement is independent of the hit result and does not install the
// parent Buff. The scene owns collision, coordinates and native publication.
public sealed record ScenePlayerSkillMovementSource(CandidateCombatEffectRuntime Runtime,
    IReadOnlyList<uint> EffectIds, string Provenance)
{
    public bool RunsDuringSkillAction { get; init; }
    public uint? ConcurrentActionVisual { get; init; }
}
