using System.Security.Cryptography;
using Impact.Persistence.Contracts;
using Impact.Server.Domain;

namespace Impact.Server.Persistence.Archive;

// Closed inventory-only transaction results. Other strict asset operations
// retain their existing recovery/loading contract until they have a typed patch.
internal static class ArchiveInventoryCommitValues
{
    internal static bool Supports(ArchiveBusinessOperation operation) => operation is
        ArchiveBusinessOperation.MallClaimPrepared or ArchiveBusinessOperation.GmGrantPrepared or ArchiveBusinessOperation.AccountBankTransferPrepared
        or ArchiveBusinessOperation.AccountCardLearn or ArchiveBusinessOperation.AccountCardEdit or ArchiveBusinessOperation.GuardianChange;

    internal static (InventorySnapshot? Before, InventorySnapshot? After) Snapshots(object? value) => value switch
    {
        ItemMallClaimResult claim when claim.Status != 0 || claim.Before is not null && claim.After is not null
            => (claim.Before, claim.After),
        GmItemGrantCommit grant => (grant.Before, grant.After),
        AccountBankCommit bank => (bank.Before, bank.After),
        AccountCardCommit cards => (cards.Before, cards.After),
        GuardianCommit => (null, null),
        _ => throw new InvalidDataException("Committed inventory operation lost its typed before/after result.")
    };

    internal static string Hash(InventorySnapshot value)
    {
        var ordered = new InventorySnapshot(value.Containers.OrderBy(row => row.Id).ToArray(),
            value.Items.OrderBy(row => row.ContainerId).ThenBy(row => row.Slot).ThenBy(row => row.InstanceId).ToArray());
        return Convert.ToHexString(SHA256.HashData(ArchiveJson.Canonicalize(ArchiveDomainJson.Encode(ordered)))).ToLowerInvariant();
    }

    internal static ArchiveInventoryCommit Create(ArchiveBusinessCall call, object? value, long version, long sequence)
    {
        var baseline = call.Baselines.Single();
        var (before, after) = Snapshots(value);
        if ((before is null) != (after is null)) throw new InvalidDataException("Incomplete committed inventory result.");
        return new(baseline, version, sequence, before is null ? null : Hash(before), after is null ? null : Hash(after));
    }
}

internal interface IStrictInventoryCommitPersistence
{
    void InventoryCommitted(ArchiveInventoryCommit commit);
}
