using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    public async Task<long> BeginActorRetirementAsync(SceneActorIdentity identity, CancellationToken cancellationToken)
    {
        var actor = RequireActor(identity);
        await WaitForSceneEventWorkAsync(actor, cancellationToken).ConfigureAwait(false);
        if (actor.RecoveryWork is { } recovery) await recovery.WaitAsync(cancellationToken).ConfigureAwait(false);
        while (true)
        {
            await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (actor.FrozenNaturalPrefix is { } replay) return replay;
                if (actor.Scene.Definition.World.FreezeMapPlayerRetirement(actor.Lease))
                { actor.Retiring = true; break; }
                if (actor.Scene.Fault is not null
                    || !actor.Scene.Definition.World.TryReadPlayerState(actor.Lease, out _, out _))
                    throw new InvalidDataException("Map actor cannot freeze its exact still-owned scene lease.");
            }
            finally { actor.Commands.Release(); }
            // A bounded causal batch or its actual retained common result is
            // still pending. Do not hold the role command stream while it
            // completes, and do not treat an uncertain result as retired.
            await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }
        // A different caster can own a prepared lethal cut on a creature
        // already tapped by this role. This is a true reward dependency, and
        // is awaited without actor/scene gates before fixing the final prefix.
        while (true)
        {
            var pending = actor.Scene.Definition.World.PendingMapRetirementRewards(actor.Lease)
                .Concat(actor.Scene.Definition.World.PendingMapProducedSceneEventCompletions(actor.Lease)).Distinct().ToArray();
            if (pending.Length == 0) break;
            await Task.WhenAll(pending).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            actor.Scene.Definition.World.CompleteMapRetirementRewardFreeze(actor.Lease);
            actor.FrozenNaturalPrefix ??= actor.Scene.Events.OwnerPrefix(actor.Seed.Owner);
            return actor.FrozenNaturalPrefix.Value;
        }
        finally { actor.Commands.Release(); }
    }

    public void TrimSavedOperations(CharacterOwnerIdentity owner, IReadOnlyList<Guid> operations)
    {
        owner.Validate();
        foreach (var operation in operations)
        {
            if (!actions.TryGetValue(operation, out var action)) continue;
            if (action.Actor.Seed.Owner != owner || !action.Released && !action.Aborted)
                throw new InvalidDataException("Map saved-prefix trim cannot forget pending or differently owned action evidence.");
            actions.TryRemove(operation, out _);
            action.Actor.Costs.TryRemove(operation, out _);
        }
    }
}
