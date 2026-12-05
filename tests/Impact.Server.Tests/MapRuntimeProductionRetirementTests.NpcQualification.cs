using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;

internal static partial class MapRuntimeProductionRetirementTests
{
    internal static async Task NpcQualification()
    {
        VerifyNpcActorPredicate();
        VerifyReservedNpcSource();
        await VerifyPublishedNpcMembership();
        Console.WriteLine("VERIFIED NPC narrow source: common square-range qualification, 100 unrelated players, filtered128 budget, real reservation/before-image/unpublished birth, exact leases and published AOI membership.");
    }

    private static void VerifyNpcActorPredicate()
    {
        var player = new SharedSceneActor(1, SceneActorKind.Player, 0, 0, new(10, 10), 1, 10, 10, false);
        var npc = new SharedSceneActor(2, SceneActorKind.Biology, 1, 10209, new(20, 20), 1, 1, 1, false);
        var cases = new (SharedSceneActor Player, SharedSceneActor Target, bool Visible, uint Biology, bool Allowed)[]
        {
            (player, npc, true, npc.BiologyId, true),
            (player, npc, false, npc.BiologyId, false),
            (player with { CurrentHp = 0 }, npc, true, npc.BiologyId, false),
            (player, npc with { CurrentHp = 0 }, true, npc.BiologyId, false),
            (player, npc with { Kind = SceneActorKind.Player }, true, npc.BiologyId, false),
            (player, npc with { IsOffensiveTarget = true }, true, npc.BiologyId, false),
            (player, npc, true, npc.BiologyId + 1, false),
            (player, npc with { Position = new(20.01f, 20) }, true, npc.BiologyId, false),
            (player, npc with { Position = new(float.NaN, 10) }, true, npc.BiologyId, false),
            (player with { Position = new(10, float.PositiveInfinity) }, npc, true, npc.BiologyId, false)
        };
        foreach (var item in cases)
        {
            var observation = new SharedSceneObservation(new(TimeSpan.Zero, 1, [item.Player, item.Target]), item.Player);
            var full = NpcInteractionState.ValidateTarget(observation, item.Target.ActorId, item.Visible, item.Biology);
            var narrow = NpcInteractionState.ValidateTarget(item.Player, item.Target, item.Target.ActorId, item.Visible, item.Biology);
            Require((full is not null) == item.Allowed && narrow == full,
                "NPC narrow qualification changed the established visibility, alive/kind/biology/finite or10-unit square rule.");
        }
        Require(NpcInteractionState.ValidateTarget(player, npc, npc.ActorId + 1, true) is null,
            "NPC narrow qualification borrowed a different actor's immutable image.");
    }

    private static void VerifyReservedNpcSource()
    {
        var world = new SharedSceneInstance(new("npc-narrow-source"), Enumerable.Range(1, 129)
            .Select(index => new LocalScenePlacement((uint)index, 10209, new(10, 10), InitialMaxHp: 1, InitialLevel: 1)), new Clock());
        world.UseScheduledSnapshots();
        var a = world.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var b = world.RegisterPlayer(2, 2, new(10, 10), 10, 10);
        for (uint id = 3; id <= 101; id++) world.RegisterPlayer(id, id, new(10, 10), 10, 10);
        var actors = world.Snapshot().Actors;
        var npcs = actors.Where(actor => actor.Kind == SceneActorKind.Biology).ToArray();
        var visible = npcs.Take(128).Select(actor => actor.ActorId)
            .Concat(actors.Where(actor => actor.Kind == SceneActorKind.Player).Select(actor => actor.ActorId)).ToHashSet();
        var reservation = world.TryReserveMapAction(Guid.NewGuid(), a, [])
            ?? throw new InvalidDataException("NPC narrow fixture could not reserve its actual source player.");
        IReadOnlyList<MapGameNpcFact> Capture() => reservation.Inspect(() => world.CaptureMapBusinessNpcs(a, visible));
        try
        {
            var original = Capture();
            Require(visible.Count > 128 && original.Count == 128 && original.All(fact => fact.Authority.PlayerLease == a
                && fact.Authority.Scene == world.Key && fact.Authority.Incarnation != Guid.Empty
                && fact.Authority.ActorId == fact.Actor.ActorId && fact.Authority.BiologyId == fact.Actor.BiologyId
                && fact.Actor.Attributes is null && fact.Actor.CombatCache is null && fact.Actor.OffensiveCache is null
                && fact.Actor.PatrolMotion is null && fact.Actor.AiState is null),
                "NPC source counted unrelated players against128 or lost actual lease/incarnation and bounded actor values.");
            var overflow = visible.Append(npcs[128].ActorId).ToHashSet();
            RejectBusinessSource(() => reservation.Inspect(() => world.CaptureMapBusinessNpcs(a, overflow)),
                "more than128 actual qualified NPCs without an explicit capacity diagnostic");
            Require(world.MovePlayer(b, new(11, 10)) && Capture().SequenceEqual(original),
                "An unrelated player's movement invalidated or stalled the reserved NPC source.");

            var npc = original[0];
            var entity = new CombatEffectEntity(npc.Actor.ActorId, npc.Authority.Incarnation);
            var other = world.TryReserveMapAction(Guid.NewGuid(), b, [entity])
                ?? throw new InvalidDataException("NPC isolation fixture could not reserve its unrelated source/target.");
            var installed = false;
            try
            {
                var fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var entries = (System.Collections.IDictionary)(typeof(SharedSceneInstance).GetField("actors", fields)!.GetValue(world)!);
                var sceneGate = typeof(SharedSceneInstance).GetField("gate", fields)!.GetValue(world)!;
                var target = entries[npc.Actor.ActorId]!;
                var actorProperty = target.GetType().GetProperty("Actor")!;
                other.Install(() =>
                {
                    lock (sceneGate) actorProperty.SetValue(target, npc.Actor with { Position = new(100, 100) });
                    return true;
                });
                installed = true;
                Require(Capture().Single(fact => fact.Actor.ActorId == npc.Actor.ActorId).Actor.Position == npc.Actor.Position
                    && world.Snapshot().Actors.Single(actor => actor.ActorId == npc.Actor.ActorId).Position == npc.Actor.Position,
                    "NPC narrow qualification exposed another original reservation's unpublished installed actor image.");
            }
            finally { if (installed) other.ConfirmCompletion(); else other.AbortBeforeCommit(); }
            Require(Capture().Count == 127 && Capture().All(fact => fact.Actor.ActorId != npc.Actor.ActorId),
                "NPC facts trusted stale pre-reservation AOI positions after the target moved out of range.");

            var hidden = original[1];
            var hiddenEntity = new CombatEffectEntity(hidden.Actor.ActorId, hidden.Authority.Incarnation);
            var binding = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var unpublished = (HashSet<CombatEffectEntity>)typeof(SharedSceneInstance).GetField("mapBusinessUnpublishedBirths", binding)!.GetValue(world)!;
            var hiddenGate = typeof(SharedSceneInstance).GetField("gate", binding)!.GetValue(world)!;
            lock (hiddenGate) unpublished.Add(hiddenEntity);
            try
            {
                Require(Capture().Count == 126 && !world.IsPublishedActorAlive(a, hidden.Actor.ActorId)
                    && world.Snapshot().Actors.All(actor => actor.ActorId != hidden.Actor.ActorId),
                    "NPC narrow qualification or visibility leaked a birth before its common publication.");
            }
            finally { lock (hiddenGate) unpublished.Remove(hiddenEntity); }
            RejectBusinessSource(() => reservation.Inspect(() =>
                { world.ValidateMapBusinessChange(a, new() { NpcAuthority = hidden.Authority with { Incarnation = Guid.NewGuid() } }); return true; }),
                "a substituted NPC incarnation on the original scene lease");
        }
        finally { reservation.AbortBeforeCommit(); }
        var replacement = world.RegisterPlayer(a.ActorId, 1, new(10, 10), 10, 10);
        Require(!world.IsPublishedActorAlive(a, npcs[1].ActorId) && world.IsPublishedActorAlive(replacement, npcs[1].ActorId)
            && world.TryReserveMapAction(Guid.NewGuid(), a, []) is null,
            "NPC narrow visibility borrowed a replacement player's actor number without its exact lease.");
        RejectBusinessSource(() => world.CaptureMapBusinessNpcs(a, visible), "a stale or unreserved source player lease");
    }

    private static async Task VerifyPublishedNpcMembership()
    {
        var fields = Enumerable.Repeat("", 71).ToArray();
        fields[0] = "10209"; fields[1] = "N001001"; fields[10] = "3";
        var definition = new SceneBiologyDefinition(10209, "Synthetic published NPC", null, "1", fields,
            TemplateMaxHp: 1, TemplateLevel: 1);
        var map = new SceneMapData(2, "Synthetic NPC visibility", "S002", [SceneTestData.Placement(1, definition, 10, 10)], [], []);
        var scene = ZoneSceneRuntime.CreateSharedScene(map, new Clock(), new(SpawnRadius: 20, DespawnRadius: 30));
        scene.World.UseScheduledSnapshots();
        var lease = scene.World.RegisterPlayer(1, 1, new(10, 10), 10, 10);
        var npc = scene.World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology);
        await using var output = new MemoryOutput();
        await using var view = new ZoneSceneRuntime(scene, lease);
        Require((await view.CaptureVisibleActorIdsAsync(CancellationToken.None)).Count == 0
            && !await view.IsVisibleAsync(npc.ActorId, CancellationToken.None),
            "Unsent AOI candidates were accepted as published NPC membership.");
        Require(await view.RefreshAsync(output, CancellationToken.None), "The NPC visibility fixture did not publish its actual spawn.");
        var visible = await view.CaptureVisibleActorIdsAsync(CancellationToken.None);
        Require(visible.SetEquals([npc.ActorId]) && await view.IsVisibleAsync(npc.ActorId, CancellationToken.None),
            "An actually published NPC spawn was unavailable through the batch/individual visibility entrances.");
        scene.World.MovePlayer(lease, new(100, 100));
        Require(await view.RefreshAsync(output, CancellationToken.None)
            && (await view.CaptureVisibleActorIdsAsync(CancellationToken.None)).Count == 0
            && !await view.IsVisibleAsync(npc.ActorId, CancellationToken.None) && visible.Contains(npc.ActorId),
            "Sent removal did not revoke NPC membership, or a later view update mutated the earlier independent visible set.");
        await view.DisposeAsync();
        Require((await view.CaptureVisibleActorIdsAsync(CancellationToken.None)).Count == 0,
            "A disposed NPC view retained interactable published membership.");
    }
}
