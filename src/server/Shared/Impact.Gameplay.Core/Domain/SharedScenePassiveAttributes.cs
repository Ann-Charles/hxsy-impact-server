namespace Impact.Server.Domain;

public sealed partial class SharedSceneInstance
{
    // The road owner pushes its complete active set after persistence/core
    // commit. Replacing a source is idempotent and cannot erase another owner.
    public bool ApplyPlayerAdventureRoadSources(ScenePlayerLease lease, IEnumerable<PlayerAttributeSourceUpdate> sources)
    {
        lock (gate)
        {
            RequireNoHealthTransaction();
            if (!TryPlayer(lease, out var player)) return false;
            var updates = sources.ToArray();
            if (updates.Any(u => u.Source.Kind != AttributeSourceKind.Passive
                || !u.Source.Instance.StartsWith("adventure-road/", StringComparison.Ordinal)))
                throw new InvalidDataException("adventure-road-source-owner-invalid");
            var current = updates.Select(u => u.Source).ToHashSet();
            var removals = player.AttributeFactory!.ReadSources(AttributeSourceKind.Passive)
                .Where(s => s.Instance.StartsWith("adventure-road/", StringComparison.Ordinal) && !current.Contains(s))
                .Select(s => new PlayerAttributeSourceUpdate(s, []));
            player.AttributeFactory.ApplyBatch(updates.Concat(removals));
            RefreshPlayerAttributeSnapshot(player);
            return true;
        }
    }
}
