using System.Collections;
using System.Reflection;
using Impact.Server.Domain;

// Pure scene-memory selection contracts; no persistent account, DB, service or native input.
internal static class SceneSelectedTargetIdentityTests
{
    public static async Task Run()
    {
        VerifySelectionGenerationAndInvalidInput();
        VerifyPublishedIdentityAndStaleInput();
        VerifyOwnerLeaseAndRetirement();
        VerifySameIdReplacement();
        VerifyTargetDeathAndOwnerDeath();
        await SceneSelectedTargetPublicationTests.Run();
    }

    private static void VerifySelectionGenerationAndInvalidInput()
    {
        var (world, owner, first, second, neutral) = Create();
        world.SetPlayerSummonTarget(owner, first.ActorId);
        var initial = Selected(world, owner);
        Require(initial.Target == first && initial.Generation > 0, "Selection did not retain the exact combat identity.");
        world.SetPlayerSummonTarget(owner, first.ActorId);
        Require(Selected(world, owner) == initial, "Repeated selection of one identity changed its generation.");
        world.SetPlayerSummonTarget(owner, second.ActorId);
        var changed = Selected(world, owner);
        Require(changed.Target == second && changed.Generation > initial.Generation
            && !world.IsPlayerSelectedTargetCurrent(owner, initial), "Retargeting retained the original capture.");
        world.SetPlayerSummonTarget(owner, 0);
        Empty(world, owner);
        world.SetPlayerSummonTarget(owner, second.ActorId);
        Require(Selected(world, owner).Generation > changed.Generation
            && !world.IsPlayerSelectedTargetCurrent(owner, changed), "Clear/reselect resurrected the old capture.");
        foreach (var invalid in new[] { uint.MaxValue, neutral, owner.ActorId })
        {
            world.SetPlayerSummonTarget(owner, first.ActorId);
            world.SetPlayerSummonTarget(owner, invalid);
            Empty(world, owner);
        }
    }

    private static void VerifyPublishedIdentityAndStaleInput()
    {
        var (world, owner, first, second, _) = Create();
        var published = new HashSet<CombatEffectEntity> { first, second };
        world.UpdatePlayerSelectedTargetInterest(owner, published);
        world.SetPlayerSummonTarget(owner, first.ActorId, published);
        var original = Selected(world, owner);
        published.Clear();
        Require(world.IsPlayerSelectedTargetCurrent(owner, original), "The scene retained a mutable caller interest set.");
        world.UpdatePlayerSelectedTargetInterest(owner, new HashSet<CombatEffectEntity> { second });
        Empty(world, owner);
        // A C18447 snapshot captured before removal must not overwrite the
        // view's newer successful membership or restore its old choice.
        world.SetPlayerSummonTarget(owner, first.ActorId, new HashSet<CombatEffectEntity> { first, second });
        Empty(world, owner);
        world.SetPlayerSummonTarget(owner, second.ActorId, new HashSet<CombatEffectEntity> { second });
        Require(Selected(world, owner).Target == second, "The current published identity was rejected.");
        world.SetPlayerSummonTarget(owner, second.ActorId,
            new HashSet<CombatEffectEntity> { new(second.ActorId, Guid.NewGuid()) });
        Empty(world, owner);
        world.SetPlayerSummonTarget(owner, first.ActorId);
        Empty(world, owner);
        world.UpdatePlayerSelectedTargetInterest(owner, new HashSet<CombatEffectEntity> { first });
        world.SetPlayerSummonTarget(owner, first.ActorId, new HashSet<CombatEffectEntity> { first });
        Require(Selected(world, owner).Generation > original.Generation, "AOI removal/re-entry reused an invalidated generation.");
    }

    private static void VerifyOwnerLeaseAndRetirement()
    {
        var (world, oldOwner, first, second, _) = Create();
        world.SetPlayerSummonTarget(oldOwner, first.ActorId);
        var original = Selected(world, oldOwner);
        var owner = world.RegisterPlayer(oldOwner.ActorId, 1, new(0, 0), 100, 100);
        world.SetPlayerSummonTarget(owner, second.ActorId);
        var current = Selected(world, owner);
        Require(owner.Token != oldOwner.Token && !world.IsPlayerSelectedTargetCurrent(oldOwner, original),
            "A reconnect inherited the retired owner's choice.");
        world.SetPlayerSummonTarget(oldOwner, first.ActorId, new HashSet<CombatEffectEntity> { first });
        world.UpdatePlayerSelectedTargetInterest(oldOwner, new HashSet<CombatEffectEntity>());
        Require(Selected(world, owner) == current, "An old owner lease changed the replacement's selection.");
        Require(world.FreezeMapPlayerRetirement(owner), "The current owner could not enter Map retirement.");
        Empty(world, owner);
        world.SetPlayerSummonTarget(owner, first.ActorId);
        Empty(world, owner);

        var (otherWorld, leaving, target, _, _) = Create();
        otherWorld.SetPlayerSummonTarget(leaving, target.ActorId);
        Require(otherWorld.UnregisterPlayer(leaving), "Unregister did not retire the actual owner.");
        Empty(otherWorld, leaving);
        var rejoined = otherWorld.RegisterPlayer(leaving.ActorId, 1, new(0, 0), 100, 100);
        Empty(otherWorld, rejoined);
    }

    private static void VerifySameIdReplacement()
    {
        var (world, owner, first, _, _) = Create();
        world.SetPlayerSummonTarget(owner, first.ActorId);
        var original = Selected(world, owner);
        var (replacementWorld, _, replacement, _, _) = Create();
        Require(first.ActorId == replacement.ActorId && first.Incarnation != replacement.Incarnation,
            "The replacement boundary did not contain two actual incarnations of one actor ID.");
        // Public allocators never rewind IDs. Replace only this isolated test's
        // live entry to exercise the otherwise defensive same-ID boundary.
        Entries(world)[first.ActorId] = Entries(replacementWorld)[replacement.ActorId];
        Require(!world.IsPlayerSelectedTargetCurrent(owner, original), "A same-ID new incarnation inherited an old capture.");
        Empty(world, owner);
        world.UpdatePlayerSelectedTargetInterest(owner, new HashSet<CombatEffectEntity> { first });
        world.SetPlayerSummonTarget(owner, replacement.ActorId, new HashSet<CombatEffectEntity> { first });
        Empty(world, owner);
        world.UpdatePlayerSelectedTargetInterest(owner, new HashSet<CombatEffectEntity> { replacement });
        world.SetPlayerSummonTarget(owner, replacement.ActorId, new HashSet<CombatEffectEntity> { replacement });
        var current = Selected(world, owner);
        Require(current.Target == replacement && current.Generation > original.Generation,
            "A freshly published new identity did not require a fresh selection.");
    }

    private static void VerifyTargetDeathAndOwnerDeath()
    {
        var (world, owner, first, second, _) = Create();
        world.SetPlayerSummonTarget(owner, first.ActorId);
        var original = Selected(world, owner);
        Require(world.TryDamage(owner, first.ActorId, 100, 10).Change is { AfterHp: 0 }, "Target death did not commit.");
        Require(!world.IsPlayerSelectedTargetCurrent(owner, original), "A dead target retained its capture.");
        world.SetPlayerSummonTarget(owner, first.ActorId);
        Empty(world, owner);
        world.SetPlayerSummonTarget(owner, second.ActorId);
        Require(world.TryCommitPlayerHealth(owner, actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _),
            "Owner death did not commit.");
        Empty(world, owner);
    }

    private static (SharedSceneInstance World, ScenePlayerLease Owner, CombatEffectEntity First,
        CombatEffectEntity Second, uint Neutral) Create()
    {
        var world = new SharedSceneInstance(new("selected-target-identity"),
            [new(1, 1, new(1, 0), IsOffensiveTarget: true, InitialMaxHp: 100),
                new(2, 2, new(2, 0), IsOffensiveTarget: true, InitialMaxHp: 100),
                new(3, 3, new(3, 0), InitialMaxHp: 100)]);
        world.UseScheduledSnapshots();
        var owner = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        var actors = world.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology)
            .OrderBy(actor => actor.PlacementId).ToArray();
        CombatEffectEntity Entity(SharedSceneActor actor)
        {
            Require(world.TryGetBiologyCombatTarget(owner, actor.ActorId, out var target), "Missing actual target incarnation.");
            return new(actor.ActorId, target!.Incarnation);
        }
        return (world, owner, Entity(actors[0]), Entity(actors[1]), actors[2].ActorId);
    }

    private static IDictionary Entries(SharedSceneInstance world) => (IDictionary)typeof(SharedSceneInstance)
        .GetField("actors", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(world)!;

    private static SceneSelectedTarget Selected(SharedSceneInstance world, ScenePlayerLease owner)
    {
        Require(world.TryReadPlayerSelectedTarget(owner, out var selection), "Expected a current selected target.");
        Require(world.ReadMapSelectedTarget(owner) == selection!.Target.ActorId, "GM projection bypassed the common selection.");
        return selection!;
    }

    private static void Empty(SharedSceneInstance world, ScenePlayerLease owner) =>
        Require(!world.TryReadPlayerSelectedTarget(owner, out _) && world.ReadMapSelectedTarget(owner) == 0,
            "An invalid or absent selection remained readable.");

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
