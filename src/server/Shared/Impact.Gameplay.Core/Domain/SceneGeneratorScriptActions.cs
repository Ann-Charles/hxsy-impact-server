namespace Impact.Server.Domain;

public abstract record SceneGeneratorWorldAction(uint PlacementId)
    : SceneEventAction(SceneEventCapabilities.WorldAction);

// TextIndex and the original selectors remain explicit. This family currently
// qualifies node-broadcast speech (31,24), with no invented player recipient.
public sealed record SceneGeneratorDialogue(uint GeneratorId, uint TextId, string Text, uint Audience, uint SourceMode)
    : SceneGeneratorWorldAction(GeneratorId);

// Current raw values span0..350 with dense45/90-degree families. Conversion to
// radians is a local server mapping; the independent native codec is separate.
public sealed record SceneGeneratorFaceDirection(uint GeneratorId, uint Degrees)
    : SceneGeneratorWorldAction(GeneratorId);

// SourceReferenceId addresses another biology placement, whose patrol key
// resolves the actual route. Preserve its raw mode separately from the finite
// one-way traversal chosen by this server's explicit scripted-motion policy.
public sealed record SceneGeneratorPatrol(uint GeneratorId, uint SourceReferenceId, string PatrolKey,
    ScenePatrolRoute SourceRoute) : SceneGeneratorWorldAction(GeneratorId)
{
    public IReadOnlyList<uint> ArrivalEvents => SourceRoute.Slots.Where(slot => slot.EventCandidate != 0)
        .Select(slot => checked((uint)slot.EventCandidate)).ToArray();
}
