namespace Impact.Server.Persistence;

internal static class CharacterAssetMutationProjection
{
    internal static CharacterAssetMutation<TResult> Project<T, TResult>(this CharacterAssetMutation<T> proposal, Func<T, TResult> project)
        => new(proposal.Inventory, proposal.Profile, project(proposal.Result))
        {
            Changed = proposal.Changed, Deaths = proposal.Deaths, GroundAdded = proposal.GroundAdded,
            GroundRemoved = proposal.GroundRemoved, Recovery = proposal.Recovery, Location = proposal.Location,
            Quests = proposal.Quests, Appearance = proposal.Appearance, StrengtheningOperations = proposal.StrengtheningOperations
        };
}
