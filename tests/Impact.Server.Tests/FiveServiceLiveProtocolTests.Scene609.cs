using System.Buffers.Binary;
using System.Reflection;
using System.Text.Json;
using Impact.Map.Runtime;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class FiveServiceLiveProtocolTests
{
    internal static async Task Scene609Proposal()
    {
        Character character; CharacterInitialProfile profile;
        await using (var settings = BusinessRuntimeSettings.Load(Directory.GetCurrentDirectory()))
        {
            character = new CharacterStore(settings.Business).List(5537).Single(value => value.Id == 2969);
            using var db = BusinessDatabase.Open(settings.Business, readOnly: true);
            using var tx = db.BeginTransaction(deferred: true, readOnly: true);
            profile = new CharacterAssetReadContext(db, tx, character.AccountId, character.Id).Profile; tx.Commit();
        }
        var resources = Resources();
        var catalog = new ClientQuestSceneEventCatalog(resources);
        QuestSceneEventGraph Graph(uint root)
        { var lookup = catalog.GetForMap(609, root); return lookup.Graph ?? throw new InvalidDataException(lookup.Diagnostic); }
        var death = Graph(702); var visuals = Graph(631); var random = Graph(213); var removal = Graph(626);
        var opening = Graph(601); var ending = Graph(704);
        var registration = opening.Events[601].Branches[0].Actions.OfType<SceneClientTriggerRegistration>().Single();
        Require(registration is { Selector: 13, SourceMode: 0, EventId: 613 } && opening.Events.ContainsKey(613)
            && ending.Events[704].Branches.SelectMany(value => value.Actions).OfType<SceneClientTriggerRegistration>().Single().EventId == 661
            && ending.Events.ContainsKey(661), "Native movie registrations lost their original callback closure.");
        var registrationCursor = new MapSceneEventCursor(601, 0,
            opening.Events[601].Branches[0].Actions.ToList().FindIndex(value => value == registration), true);
        var registrationBefore = new MapSceneEventProgress(2, 1, [], registrationCursor, false);
        var registrationOrigin = new MapSceneEventOrigin(Guid.NewGuid(), MapSceneEventOriginKind.Runtime, 609, 601, 0, 0);
        var registrationAfter = MapSceneEventProgression.Advance(new(registrationOrigin, registrationBefore, registrationCursor, true, []),
            opening.Events[601], 1000, true);
        Require(registrationAfter.Pending.All(value => value.EventId != 613), "Registration prematurely executed its native-completion callback.");
        Require(death.Events.ContainsKey(629) && visuals.Events.ContainsKey(640), "Canonical continuation closure was lost.");
        var subtract = SceneVariablePolicy.Change(0, 10, 999);
        Require(subtract == 0 && SceneVariablePolicy.Change(uint.MaxValue, 9, 1) == uint.MaxValue, "Candidate unsigned counter bounds failed.");
        var clock = new Scene609Clock();
        var map = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(609)!;
        var scene = SceneDefinitionFactory.CreateSharedScene(map, clock);
        var play = visuals.Events[631].Branches.SelectMany(value => value.Actions).OfType<SceneWorldVisualPlay>().Single();
        var player = scene.World.RegisterPlayer(checked((uint)character.Id), character.Id, play.Location,
            profile.CurrentHp, profile.MaxHp, profile.Level);
        var world = scene.World;
        var actorMap = new ClientSceneCatalog(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256).GetMap(11074)!;
        var referencePatrol = catalog.GetForMap(11074, 203).Graph!.Events[203].Branches.SelectMany(value => value.Actions).OfType<SceneGeneratorPatrol>().Single();
        var missingSpeed = actorMap with { Biology = actorMap.Biology.Select(value => value.ClientId == referencePatrol.PlacementId
            ? value with { Definition = value.Definition with { CandidateAiMovement = null } } : value).ToArray() };
        var unsourced = SceneDefinitionFactory.CreateSharedScene(missingSpeed, new Scene609Clock()).World;
        Require(unsourced.Snapshot().Actors.Any(value => value.PlacementId == referencePatrol.PlacementId), "Negative patrol case lost its actual actor before admission.");
        Reject(() => ApplyTo(unsourced, referencePatrol));
        var addition = death.Events[702].Branches[1].Actions.OfType<SceneVariableChange>().Single();
        SceneMapActionReservation Hold(SceneEventProgram program, int branch, int action)
        {
            var hold = world.TryReserveMapAction(Guid.NewGuid(), player, world.MapSceneEventParticipants(program, branch, action, false))!;
            Require(world.TryRetainMapSceneEventStep(hold, program, branch, action, false), "Variable action did not retain its actual key.");
            return hold;
        }
        var aborted = Hold(death.Events[702], 1, 0);
        world.RetainMapSceneEventAction(aborted, addition);
        world.RetainMapSceneEventAction(aborted, addition);
        Require(world.ReadSceneVariable(702) == 0, "Prepared variable escaped before joint completion.");
        Reject(() => world.RetainMapSceneEventAction(aborted, addition with { Operator = 10 }));
        aborted.AbortBeforeCommit();
        Require(world.ReadSceneVariable(702) == 0, "Aborted variable changed node state.");
        for (var i = 1; i <= 2; i++)
        {
            var hold = Hold(death.Events[702], 1, 0); world.RetainMapSceneEventAction(hold, addition);
            hold.Install(() => true); hold.ConfirmCompletion(); hold.ConfirmCompletion();
            Require(world.ReadSceneVariable(702) == i, "Variable joint release replayed or omitted its original increment.");
        }
        var randomAction = random.Events[213].Branches.SelectMany(value => value.Actions).OfType<SceneVariableRandom>().Single();
        var randomIndex = random.Events[213].Branches[0].Actions.ToList().FindIndex(value => value == randomAction);
        var randomHold = Hold(random.Events[213], 0, randomIndex);
        world.RetainMapSceneEventAction(randomHold, randomAction); world.RetainMapSceneEventAction(randomHold, randomAction);
        Require(world.ReadSceneVariable(213) == 0, "Random value published before common release.");
        randomHold.Install(() => true); randomHold.ConfirmCompletion();
        Require(world.ReadSceneVariable(213) is >= 1 and <= 4, "Canonical inclusive random interval failed.");
        Require(removal.Events[626].Branches.SelectMany(value => value.Actions).OfType<SceneAudienceAction>().Single()
            is { Selector: 15, PlacementId: 15, SourceSelector: 16, SourceDuration: 1, Action: ScenePlayerBuffRemoval { EffectId: 45107 } },
            "Original selector16 was converted into another invincibility grant.");

        var combatClock = new Scene609Clock();
        var combatScene = SceneDefinitionFactory.CreateSharedScene(map, combatClock);
        var combatWorld = combatScene.World;
        var combatPlayer = combatWorld.RegisterPlayer(checked((uint)character.Id), character.Id, play.Location,
            profile.CurrentHp, profile.MaxHp, profile.Level);
        combatWorld.EnableMapSceneEventProduction(); combatWorld.SetMapSceneEventProductionAllowance(combatPlayer, 128);
        Require(combatWorld.PreparePlayerSceneEvents(combatPlayer, death.InitialEventStates, death.Events.Values, 609), "Actual death graph registration failed; missing controllers="
            + string.Join(',', death.Events.Values.SelectMany(value => value.Branches).SelectMany(SceneEventDependencies.Generators)
                .Distinct().Except(combatWorld.ReadGeneratorStates().Keys)));
        ApplyTo(combatWorld, new SceneGeneratorControl(13, true, false));
        ApplyTo(combatWorld, new SceneGeneratorControl(14, true, false));
        var runs = new List<(MapSceneEventOrigin Origin, MapSceneEventProgress Progress)>();
        var deathSources = 0;
        Kill(13); DrainDeaths();
        Require(deathSources == 1 && combatWorld.ReadSceneVariable(702) == 1
            && runs.All(run => run.Progress.Pending.All(value => value.EventId is not (621 or 631))),
            "First actual terminal HP cut prematurely opened the next phase.");
        Kill(14); DrainDeaths();
        Require(deathSources == 2 && combatWorld.ReadSceneVariable(702) == 2
            && runs.Any(run => run.Progress.Pending.Any(value => value.EventId == 621)),
            "Second actual death did not retain its distinct source and exactly increment2 before stage621.");

        Apply(play); var first = world.Snapshot().ScriptWorldVisuals.Single();
        Apply(play); Require(world.Snapshot().ScriptWorldVisuals.Single() == first, "Existing native world token restarted its lifetime.");
        Reject(() => Apply(play with { EffectId = play.EffectId + 1 }));
        var wire = SceneWorldVisualPackets.Create(play);
        Require(BinaryPrimitives.ReadUInt16LittleEndian(wire) == 18972
            && BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(2))) == play.Location.X
            && BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(14)) == 0
            && BinaryPrimitives.ReadUInt32LittleEndian(wire.AsSpan(18)) == 0,
            "Canonical world effect used the attached-actor wire branch.");
        await using var view = new ZoneSceneRuntime(scene, player);
        await using var output = new QuestMotionOutput();
        await view.RefreshAsync(output, CancellationToken.None);
        Require(output.Frames.Count(value => value.SequenceEqual(wire)) == 1, "Actual Refresh lost canonical world effect.");
        output.Frames.Clear(); await view.RefreshAsync(output, CancellationToken.None);
        Require(output.Frames.All(value => !value.SequenceEqual(wire)), "World effect restarted on a repeated Refresh.");
        clock.Advance(599); world.Snapshot();
        await using var late = new ZoneSceneRuntime(scene, player);
        await using var lateOutput = new QuestMotionOutput();
        await late.RefreshAsync(lateOutput, CancellationToken.None);
        Require(lateOutput.Frames.Count(value => value.SequenceEqual(wire)) == 1, "Late view did not synchronize a still-live world effect.");
        clock.Advance(2); await view.RefreshAsync(output, CancellationToken.None); await late.RefreshAsync(lateOutput, CancellationToken.None);
        var deleted = SceneWorldVisualPackets.Delete(play.Token);
        Require(world.Snapshot().ScriptWorldVisuals.Count == 0 && output.Frames.Count(value => value.SequenceEqual(deleted)) == 1
            && lateOutput.Frames.Count(value => value.SequenceEqual(deleted)) == 1, "Original10min scene deadline did not remove world effect from both views.");
        Apply(play); Apply(new SceneWorldVisualDelete(play.PositionId, play.Token)); Apply(new SceneWorldVisualDelete(play.PositionId, play.Token));
        Require(world.Snapshot().ScriptWorldVisuals.Count == 0, "Explicit token deletion was not idempotent.");
        var evidence = Path.GetFullPath(Environment.GetEnvironmentVariable("HXSY_EXISTING_QUEST_EVIDENCE")!);
        Directory.CreateDirectory(evidence);
        await File.WriteAllTextAsync(Path.Combine(evidence, "scene609-state-proposal.json"), JsonSerializer.Serialize(new
        {
            character.Id, CanonicalRoots = new uint[] { 601, 704, 702, 631, 213, 626 }, Variables = "abort/replay/action-identity/inclusive-random",
            WorldVisual = new { play.PositionId, play.Token, play.ResourceKey, play.Location, play.Height,
                NoDuplicateRestart = true, LateLiveOnly = true, OriginalTenMinuteExpiry = true, ExplicitDeletion = true },
            Selector16Removal = true, UnsourcedPatrolRejected = true, NativeRegistrationDoesNotSchedule = true,
            Boundary = "Read-only persistent identity; detached canonical component and native Refresh only. Movie callback and natural full battle are separate acceptance."
            , ActualDeathSources = deathSources, DeathCounter = combatWorld.ReadSceneVariable(702), Stage621QueuedOnlyAfterBothDeaths = true
        }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS canonical scene609 variable joint-release, world effect native lifecycle and selector16 removal proposal.");

        void Apply(SceneEventAction action)
            => ApplyTo(world, action);
        static void ApplyTo(SharedSceneInstance target, SceneEventAction action)
        {
            try { Require((bool)typeof(SharedSceneInstance).GetMethod("ApplyGeneratorEventAction", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(target, [action])!, "Canonical world action refused."); }
            catch (TargetInvocationException error) when (error.InnerException is { } cause) { throw cause; }
        }
        void Kill(uint placement)
        {
            var actor = combatWorld.Snapshot().Actors.Single(value => value.PlacementId == placement && value.IsAlive);
            combatWorld.MovePlayer(combatPlayer, actor.Position);
            var hit = combatWorld.TryDamage(combatPlayer, actor.ActorId, actor.CurrentHp, 0);
            Require(hit.Accepted && hit.Change?.AfterHp == 0 && hit.Change.Death is not null,
                "Actual common terminal HP cut did not produce a normal death record.");
        }
        void DrainDeaths()
        {
            var sources = combatWorld.PeekMapProducedSceneEvents(combatPlayer).ToArray();
            Require(sources.Length == 1 && sources[0].EventId == 702, "Actual biological death lost/duplicated its canonical702 source.");
            var capture = combatWorld.TryReserveMapAction(Guid.NewGuid(), combatPlayer, [])!;
            capture.Inspect(() => { combatWorld.RetainMapProducedSceneEvents(capture, sources); return true; });
            capture.Install(() => true); capture.ConfirmCompletion(); deathSources++;
            foreach (var source in sources)
            {
                var origin = new MapSceneEventOrigin(source.SourceId, MapSceneEventOriginKind.Runtime, 609, 702, 0, 0)
                    { OriginIdentity = source.SourceId };
                runs.Add((origin, MapSceneEventProgression.Start(origin, Math.Max(combatClock.GetUtcNow().ToUnixTimeMilliseconds(), source.NotBeforeUtcMs))));
            }
            // Advance only the original root's earliest source deadline. Future
            // scripted stages retain their own pending deadlines, not forced.
            var due = runs.SelectMany(run => run.Progress.Pending).Select(value => value.DueUtcMs).DefaultIfEmpty(0).Min();
            combatClock.Advance(Math.Max(0, due - combatClock.GetUtcNow().ToUnixTimeMilliseconds()) / 1000d);
            for (var turn = 0; turn < 256; turn++)
            {
                var now = combatClock.GetUtcNow().ToUnixTimeMilliseconds();
                var index = runs.FindIndex(run => MapSceneEventProgression.Dispatch(run.Progress, now) is not null);
                if (index < 0) return;
                var run = runs[index]; var cursor = MapSceneEventProgression.Dispatch(run.Progress, now)!;
                var program = death.Events[cursor.EventId]; var branch = program.Branches[cursor.BranchIndex];
                var evaluate = cursor.BranchAccepted is null;
                var hold = combatWorld.TryReserveMapAction(Guid.NewGuid(), combatPlayer,
                    combatWorld.MapSceneEventParticipants(program, cursor.BranchIndex, cursor.ActionIndex, evaluate, run.Progress.Cursor is null))!;
                Require(combatWorld.TryRetainMapSceneEventStep(hold, program, cursor.BranchIndex, cursor.ActionIndex, evaluate, run.Progress.Cursor is null), "Death turn did not retain real Map participants.");
                var enabled = run.Progress.Cursor is not null || combatWorld.EvaluatePlayerSceneCondition(combatPlayer, new SceneEventStateCondition(cursor.EventId, true));
                var accepted = !evaluate || enabled && branch.Conditions.All(condition => combatWorld.EvaluatePlayerSceneCondition(combatPlayer, condition));
                var action = enabled && cursor.BranchAccepted == true ? branch.Actions[cursor.ActionIndex] : null;
                Require(action is not (SceneScriptKill or ScenePlayerBuff or SceneAudienceAction), "This death-counter component must not replace later battle/cinematic actions.");
                combatWorld.RetainMapSceneEventAction(hold, action);
                hold.Install(() => true); hold.ConfirmCompletion();
                runs[index] = (run.Origin, MapSceneEventProgression.Advance(new(run.Origin, run.Progress, cursor, enabled, []), program, now, accepted));
            }
            throw new InvalidOperationException("Actual death-counter component exhausted its bounded turn budget.");
        }
        static void Reject(Action action)
        { try { action(); } catch (InvalidDataException) { return; } throw new InvalidOperationException("Changed original action/token was accepted."); }
    }
    private sealed class Scene609Clock : TimeProvider
    {
        private long timestamp;
        private readonly DateTimeOffset epochUtc = DateTimeOffset.UtcNow;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public override DateTimeOffset GetUtcNow() => epochUtc + TimeSpan.FromTicks(timestamp);
        public void Advance(double seconds) => timestamp += TimeSpan.FromSeconds(seconds).Ticks;
    }
}
