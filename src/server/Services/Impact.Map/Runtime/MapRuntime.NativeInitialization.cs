using Impact.Server.Protocol;
using Impact.Service.Contracts;

namespace Impact.Map.Runtime;

public sealed partial class MapRuntime
{
    private sealed record DeferredNativeBusiness(long InputPrefix, byte[] Plaintext);
    private const int MaximumDeferredNativeBusinessFrames = 64;
    private const long MaximumDeferredNativeBusinessBytes = 1024 * 1024;

    private static async Task<bool> DeferNativeBusinessUntilReadyAsync(ActorEntry actor,
        MapRouteBinding binding, long inputPrefix, byte[] plaintext)
    {
        await actor.Commands.WaitAsync().ConfigureAwait(false);
        try
        {
            if (actor.Ready || !actor.Active || actor.Retiring || actor.Transfer is not null) return false;
            if (actor.BusinessBinding != binding || inputPrefix < 1)
                throw new InvalidDataException("Loading business changed its exact native route or input prefix.");
            if (actor.DeferredNativeBusiness.Count >= MaximumDeferredNativeBusinessFrames
                || plaintext.LongLength + 64 > MaximumDeferredNativeBusinessBytes - actor.DeferredNativeBusinessBytes)
                throw new IOException("This actor's bounded loading business FIFO is full.");
            if (actor.DeferredNativeBusiness.TryPeek(out _) && actor.DeferredNativeBusiness.Last().InputPrefix >= inputPrefix)
                throw new InvalidDataException("Loading business input must retain its original increasing receive prefix.");
            actor.DeferredNativeBusiness.Enqueue(new(inputPrefix, plaintext.ToArray()));
            actor.DeferredNativeBusinessBytes += plaintext.LongLength + 64;
            // Transport acceptance only: no business sequence, reservation,
            // common decision, success frame or persistence root exists yet.
            return true;
        }
        finally { actor.Commands.Release(); }
    }

    private async Task DrainDeferredNativeBusinessAsync(ActorEntry actor)
    {
        while (true)
        {
            DeferredNativeBusiness? pending;
            await actor.Commands.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!actor.Ready || !actor.Active || actor.Retiring || actor.Transfer is not null
                    || !actor.DeferredNativeBusiness.TryDequeue(out pending)) return;
                actor.DeferredNativeBusinessBytes -= pending.Plaintext.LongLength + 64;
            }
            finally { actor.Commands.Release(); }
            var publication = actor.Output as IMapPublicationContext
                ?? throw new InvalidDataException("Deferred input requires its original publication prefix context.");
            using var scope = publication.BindInputPrefix(pending.InputPrefix);
            // Reuse the complete ordinary qualifier and common execution. A
            // later rejection remains a rejection under the original prefix.
            await ForwardGameBusinessAsync(actor.BusinessBinding!, pending.InputPrefix, pending.Plaintext).ConfigureAwait(false);
        }
    }

    private async Task CancelUnstartedNativeBusinessAsync(ActorEntry actor, CancellationToken cancellationToken)
    {
        DeferredNativeBusiness[] pending;
        await actor.Commands.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            pending = actor.DeferredNativeBusiness.ToArray();
            actor.DeferredNativeBusiness.Clear(); actor.DeferredNativeBusinessBytes = 0;
        }
        finally { actor.Commands.Release(); }
        foreach (var input in pending)
            log($"Map loading input canceled before business execution: character={actor.Seed.Owner.Key.CharacterId}; "
                + $"inputPrefix={input.InputPrefix}; message={new PacketReader(input.Plaintext).U16()}; no success published.");
    }
}
