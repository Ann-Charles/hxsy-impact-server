using Impact.Server.Domain;

internal static class LocalSceneStateTests
{
    public static Task Run()
    {
        var actors = new SharedSceneActor[]
        {
            Biology(0xC0000002, 30, 40325, new(0, 0)), Biology(0xC0000000, 10, 10027, new(8, 0)),
            Biology(0xC0000001, 20, 40325, new(100, 0)),
            new(1, SceneActorKind.Player, 0, 0, new(0, 0), 1, 100, 100, false)
        };
        var state = new LocalSceneState(1,
            new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, MaximumVisibleActors: 2));
        var created = state.Advance(Snapshot(0, actors), new(0, 0));
        Require(created.Spawned.Count == 2 && created.Removed.Count == 0 && created.Moved.Count == 0,
            "Initial interest set is incorrect");
        Require(created.Spawned.Select(actor => actor.PlacementId).SequenceEqual(new uint[] { 30, 10 }),
            "Interest set did not prefer nearby placements");
        Require(created.Spawned.All(actor => actor.ActorId != 1 && actor.ActorId != actor.BiologyId
            && unchecked((int)actor.ActorId) < 0),
            "Scene instance identity collided with self or a template ID");
        var second = state.Advance(Snapshot(1, actors), new(12, 0));
        Require(second.Spawned.Count == 0 && second.Removed.Count == 0 && second.Moved.Count == 0,
            "Hysteresis caused an unnecessary remove or repeated spawn");
        var movedObserver = state.Advance(Snapshot(2, actors), new(100, 0));
        Require(movedObserver.Removed.Count == 2 && movedObserver.Spawned.Single().PlacementId == 20,
            "Interest view did not follow the observer");
        Require(state.Advance(Snapshot(3, actors), new(0, 0)).Spawned.Count == 0,
            "Interest re-entry reused an ID before the native fade delay elapsed");
        var returned = state.Advance(Snapshot(4, actors), new(0, 0));
        Require(returned.Spawned.Select(actor => actor.ActorId).SequenceEqual(created.Spawned.Select(actor => actor.ActorId)),
            "Re-entering interest range changed instance IDs");

        VerifyPatrolMotionView();
        VerifyRetiredFadeExpiry();
        VerifyKnownCorpseRetention();
        VerifyFullViewNearestSelection();

        var dead = actors.Select(actor => actor.Kind == SceneActorKind.Biology ? actor with { CurrentHp = 0 } : actor).ToArray();
        Require(state.Advance(Snapshot(5, dead), new(0, 0)).Removed.Count == 2,
            "A dead shared actor remained in a connection view");
        Expect<ArgumentOutOfRangeException>(() => state.Advance(Snapshot(5, actors), new(float.NaN, 0)));
        Expect<ArgumentOutOfRangeException>(() => state.Advance(Snapshot(2, actors), new(0, 0)));
        Expect<ArgumentOutOfRangeException>(() => new LocalSceneState(1,
            new LocalScenePolicy(SpawnRadius: 20, DespawnRadius: 10)));
        VerifyPatrolSlots();
        VerifyAppearance();
        Require(!LocalScenePatrol.ShouldSendMovement(new(0, 0), new(.9f, 0)), "A sub-unit move bypassed the client threshold");
        Require(LocalScenePatrol.ShouldSendMovement(new(0, 0), new(1.4f, 0)), "Accumulated movement was discarded");
        Require(LocalScenePatrol.ShouldSendMovement(new(0, 0), new(.75f, .75f)), "Diagonal movement used component thresholds");
        return Task.CompletedTask;
    }

    private static SharedSceneActor Biology(uint actor, uint placement, uint biology, ScenePoint position) =>
        new(actor, SceneActorKind.Biology, placement, biology, position, 1, 1, 1, true);

    private static void VerifyFullViewNearestSelection()
    {
        var policy = new LocalScenePolicy(SpawnRadius: 10, DespawnRadius: 15, MaximumVisibleActors: 2);
        var first = Biology(0xC0000010, 10, 40325, new(8, 0));
        var far = Biology(0xC0000011, 11, 40325, new(9, 0));
        var near = Biology(0xC0000012, 12, 41071, new(1, 0));
        var state = new LocalSceneState(1, policy);
        Require(state.Advance(Snapshot(0, [first, far]), new(0, 0)).Spawned.Count == 2,
            "Capacity fixture did not fill its published view.");
        var replaced = state.Advance(Snapshot(.1, [far, near, first]), new(0, 0));
        Require(replaced.Removed.SequenceEqual(new[] { far.ActorId })
            && replaced.Spawned.Select(actor => actor.ActorId).SequenceEqual(new[] { near.ActorId })
            && replaced.Moved.Count == 0 && state.VisibleActors.Count == 2,
            "A full view starved the closer new birth or published an unmatched replacement.");
        var unchanged = state.Advance(Snapshot(.2, [first, near, far]), new(0, 0));
        Require(unchanged.Spawned.Count == 0 && unchanged.Removed.Count == 0 && unchanged.Moved.Count == 0,
            "Unchanged ranked membership repeated a remove or spawn after snapshot order changed.");
        first = first with { Position = new(.5f, 0) };
        far = far with { Position = new(.25f, 0) };
        var fading = state.Advance(Snapshot(.3, [far, near, first]), new(0, 0));
        Require(fading.Spawned.Count == 0 && fading.Removed.Count == 0
            && fading.Moved.Select(actor => actor.ActorId).SequenceEqual(new[] { first.ActorId }),
            "A nearer removed actor bypassed native fade delay or retained motion was lost.");
        var reentered = state.Advance(Snapshot(2.1, [far, near, first]), new(0, 0));
        Require(reentered.Removed.SequenceEqual(new[] { near.ActorId })
            && reentered.Spawned.Select(actor => actor.ActorId).SequenceEqual(new[] { far.ActorId })
            && reentered.Moved.Count == 0,
            "An exact fade deadline did not admit the same nearer incarnation and retire the farther one.");
        var left = state.Advance(Snapshot(2.2, [far, near, first]), new(100, 0));
        Require(left.Removed.SequenceEqual(new[] { first.ActorId, far.ActorId }) && state.VisibleActors.Count == 0,
            "Leaving the full view lost deterministic removal ordering.");
        Require(state.Advance(Snapshot(3, [far, near, first]), new(0, 0)).Spawned.Count == 0,
            "Returning observer reused faded actor IDs early.");
        var returned = state.Advance(Snapshot(4.2, [near, first, far]), new(0, 0));
        Require(returned.Spawned.Select(actor => actor.ActorId).SequenceEqual(new[] { far.ActorId, first.ActorId }),
            "Re-entry did not preserve nearest ordering and original actor identities.");

        var tied = new LocalSceneState(2, policy with { MaximumVisibleActors = 1 });
        var lower = first with { Position = new(1, 0) };
        var higher = far with { Position = new(-1, 0) };
        tied.Advance(Snapshot(0, [higher]), new(0, 0));
        var tie = tied.Advance(Snapshot(.1, [higher, lower]), new(0, 0));
        Require(tie.Removed.SequenceEqual(new[] { higher.ActorId })
            && tie.Spawned.Single().ActorId == lower.ActorId,
            "Equal-distance existing and new candidates did not share the stable actor-ID tie break.");
        var stable = tied.Advance(Snapshot(.2, [lower, higher]), new(0, 0));
        Require(stable.Removed.Count == 0 && stable.Spawned.Count == 0,
            "Equal-distance candidates oscillated across unchanged refreshes.");
    }

    private static void VerifyKnownCorpseRetention()
    {
        var actor = Biology(0xC0000000, 1, 40325, new(0, 0));
        var state = new LocalSceneState(1);
        state.Advance(Snapshot(0, [actor]), new(0, 0));
        var dead = actor with { CurrentHp = 0 };
        var retained = new HashSet<uint> { actor.ActorId };
        var death = state.Advance(Snapshot(.1, [dead]), new(0, 0), retained);
        Require(death.Removed.Count == 0 && death.Spawned.Count == 0
            && state.VisibleActors.Single().CurrentHp == 0,
            "An existing qualified corpse was removed before its shared lifecycle.");
        var late = new LocalSceneState(2);
        Require(late.Advance(Snapshot(.2, [dead]), new(0, 0), retained).Spawned.Count == 0,
            "A new observer spawned a retained corpse.");
        Require(state.Advance(Snapshot(.5, []), new(0, 0), retained).Removed.Single() == actor.ActorId,
            "Retaining a known corpse bypassed authoritative registry cleanup.");
    }

    private static void VerifyRetiredFadeExpiry()
    {
        var state = new LocalSceneState(1);
        for (var index = 0; index < 100; index++)
        {
            var actor = Biology(checked(0xC0000000u + (uint)index), 7, 40325, new(0, 0));
            Require(state.Advance(Snapshot(index * 3, [actor]), new(0, 0)).Spawned.Count == 1,
                "A fresh incarnation inherited another ID's fade delay.");
            state.Advance(Snapshot(index * 3 + .1, []), new(0, 0));
            Require(state.PendingReentryCount == 1,
                "Never-reused retired IDs leaked expired fade entries into a long-lived observer.");
        }
        state.Advance(Snapshot(300, []), new(0, 0));
        Require(state.PendingReentryCount == 0, "Terminal fade entries survived their deadline.");
    }

    private static SharedSceneSnapshot Snapshot(double seconds, IReadOnlyList<SharedSceneActor> actors) =>
        new(TimeSpan.FromSeconds(seconds), 0, actors);

    private static void VerifyPatrolMotionView()
    {
        var view = new LocalSceneState(1, new(SpawnRadius: 10, DespawnRadius: 15));
        var motion = new ScenePatrolMotion(new(100, 0), 2, true, 1, 7);
        var actor = Biology(0xC0000000, 1, 40325, new(0, 0)) with { PatrolMotion = motion };
        var birth = view.Advance(Snapshot(0, [actor]), new(0, 0));
        Require(birth.Spawned.Single() is { Position: { X: 0, Y: 0 }, PatrolMotion: { SourceSlot: 7, Revision: 1 } },
            "Interest entry used the distant goal instead of the current position or dropped its movement state.");
        var moving = actor with { Position = new(2, 0) };
        Require(view.Advance(Snapshot(1, [moving]), new(0, 0)).Moved.Single().Position == new ScenePoint(2, 0),
            "Integrated movement did not reach the current interest view.");
        var changedGoal = moving with { PatrolMotion = motion with { Goal = new(2, 10), Revision = 2, SourceSlot = 8 } };
        view.Advance(Snapshot(2, [changedGoal]), new(0, 0));
        Require(view.VisibleActors.Single().PatrolMotion == changedGoal.PatrolMotion,
            "A goal revision at an unchanged position was lost from the visible snapshot.");
        var rest = changedGoal with { PatrolMotion = changedGoal.PatrolMotion! with { IsMoving = false, Revision = 3 } };
        view.Advance(Snapshot(3, [rest]), new(0, 0));
        Require(view.VisibleActors.Single().PatrolMotion is { IsMoving: false, Revision: 3 },
            "Arrival/rest state retained an old moving goal.");
        Require(birth.Spawned.Single().PatrolMotion == motion,
            "Updating a visible actor mutated a previously returned spawn snapshot.");
    }

    private static void VerifyPatrolSlots()
    {
        var fields = Enumerable.Repeat("0", 115).ToArray();
        fields[0] = "12";
        fields[1] = "10"; fields[2] = "20";
        fields[8] = "30"; fields[9] = "40"; fields[12] = "1"; fields[14] = "1";
        fields[15] = "30"; fields[16] = "40";
        fields[113] = "3";
        var patrol = new ScenePatrolDefinition("12", 12, 0, fields, null);
        var route = LocalScenePatrol.ReadRoute(patrol);
        Require(route is { Mode: 3, Slots.Count: 3 } && route.Slots.Select(slot => slot.SourceSlot).SequenceEqual([0, 1, 2])
            && route.Slots[1].WalkRunMode == 1
            && LocalScenePatrol.ReadPoints(patrol).SequenceEqual(new ScenePoint[] { new(10, 20), new(30, 40), new(30, 40) }),
            "Patrol source slots, Walk/Run mode, repeated points or zero player lookup gate were discarded.");
        fields[8] = fields[9] = fields[15] = fields[16] = "0";
        Require(LocalScenePatrol.ReadPoints(patrol).SequenceEqual(new ScenePoint[] { new(10, 20) }),
            "An ordinary single-slot patrol was discarded.");
        fields[6] = "1";
        Require(LocalScenePatrol.ReadRoute(patrol)?.Slots.Single().EventCandidate == 1
            && LocalScenePatrol.ReadPoints(patrol).Count == 1,
            "An event-bearing route lost its pending event source or its movement candidate.");
        fields[6] = "0"; fields[7] = "2";
        Require(LocalScenePatrol.ReadPoints(patrol).Count == 1, "A retained-speed selector discarded a valid route.");
        fields[7] = "0"; fields[113] = "2";
        Require(LocalScenePatrol.ReadRoute(patrol) is { Mode: 2 } && LocalScenePatrol.ReadPoints(patrol).Count == 1,
            "A supported mode2 route was discarded or renamed as mode3.");
        fields[113] = "7";
        Require(LocalScenePatrol.ReadPoints(patrol).Count == 0, "An unknown patrol mode was activated.");
        fields[113] = "3"; fields[1] = "NaN";
        Require(LocalScenePatrol.ReadRoute(patrol) is null, "Non-finite route data was silently compacted into another path.");
        Require(LocalScenePatrol.ReadRoute(patrol with { RawFields = fields[..114] }) is null,
            "An unknown source layout was accepted as the current sixteen-slot contract.");
        Require(LocalScenePatrol.ReadPoints(null).Count == 0, "Missing patrol did not retain the static position");
    }

    private static void VerifyAppearance()
    {
        SceneBiologyDefinition Definition(string models) => new(40325, "", null, "2", ["40325", models]);
        Require(LocalSceneAppearance.PictureId(Definition("M025020;M025021")) == 25020,
            "Picture ID was taken from a template ID or did not retain the first variant");
        Require(LocalSceneAppearance.PictureId(Definition("N025020$100")) == 1025020,
            "N-prefixed picture offset differs");
        Require(LocalSceneAppearance.PictureId(Definition("unknown;M129010")) == 129010,
            "Unsupported variants did not allow a later known picture");
        Require(LocalSceneAppearance.PictureId(Definition("N4294967295;M410010")) == 410010,
            "Overflowing picture ID was accepted");
        Require(LocalSceneAppearance.PictureId(Definition("M0;S025020")) is null,
            "Empty or unrelated picture tokens were accepted");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }
}
