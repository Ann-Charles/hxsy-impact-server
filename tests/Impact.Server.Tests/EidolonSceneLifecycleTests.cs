using Impact.Server.Domain;
using Impact.Server.Protocol;

// Registered for the next centralized run; no database fixture or host restart.
internal static class EidolonSceneLifecycleTests
{
    public static Task Run()
    {
        var world = new SharedSceneInstance(new("eidolon-fixture"), []);
        world.UseScheduledSnapshots();
        var owner = world.RegisterPlayer(101, 201, new(10, 10), 100, 100);
        var first = new EidolonSceneChange(0, 7, 5, true);
        var appearance = new EidolonSceneAppearance(7, 610011, 4, 300);
        var root = world.TryReserveMapAction(Guid.NewGuid(), owner, [])!;
        root.Inspect(() => { world.ValidateMapEidolon(owner, first); return true; });
        root.Install(() => { world.InstallMapEidolon(owner, first, appearance, 0, _ => { }, root); return true; });
        Check(world.TrySnapshot(owner, out var held) && !held.Scene.Actors.Any(actor => actor.IsEidolon),
            "A one-sided installed birth became visible before common completion.");
        root.ConfirmCompletion();
        Check(world.TrySnapshot(owner, out var active) && active.Scene.Actors.Count(actor => actor.IsEidolon) == 1,
            "Completed summon did not reveal exactly one actor.");
        var old = active!.Scene.Actors.Single(actor => actor.IsEidolon);
        Check(old.BiologyId == EidolonPackets.ActorTemplate && old.OwnerActorId == owner.ActorId
            && old.Level == 5 && !old.IsOffensiveTarget, "Eidolon lost its sourced level, owner or non-offensive policy.");

        var replacement = first with { Slot = 3, PartnerClientId = 9 };
        var replace = world.TryReserveMapAction(Guid.NewGuid(), owner, world.EidolonParticipants(owner))!;
        replace.Inspect(() => { world.ValidateMapEidolon(owner, replacement); return true; });
        replace.Install(() =>
        {
            world.InstallMapEidolon(owner, replacement, appearance with { PartnerClientId = 9 }, 0, _ => { }, replace);
            return true;
        });
        Check(world.TrySnapshot(owner, out var beforeReplace) && beforeReplace.Scene.Actors.Single(actor => actor.IsEidolon).ActorId == old.ActorId,
            "Replacement removed the published old actor before joint completion.");
        replace.ConfirmCompletion();
        Check(world.TrySnapshot(owner, out var replaced) && replaced.Scene.Actors.Single(actor => actor.IsEidolon).ActorId != old.ActorId,
            "Replacement reused an actor incarnation or exposed both pets.");

        var rejected = world.TryReserveMapAction(Guid.NewGuid(), owner, world.EidolonParticipants(owner))!;
        try
        {
            rejected.Inspect(() => { world.ValidateMapEidolon(owner, first with { Summon = false }); return true; });
            throw new InvalidOperationException("Recall accepted another active slot.");
        }
        catch (InvalidDataException) { }
        rejected.AbortBeforeCommit();

        var recall = world.TryReserveMapAction(Guid.NewGuid(), owner, world.EidolonParticipants(owner))!;
        var idle = replacement with { Summon = false };
        recall.Inspect(() => { world.ValidateMapEidolon(owner, idle); return true; });
        recall.Install(() => { world.InstallMapEidolon(owner, idle, null, 0, null, recall); return true; });
        Check(world.TrySnapshot(owner, out var heldRecall) && heldRecall.Scene.Actors.Any(actor => actor.IsEidolon),
            "Recall removal escaped its unreleased joint result.");
        recall.ConfirmCompletion();
        Check(world.TrySnapshot(owner, out var recalled) && !recalled.Scene.Actors.Any(actor => actor.IsEidolon)
            && world.ReadMapEidolon(owner) is null, "Recall left a live actor or active relation.");

        var again = world.TryReserveMapAction(Guid.NewGuid(), owner, [])!;
        again.Install(() => { world.InstallMapEidolon(owner, first, appearance, 0, _ => { }, again); return true; });
        again.ConfirmCompletion();
        Check(world.DetachPlayer(owner), "Original owner could not retire.");
        var newer = world.RegisterPlayer(101, 201, new(10, 10), 100, 100);
        Check(newer.Token != owner.Token && !world.DetachPlayer(owner)
            && world.TrySnapshot(newer, out var clean) && !clean.Scene.Actors.Any(actor => actor.IsEidolon),
            "Retirement leaked a pet or stale cleanup detached the next owner generation.");
        return Task.CompletedTask;
    }
    private static void Check(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }
}
