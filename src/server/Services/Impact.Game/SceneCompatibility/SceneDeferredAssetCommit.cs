using Impact.Server.Persistence;
using Impact.Server.Runtime;
using Impact.Server.Domain;

namespace Impact.Server.Hosting;

// One bounded obligation belongs to one accepted scene action. The scene
// polls its actual completion on later ticks instead of occupying a scene gate
// or CPU worker while the same owner's preceding asset operation finishes.
internal sealed class SceneDeferredAssetCommit<T>(CharacterAssetCoordinator assets, long account, long character)
{
    private readonly object gate = new();
    private Task<T>? completion;

    internal T Resolve(Func<T> commit)
    {
        Task<T> pending;
        lock (gate)
        {
            completion ??= CharacterCommandExecution.StartDetached(async () =>
            {
                // Admission is a notification from the scene, never an awaited
                // child of the current role turn. It executes no business on
                // this continuation; the common scheduler owns the algorithm.
                await Task.Yield();
                var operation = CharacterRoleOperation.Capture(account, character, "scene-resource-obligation",
                    new { AccountId = account, CharacterId = character }, access: CharacterCommandAccess.AssetAndProfile);
                return await assets.SubmitRoleOperationAsync(operation,
                    () => Task.FromResult(commit()), expectedFailure: error => error is
                        InvalidDataException or CharacterAssetUnavailableException or OperationCanceledException);
            });
            pending = completion;
        }
        if (!pending.IsCompleted) throw new SceneAssetDependencyPendingException();
        return pending.GetAwaiter().GetResult();
    }
}
