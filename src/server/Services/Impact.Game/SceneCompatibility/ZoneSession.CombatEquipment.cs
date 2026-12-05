using Impact.Server.Domain;
using Impact.Server.Persistence;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private readonly object combatEquipmentGate = new();
    private CharacterInitialProfile? projectedEquipmentProfile;
    private InventorySnapshot? projectedEquipmentInventory;
    private WeaponAttributePercentages? projectedEquipmentPercentages;
    private PlayerWeaponResourceReceipt? projectedEquipment;
    private int combatEquipmentMutations;

    private T ExecuteCombatEquipmentMutation<T>(Func<T> mutation)
    {
        Interlocked.Increment(ref combatEquipmentMutations);
        try { return mutation(); }
        finally { Interlocked.Decrement(ref combatEquipmentMutations); }
    }

    private InventoryMoveResult ExecuteInventoryEquipmentMutation(
        Func<WeaponAttributePercentages, Func<CharacterInitialProfile, uint>, Action<CharacterInitialProfile, Action>?, InventoryMoveResult> mutation,
        out bool scenePublished)
    {
        var published = false;
        var result = ExecuteCombatEquipmentMutation(() =>
        {
            SceneHealthCommit<InventoryMoveResult>? commit;
            bool accepted;
            if (progress.DatabasePath.Assets is not null)
            {
                accepted = sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (_, furyPercent, scope) =>
                {
                    var moved = mutation(FuryPercentages(furyPercent), scope.ProjectCurrentHp,
                        (profile, acceptAssets) => scope.Commit(profile, acceptAssets));
                    var projected = moved.EquipmentReceipt! with { AttributesChanged = true };
                    return new ScenePersistedHealth<InventoryMoveResult>(moved with { EquipmentReceipt = projected },
                        projected.Profile.CurrentHp, projected.Profile.MaxHp, projected.Profile);
                }, out commit);
            }
            else
            {
                accepted = sharedScene.TryCommitPlayerEquipment(sceneLease, (_, furyPercent) =>
                {
                    var moved = mutation(FuryPercentages(furyPercent), ProjectRuntimeHp, null);
                    var projected = moved.EquipmentReceipt! with { AttributesChanged = true };
                    return new ScenePersistedHealth<InventoryMoveResult>(moved with { EquipmentReceipt = projected },
                        projected.Profile.CurrentHp, projected.Profile.MaxHp, projected.Profile);
                }, out commit);
            }
            if (!accepted)
                throw new InventoryOperationException(InventoryError.EquipmentUnverified,
                    "The current player resource reservation is busy or unavailable.");
            published = commit!.ScenePublished;
            var moved = commit.Result;
            var receipt = moved.EquipmentReceipt! with
                { Profile = commit.AppliedProfile ?? moved.EquipmentReceipt!.Profile };
            // Update both cached views while this role's mutation guard remains
            // set. Combat cannot qualify the old gear against the new profile.
            snapshot = moved.Snapshot;
            RememberCombatEquipment(receipt);
            return moved with { EquipmentReceipt = receipt };
        });
        scenePublished = published;
        return result;
    }

    private PlayerWeaponResourceReceipt ReadCombatEquipment(float furyPercent)
    {
        // Do not acquire a scene gate while holding this cache gate. The scene
        // may call this from its own gate (Fury/first hit/incoming qualification).
        lock (combatEquipmentGate)
        {
            if (!CombatEquipmentIsCurrent())
                throw new InvalidDataException("source-equipment-snapshot-not-qualified");
            var currentProfile = profile with { CurrentHp = 0 };
            var currentInventory = snapshot;
            var percentages = FuryPercentages(furyPercent);
            if (projectedEquipment is null || projectedEquipmentProfile != currentProfile
                || projectedEquipmentPercentages != percentages || projectedEquipmentInventory is null
                || !ReferenceEquals(projectedEquipmentInventory, currentInventory)
                    && !CombatEquipment(projectedEquipmentInventory).SequenceEqual(CombatEquipment(currentInventory)))
            {
                projectedEquipment = weaponResources!.ProjectSnapshot(profile, currentInventory, percentages);
                projectedEquipmentProfile = currentProfile;
                projectedEquipmentInventory = currentInventory;
                projectedEquipmentPercentages = percentages;
            }
            // Bag mutations update the authoritative inventory view without
            // rebuilding equipment contributions or retaining an old bag receipt.
            projectedEquipmentInventory = currentInventory;
            return projectedEquipment with { Before = currentInventory, After = currentInventory };
        }
    }

    private PlayerWeaponResourceReceipt ExecuteOwnedEquipmentMutation(IReadOnlyList<uint> templates)
        => ExecuteCombatEquipmentMutation(() =>
        {
            var assets = inventory.DatabasePath.Assets
                ?? throw new InvalidOperationException("Memory task equipment requires character assets.");
            if (weaponResources is null)
                throw new InventoryOperationException(InventoryError.EquipmentUnverified, "Task equipment attributes are unavailable.");
            if (!sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (_, percent, scope) =>
            {
                PlayerWeaponResourceReceipt? proposal = null;
                var result = assets.Mutate(character.AccountId, character.Id, context =>
                {
                    var before = context.State.Inventory;
                    var after = inventory.PlanEquipOwnedTemplates(context, character.Id, templates);
                    var rebuilt = weaponResources.RecalculateSnapshot(context.State.Profile, before, after,
                        FuryPercentages(percent), scope.ProjectCurrentHp);
                    proposal = rebuilt.Receipt with { AttributesChanged = true };
                    return new CharacterAssetMutation<PlayerWeaponResourceReceipt>(after, rebuilt.PersistentProfile, proposal)
                    { Changed = !before.Items.SequenceEqual(after.Items) || rebuilt.PersistentProfile != context.State.Profile };
                }, commitMemory: accept => scope.Commit(proposal!.Profile, accept));
                return new ScenePersistedHealth<PlayerWeaponResourceReceipt>(result,
                    result.Profile.CurrentHp, result.Profile.MaxHp, result.Profile);
            }, out var committed))
                throw new CharacterAssetUnavailableException("Task equipment requires the current player resource owner.");
            var receipt = committed!.Result with { Profile = committed.AppliedProfile ?? committed.Result.Profile };
            RememberCombatEquipment(receipt);
            return receipt;
        });
}
