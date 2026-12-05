using Impact.Persistence.Contracts;
using Impact.Server.Persistence.Archive;

namespace Impact.Server.Persistence;

public sealed partial class CharacterAssetCoordinator
{
    // Called only by the authenticated Archive gateway while the original
    // strict reservation is active. No SQL, role reacquisition or cold load.
    internal bool TryInstallStrictInventoryCommit(ArchiveBusinessCall call, ArchiveBusinessResult result, object? value)
    {
        var reservation = reservedTransaction.Value;
        if (result.InventoryCommit is not { } commit || reservation is null
            || persistence is not IStrictInventoryCommitPersistence adapter) return false;
        reservation.RequireActive(call.CharacterId);
        if (!ArchiveInventoryCommitValues.Supports(call.Operation) || result.Status != ArchiveBusinessStatus.Committed
            || result.Operation != call.Operation || result.OperationId != call.OperationId
            || result.CanonicalPayloadHash != call.CanonicalPayloadHash
            || call.Participants.Length != 1 || call.Baselines.Length != 1 || call.Baselines[0] != commit.Before
            || call.Participants[0] != commit.Before.Owner || commit.AssetVersion <= commit.Before.AssetVersion
            || commit.SavedSequence != commit.Before.SavedSequence)
            throw new InvalidDataException("Committed inventory receipt changed its original root, owner or watermark.");
        if (!entries.TryGetValue(call.CharacterId, out var entry))
            throw new CharacterAssetUnavailableException("Original strict inventory owner was retired.");
        var (before, after) = ArchiveInventoryCommitValues.Snapshots(value);
        if ((before is null) != (after is null)
            || (before is null ? commit.BeforeInventoryHash is not null || commit.AfterInventoryHash is not null
                : ArchiveInventoryCommitValues.Hash(before) != commit.BeforeInventoryHash
                    || ArchiveInventoryCommitValues.Hash(after!) != commit.AfterInventoryHash))
            throw new InvalidDataException("Committed inventory body differs from its retained receipt hashes.");
        lock (Gate(entry))
        {
            RequireAuthority(entry);
            var original = commit.Before.Owner;
            if (entry.Account != original.AccountId || entry.Character != original.CharacterId
                || entry.Account != call.AccountId || entry.Character != call.CharacterId
                || entry.Token != original.OwnerToken || entry.Epoch != original.OwnerEpoch || entry.Retired
                || entry.Inventory is null || entry.Profile is null || entry.Loading is not null
                || !entry.Paused || entry.Sequence != commit.SavedSequence
                || entry.Persisted != commit.SavedSequence || entry.Saving is not null || entry.CommonPending is not null)
                throw new CharacterAssetVersionConflictException("Committed inventory lost its exact drained Game owner baseline.");
            var alreadyInstalled = entry.Version == commit.AssetVersion;
            if (entry.Version != commit.Before.AssetVersion && !alreadyInstalled)
                throw new CharacterAssetVersionConflictException("Committed inventory cannot overwrite a newer Game asset version.");
            var expectedHash = alreadyInstalled ? commit.AfterInventoryHash : commit.BeforeInventoryHash;
            if (expectedHash is not null && ArchiveInventoryCommitValues.Hash(entry.Inventory!) != expectedHash)
                throw new CharacterAssetVersionConflictException("Committed inventory before/after state differs from Game memory.");
            var inventory = after is null ? entry.Inventory! : Freeze(after);
            RequireRetainedCapacity(entry, inventory, entry.Profile!, entry.Recovery);
            adapter.InventoryCommitted(commit);
            entry.Inventory = entry.SavedInventory = inventory;
            entry.Version = commit.AssetVersion;
            // A lost reply can have invalidated Loaded while retaining this
            // exact owner/before/version. The verified fixed result resolves it.
            entry.Loaded = true;
            // The strict transaction saved this inventory at the already
            // drained ordinary prefix; it does not invent a common sequence.
            reservation.InventoryInstalled(call.OperationId);
            return true;
        }
    }
}
