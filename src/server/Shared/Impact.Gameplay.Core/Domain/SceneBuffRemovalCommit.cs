namespace Impact.Server.Domain;

// A single-use capability, created only by the scene's gated persistence
// scope. Keeping this object after the callback cannot authorize a later reward.
public sealed class SceneBuffRemovalCommit
{
    private readonly HashSet<uint> effects;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private bool active = true;
    private bool used;
    private readonly long character;
    internal SceneBuffRemovalCommit(ScenePlayerLease lease, long character, IEnumerable<uint> effects)
    { Lease = lease; this.character = character; this.effects = effects.ToHashSet(); }
    internal ScenePlayerLease Lease { get; }
    internal bool Authorized => used;
    internal void Close() => active = false;
    internal void Authorize(long characterId, IEnumerable<uint> actual)
    {
        if (!active || used || characterId != character || thread != Environment.CurrentManagedThreadId || !effects.SetEquals(actual))
            throw new InvalidDataException("Buff recycling requires the exact current single-use scene commit scope.");
        used = true;
    }
}
