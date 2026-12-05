namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    // Called under the role gate. Pure proposals see stable reserved IDs, but
    // rejection and Changed=false consume none. The common admission commits
    // ID consumption together with the accepted asset sequence.
    private sealed class IdentityProposal : IDisposable
    {
        private readonly CharacterAssetCoordinator owner;
        private readonly Entry entry;
        private Queue<long>.Enumerator items, ground;
        private int itemCount, groundCount;

        internal IdentityProposal(CharacterAssetCoordinator owner, Entry entry)
        {
            this.owner = owner; this.entry = entry;
            items = entry.Instances.GetEnumerator(); ground = entry.GroundIds.GetEnumerator();
        }

        internal long AllocateItem()
        {
            if (!items.MoveNext()) return Exhausted("Inventory");
            itemCount++; return items.Current;
        }
        internal long AllocateGround()
        {
            if (!ground.MoveNext()) return Exhausted("Ground");
            groundCount++; return ground.Current;
        }
        private long Exhausted(string kind)
        {
            if (entry.Refilling is null) entry.Refilling = owner.Refill(entry);
            throw new CharacterAssetUnavailableException($"{kind} IDs require replenishment.");
        }
        internal void Commit()
        {
            for (var i = 0; i < itemCount; i++) entry.Instances.Dequeue();
            for (var i = 0; i < groundCount; i++) entry.GroundIds.Dequeue();
        }
        internal AssetIdentityReservation Capture()
            => new(Array.AsReadOnly(entry.Instances.Take(itemCount).ToArray()),
                Array.AsReadOnly(entry.GroundIds.Take(groundCount).ToArray()));
        public void Dispose() { items.Dispose(); ground.Dispose(); }
    }

    private sealed record AssetIdentityReservation(IReadOnlyList<long> Items, IReadOnlyList<long> Ground);

    private static void ConsumeIdentities(Entry entry, AssetIdentityReservation reserved)
    {
        if (!entry.Instances.Take(reserved.Items.Count).SequenceEqual(reserved.Items)
            || !entry.GroundIds.Take(reserved.Ground.Count).SequenceEqual(reserved.Ground))
            throw new CharacterAssetVersionConflictException("The original common proposal's reserved ID prefix changed.");
        for (var i = 0; i < reserved.Items.Count; i++) entry.Instances.Dequeue();
        for (var i = 0; i < reserved.Ground.Count; i++) entry.GroundIds.Dequeue();
    }
}
