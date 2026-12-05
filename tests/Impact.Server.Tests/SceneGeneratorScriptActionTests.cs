using System.Buffers.Binary;
using System.Reflection;
using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SceneGeneratorScriptActionTests
{
    internal static object VerifyCanonical(ClientResourceCatalog resources)
    {
        var events = new ClientQuestSceneEventCatalog(resources);
        var entrance = Graph(201); var exit = Graph(301); var failure = Graph(308); var screen = Graph(410);
        Require(new uint[] { 201, 202, 203, 204, 205 }.All(entrance.Events.ContainsKey), "Entrance closure lost a patrol arrival callback.");
        Require(new uint[] { 301, 302, 303, 304, 305, 306 }.All(exit.Events.ContainsKey), "Natural-death closure lost actual exit callbacks.");
        Require(failure.Events.ContainsKey(309) && screen.Events[410].Branches.SelectMany(value => value.Actions)
            .OfType<SceneAudienceAction>().Single().Action is SceneScreenEffect { Kind: 49, Parameter: 1, Seconds: 3 },
            "Actual event410 is missing or was replaced with a fabricated failure308 callback.");
        var speech = entrance.Events[201].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorDialogue>().Single();
        Require(speech.TextId == 28269 && speech.Text == "竟然特地跑来送死。" && speech.Audience == 31 && speech.SourceMode == 24,
            "Actor speech did not resolve the current TextIndex source.");
        var entryPatrol = entrance.Events[203].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorPatrol>().Single();
        var exitPatrols = exit.Events[303].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorPatrol>().ToArray();
        Require(entryPatrol is { PlacementId: 3, SourceReferenceId: 4, PatrolKey: "3" }
            && entryPatrol.ArrivalEvents.SequenceEqual(new uint[] { 204 }) && entryPatrol.SourceRoute.Mode == 1,
            "Entrance patrol lost its reference placement/current original mode.");
        Require(exitPatrols.Single(value => value.PlacementId == 2) is { SourceReferenceId: 6, PatrolKey: "6" }
            && exitPatrols.Where(value => value.PlacementId is 3 or 5).All(value => value.SourceReferenceId == 7
                && value.PatrolKey == "10" && value.ArrivalEvents.SequenceEqual(new uint[] { 305 })),
            "Exit reference7 was incorrectly treated as patrol7.");
        var face = entrance.Events[204].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorFaceDirection>().Single();
        Require(face is { PlacementId: 3, Degrees: 45 }, "Actor facing lost original degrees.");
        var wire = SceneEntityPackets.FaceDirection(0x80000001, MathF.PI / 4);
        Require(wire.Length == 10 && BinaryPrimitives.ReadUInt16LittleEndian(wire) == 50128
            && BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(2)) == 0x80000001
            && BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(6))) == MathF.PI / 4,
            "Independent NPC direction wire layout changed.");
        Reject(() => SceneEntityPackets.FaceDirection(1, 0));
        Reject(() => SceneEntityPackets.FaceDirection(0x80000001, float.NaN));

        var effects = new CurrentSkillEffectCatalog(resources);
        var root = effects.Programs.Get(113297).Program ?? throw new InvalidDataException("Health-floor effect missing.");
        var closure = CandidateSceneEffectEventClosure.Collect(root, effects.Programs.Get);
        Require(root.HealthFloors.Single().ChildId == 113298
            && closure is [ { MapId: 11074, EventId: 410 } ], "Health-floor child did not prepare its real1076 event.");
        var child = effects.Programs.Get(113298).Program!;
        foreach (var phase in new[] { 0, 1, 2 })
        {
            var link = new CandidateEffectChildCommand(0, [113298], 30, 100, false, false, false);
            var program = root with { Once = phase == 0 ? [link] : [], End = phase == 1 ? [link] : [],
                PeriodicCommands = phase == 2 ? [link] : [], HealthFloors = [] };
            Require(CandidateSceneEffectEventClosure.Collect(program, effects.Programs.Get).Single().EventId == 410,
                "Ordinary child lifecycle phase lost its event closure.");
            Reject(() => CandidateSceneEffectEventClosure.Collect(program, _ => new(null, "missing-current-child")));
        }
        var cyclic = child with { Once = [new CandidateEffectChildCommand(0, [113298], 30, 100, false, false, false),
            new CandidateEffectSceneEventCommand(1, 11074, 410)] };
        Require(CandidateSceneEffectEventClosure.Collect(cyclic, _ => throw new Exception("Resolved identity should be reused.")).Count == 1,
            "Preparation metadata recursed indefinitely or fired a cycle.");

        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(11074)
            ?? throw new InvalidDataException("Current hidden cave map missing.");
        var clock = new Clock();
        var shared = Impact.Server.Hosting.ZoneSceneRuntime.CreateSharedScene(map, timeProvider: clock);
        var world = shared.World;
        clock.Advance(120);
        var before = world.Snapshot().Actors.Single(value => value.PlacementId == 3);
        Apply(world, speech);
        var spoken = world.Snapshot().GeneratorActions.Last();
        Require(spoken.ActorId == world.Snapshot().Actors.Single(value => value.PlacementId == 2).ActorId
            && spoken.ActionId == 0 && spoken.Dialogue == speech.Text && spoken.Heading is null,
            "Dialogue changed actor/action identity or disappeared without publication.");
        Apply(world, entryPatrol);
        var selected = world.Snapshot();
        Require(selected.Actors.Single(value => value.ActorId == before.ActorId).Position == before.Position
            && selected.PatrolStates!.Single(value => value.ActorId == before.ActorId).PendingEvents.Count == 0
            && !selected.Actors.Any(value => value.PlacementId == 1),
            "Late route replacement caught up historical time or fired an arrival callback immediately.");
        clock.Advance(.1); world.Snapshot();
        Require(!world.Snapshot().Actors.Any(value => value.PlacementId == 1), "Battle started before actual patrol arrival.");
        clock.Advance(30); world.Snapshot(); world.Snapshot();
        var faced = world.Snapshot();
        Require(faced.GeneratorActions.Any(value => value.ActorId == before.ActorId && value.Heading == MathF.PI / 4)
            && !faced.Actors.Any(value => value.PlacementId == 1), "Arrival did not rotate, or its delayed battle child ran early.");
        clock.Advance(.99); world.Snapshot();
        Require(!world.Snapshot().Actors.Any(value => value.PlacementId == 1), "Arrival child ignored the real1s deadline.");
        clock.Advance(.02); world.Snapshot();
        Require(world.Snapshot().Actors.Any(value => value.PlacementId == 1 && value.BiologyId == 55720 && value.IsAlive),
            "Actual patrol→204→205 failed to create the real combat panther.");
        var afterOpening = world.Snapshot();
        Require(world.ReadGeneratorStates()[3].Enabled == false && !afterOpening.Actors.Any(value => value.PlacementId == 3),
            "Opening failed to clear the performance actor population.");
        Apply(world, exitPatrols.Single(value => value.PlacementId == 3));
        Require(world.ReadGeneratorScriptSkips().Last() is { PlacementId: 3, Source.Resume: false, Source.Clear: true },
            "Alternative empty population did not retain its actual explicit Clear source.");
        var initial = Impact.Server.Hosting.ZoneSceneRuntime.CreateSharedScene(map, timeProvider: new Clock()).World;
        var sleepingPatrol = exitPatrols.Single(value => value.PlacementId == 5);
        Reject(() => Apply(initial, sleepingPatrol));
        Apply(initial, new SceneGeneratorControl(5, true, false));
        RejectPending(() => Apply(initial, sleepingPatrol));
        var born = initial.Snapshot().Actors.Single(value => value.PlacementId == 5);
        Require(!born.IsOffensiveTarget && born.BiologyId == 20249, "Script population granted a friendly actor offensive-target qualification.");
        Apply(initial, sleepingPatrol);
        Require(initial.ReadGeneratorScriptSkips().Count == 0, "A pending birth was silently completed as empty.");

        return new { EntranceEvents = entrance.Events.Keys.Order().ToArray(), NaturalDeathEvents = exit.Events.Keys.Order().ToArray(),
            FailedOutcomeEvents = failure.Events.Keys.Order().ToArray(), SpeechTextId = speech.TextId,
            PatrolReferences = exitPatrols.Select(value => new { value.PlacementId, value.SourceReferenceId, value.PatrolKey, value.ArrivalEvents }),
            Direction = new { Channel = "Zone", Ordinal = 576, Wire = 50128, Bytes = wire.Length },
            EffectEvents = closure.Select(value => new { value.MapId, value.EventId }),
            WorldOpening = "actual arrival→face45→real1s deadline→55720 born", Claim = "canonical component replay; no persistent gameplay or GUI acceptance" };

        QuestSceneEventGraph Graph(uint id)
        { var lookup = events.GetForMap(11074, id); return lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic); }
    }

    private static void Apply(SharedSceneInstance scene, SceneEventAction action)
    {
        var method = typeof(SharedSceneInstance).GetMethod("ApplyGeneratorEventAction", BindingFlags.Instance | BindingFlags.NonPublic)!;
        try { Require((bool)method.Invoke(scene, [action])!, "World actor action refused."); }
        catch (TargetInvocationException error) when (error.InnerException is { } cause) { throw cause; }
    }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception error) when (error is InvalidDataException or ArgumentException) { return; }
        throw new InvalidOperationException("Unqualified actor/effect source was accepted.");
    }
    private static void RejectPending(Action action)
    {
        try { action(); } catch (IOException) { return; }
        throw new InvalidOperationException("A pending actor birth was accepted before its real incarnation existed.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(double seconds) => timestamp += TimeSpan.FromSeconds(seconds).Ticks;
    }
}
