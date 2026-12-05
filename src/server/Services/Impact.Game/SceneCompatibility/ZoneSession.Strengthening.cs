using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;

namespace Impact.Server.Hosting;

public sealed partial class ZoneSession
{
    private StrengtheningResult ExecuteStrengtheningMutation(StrengtheningRequest request, out bool scenePublished)
    {
        var published = false;
        var result = ExecuteCombatEquipmentMutation(() =>
        {
            (InventorySlot Equipment, InventorySlot Material) Resolve(InventorySnapshot current) =>
                (Map(current, StrengtheningPackets.EquipmentAddress(request)),
                 Map(current, StrengtheningPackets.MaterialAddress(request)));
            SceneHealthCommit<StrengtheningResult>? commit;
            bool accepted;
            if (progress.DatabasePath.Assets is { } assets)
            {
                if (weaponResources is null)
                    throw new StrengtheningOperationException(StrengtheningError.UnsupportedEquipment);
                accepted = sharedScene.TryCommitPlayerMemoryEquipment(sceneLease, (actor, percent, sceneProfile) =>
                {
                    StrengtheningResult? proposal = null;
                    var strengthened = assets.Mutate(character.AccountId, character.Id, context =>
                    {
                        var mutation = strengthening!.Preview(context.State, character.Id, Resolve,
                            request.Quantity, request.TargetLevel, weaponResources, FuryPercentages(percent), actor.CurrentHp,
                            sceneProfile.ProjectCurrentHp);
                        proposal = mutation.Result;
                        return mutation;
                    }, commitMemory: accept => sceneProfile.Commit(proposal!.Profile, accept));
                    return new ScenePersistedHealth<StrengtheningResult>(strengthened,
                        strengthened.Profile.CurrentHp, strengthened.Profile.MaxHp, strengthened.Profile);
                }, out commit);
            }
            else
            {
                // Compatibility storage keeps all SQL in one transaction and
                // only reserves this role while the scene gate is released.
                accepted = sharedScene.TryCommitPlayerEquipment(sceneLease, (_, percent) =>
                {
                    var strengthened = strengthening!.StrengthenResolved(character.AccountId, character.Id, Resolve,
                        request.Quantity, request.TargetLevel, weaponResources, ProjectRuntimeHp, FuryPercentages(percent));
                    return new ScenePersistedHealth<StrengtheningResult>(strengthened,
                        strengthened.Profile.CurrentHp, strengthened.Profile.MaxHp, strengthened.Profile);
                }, out commit);
            }
            if (!accepted)
                throw new CharacterAssetUnavailableException("Strengthening requires the current available player resource reservation.");
            published = commit!.ScenePublished;
            var strengthenedResult = commit.Result;
            var applied = commit.AppliedProfile ?? strengthenedResult.Profile;
            snapshot = strengthenedResult.After;
            profile = applied;
            if (strengthenedResult.EquipmentReceipt is not { } equipment)
                return strengthenedResult with { Profile = applied };
            equipment = equipment with { Profile = applied, AttributesChanged = true };
            RememberCombatEquipment(equipment);
            return strengthenedResult with { Profile = applied, EquipmentReceipt = equipment };
        });
        scenePublished = published;
        return result;
    }
}
