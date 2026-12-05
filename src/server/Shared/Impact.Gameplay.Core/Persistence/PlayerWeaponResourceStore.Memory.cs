using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class PlayerWeaponResourceStore
{
    // One canonical rebuild per cold Game asset owner. An already qualified
    // owner reuses its installed immutable plan; ordinary requests do not scan
    // the equipment/passive catalogs again merely to fill runtime metadata.
    public CharacterInitialProfile EnsurePermanentAttributeBaseline(long accountId, long characterId)
    {
        if (!databasePath.IsArchive) return Recalculate(accountId, characterId).Profile;
        if (databasePath.Assets?.Commands.CurrentExecution is null)
            return Impact.Server.Persistence.Archive.ArchiveMemoryOperation.Run(databasePath, accountId, characterId,
                () => EnsurePermanentAttributeBaseline(accountId, characterId));
        if (databasePath.Assets.TryRead(accountId, characterId, out var observed)
            && observed!.Profile.AttributeBuildPlan is { Sources.Count: > 0 }) return observed.Profile;
        Recalculate(accountId, characterId);
        if (!databasePath.Assets.TryRead(accountId, characterId, out var qualified)
            || qualified!.Profile.AttributeBuildPlan is not { Sources.Count: > 0 })
            throw new InvalidDataException("The actual Game asset owner did not install its canonical permanent attribute baseline.");
        return qualified.Profile;
    }

    // Shared by in-memory equipment, strengthening and other instance changes.
    // The caller owns the role proposal. Any HP projection must be a captured,
    // memory-only observation; this method never opens a business transaction.
    public (CharacterInitialProfile PersistentProfile, PlayerWeaponResourceReceipt Receipt) RecalculateSnapshot(
        CharacterInitialProfile profile, InventorySnapshot before, InventorySnapshot after,
        WeaponAttributePercentages? active = null, Func<CharacterInitialProfile, uint>? healthProjection = null)
    {
        if (profile.MaxHp == 0) throw new InvalidDataException("Weapon resources require a valid current maximum HP.");
        var projected = ProjectSnapshot(profile, after, active);
        var durable = active is null ? projected.Profile : Calculate(profile, after, null).Profile;
        if (healthProjection is not null) projected = ProjectSnapshotHealth(projected, healthProjection);
        var receipt = projected with
        {
            Before = before, After = after,
            AttributesChanged = AttributesDiffer(profile, projected.Profile, ignoreCurrentHp: true),
            PersistentAttributesChanged = AttributesDiffer(profile, durable, ignoreCurrentHp: true)
        };
        return (durable, receipt);
    }
}
