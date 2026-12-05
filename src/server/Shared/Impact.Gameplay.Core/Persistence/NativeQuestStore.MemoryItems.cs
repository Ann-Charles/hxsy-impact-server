using Impact.Server.Domain;

namespace Impact.Server.Persistence;

public sealed partial class NativeQuestStore
{
    // Called while assembling a single owned proposal, never as a second Mutate.
    // Readiness uses the proposed inventory/profile and any objective changes
    // already planned by that operation.
    internal CharacterAssetMutation<T> RefreshReadyMemory<T>(CharacterAssetMutationContext source,
        long account, long character, CharacterAssetMutation<T> proposal, out QuestEventCommit readiness)
    {
        var proposed = source with { State = source.State with
        { Inventory = proposal.Inventory, Profile = proposal.Profile, Quests = proposal.Quests ?? source.State.Quests } };
        var refreshed = PlanRefreshMemory(proposed, account, character);
        readiness = new(false, refreshed.Result.Changed) { ClientSnapshot = refreshed.Result.Snapshot };
        return proposal with { Quests = refreshed.Quests, Changed = proposal.Changed || refreshed.Changed };
    }
}
