using Impact.Server.Domain;

namespace Impact.Server.Hosting;

public sealed record PlayerProgressCommit<T>(T Result, CharacterInitialProfile Before,
    CharacterInitialProfile Profile, SceneHealthChange Health)
{
    public IReadOnlyList<InitialPlayerAbility> NewAbilities { get; init; } = [];
    public IReadOnlyList<InitialPlayerAbility> UpdatedAbilities { get; init; } = [];
}
