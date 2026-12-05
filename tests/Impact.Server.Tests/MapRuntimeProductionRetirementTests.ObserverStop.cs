using System.Reflection;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Protocol;

internal static partial class MapRuntimeProductionRetirementTests
{
    private static async Task<ZoneSceneRuntime> VerifyObserverStopRetainsCompletion(MapRuntime runtime,
        MapActorAdmission admission, SharedSceneInstance world, CharacterInitialProfile profile, CancellationToken cancellation)
    {
        // Inspect the actual retained view, rather than constructing another
        // publication authority or marking the output closed in the fixture.
        var actor = typeof(MapRuntime).GetMethod("RequireActor", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(runtime, [admission.Actor])!;
        var view = (ZoneSceneRuntime)actor.GetType().GetField("View", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(actor)!;
        var lease = new ScenePlayerLease(admission.Actor.ActorId, admission.Actor.LeaseToken);
        await runtime.StopObserverAsync(admission.Actor, cancellation);
        var output = new MemoryOutput();
        Require(!await view.RefreshAsync(output, cancellation) && output.Frames.IsEmpty,
            "Stopped Map observation still emitted periodic AOI or HP frames.");
        Require(world.TryReadPlayerState(lease, out var current, out _),
            "Stopping observation detached the actor before its accepted common sources settled.");
        var retained = current ?? throw new InvalidOperationException("Stopped observer lost its actual player state.");
        var marker = new PacketWriter(50002).U16(1).Build();
        byte[][]? group = null;
        await view.EnqueueCommittedResultAsync(profile with { CurrentHp = retained.CurrentHp, MaxHp = retained.MaxHp },
            [marker], frames => group = frames.Select(frame => frame.ToArray()).ToArray());
        Require(group is { Length: 1 } && group[0].AsSpan().SequenceEqual(marker),
            "Stopping observation disposed or fabricated completion of the accepted common result.");
        return view;
    }

    private static async Task VerifyRetiredViewIsDisposed(ZoneSceneRuntime view, CharacterInitialProfile profile)
    {
        var published = false;
        try
        {
            await view.EnqueueCommittedResultAsync(profile, [], _ => published = true);
            throw new InvalidOperationException("Final actor retirement left its old view publication authority live.");
        }
        catch (ObjectDisposedException) { }
        Require(!published, "A disposed exact actor view admitted a later publication.");
    }
}
