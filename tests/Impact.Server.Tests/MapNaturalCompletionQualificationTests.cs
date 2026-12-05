using System.Reflection;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Service.Contracts;

internal static class MapNaturalCompletionQualificationTests
{
    internal static void Run()
    {
        var game = Identity(ServiceKind.Game); var map = Identity(ServiceKind.Map);
        var scene = new SceneInstanceIdentity("natural-owner-split", 0, 1, map);
        var ownerA = new CharacterOwnerIdentity(new(1, 101), game, 1, "owner-a");
        var ownerB = new CharacterOwnerIdentity(new(2, 102), game, 1, "owner-b");
        var sourceType = typeof(MapRuntime).Assembly.GetType("Impact.Map.Runtime.MapNaturalEventSource", true)!;
        var source = (ISceneDeathRewardAdmission)Activator.CreateInstance(sourceType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
            [scene, new Dictionary<uint, MonsterRewardDefinition> { [1] = new(1, 0, [], []) }, null], null)!;
        var world = new SharedSceneInstance(new(scene.MapKey),
            [new(1, 1, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10)]);
        world.SetDeathRewardAdmission(source);
        var incarnationA = Guid.NewGuid(); var incarnationB = Guid.NewGuid();
        var a = world.RegisterPlayer(11, ownerA.Key.CharacterId, new(0, 0), 100, 100, preparedIncarnation: incarnationA);
        var b = world.RegisterPlayer(12, ownerB.Key.CharacterId, new(0, 0), 100, 100, preparedIncarnation: incarnationB);
        var actorA = new SceneActorIdentity(scene, a.ActorId, a.Token, incarnationA);
        var actorB = new SceneActorIdentity(scene, b.ActorId, b.Token, incarnationB);
        var bind = sourceType.GetMethod("BindOwner", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bind.Invoke(source, [actorA, ownerA]); bind.Invoke(source, [actorB, ownerB]);
        var target = world.Snapshot().Actors.Single(value => value.Kind == SceneActorKind.Biology);
        Require(world.TryDamage(a, target.ActorId, 1, 1).Change is { AfterHp: 9 }, "Actual first tap failed.");
        Require(world.TryDamage(b, target.ActorId, 9, 1).Change is { AfterHp: 0, Death: not null }, "Actual other-owner final hit failed.");
        var events = (IReadOnlyList<MapNaturalDeath>)sourceType.GetMethod("Read", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(source, [0L])!;
        Require(events.Count == 2, "Real Map source did not split first-hit rewards from final-hit task credit.");
        var reward = events.Single(value => !value.TaskOnly); var task = events.Single(value => value.TaskOnly);
        Require(reward.RewardOwner == ownerA && reward.Death.KillerLease == b && reward.Death.RewardOwnerCharacterId == ownerA.Key.CharacterId
            && task.RewardOwner == ownerB && task.Death.KillerLease == b && task.FixedDrops.Count == 0,
            "The actual split sources changed their original recipient or killer.");
        var admissionA = new MapActorAdmission(actorA, ownerA, 0, new string('a', 64));
        var admissionB = new MapActorAdmission(actorB, ownerB, 0, new string('b', 64));
        var rootA = Root(ownerA, actorA); var rootB = Root(ownerB, actorB);
        MapNaturalCompletionQualification.Require(reward, rootA, admissionA);
        MapNaturalCompletionQualification.Require(task, rootB, admissionB);
        Reject(() => MapNaturalCompletionQualification.Require(reward, rootB, admissionB));
        Reject(() => MapNaturalCompletionQualification.Require(task, rootA, admissionA));
        Reject(() => MapNaturalCompletionQualification.Require(reward, Root(ownerA, actorB), admissionB));
        Reject(() => MapNaturalCompletionQualification.Require(reward, rootA, admissionA with { Owner = ownerB }));
        Reject(() => MapNaturalCompletionQualification.Require(reward with { Scene = new("other-scene", 0, 1, map) }, rootA, admissionA));
        var untapped = reward with { Death = reward.Death with { RewardOwnerCharacterId = null, KillerLease = a } };
        MapNaturalCompletionQualification.Require(untapped, rootA, admissionA);
        Reject(() => MapNaturalCompletionQualification.Require(untapped with { Death = untapped.Death with { KillerLease = b } }, rootA, admissionA));
        MapNaturalCompletionQualification.Require(reward with { Death = reward.Death with { KillerLease = a } }, rootA, admissionA);
        Console.WriteLine("Map natural completion: actual A first-hit/B final-hit split accepts A reward + B task; same-owner/fallback pass; wrong recipient, admission, scene and killer fallback reject.");
    }
    private static CommonOperationIdentity Root(CharacterOwnerIdentity owner, SceneActorIdentity actor)
        => new(Guid.NewGuid(), Guid.NewGuid(), owner, actor, new("map/naturalreward", 1, 1, new string('c', 64), 1), CommonConsistency.OrdinaryMemory, null);
    private static ServiceInstanceIdentity Identity(ServiceKind kind) => new(kind, Guid.NewGuid(), Guid.NewGuid());
    private static void Reject(Action action)
    { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Changed natural completion was accepted."); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
