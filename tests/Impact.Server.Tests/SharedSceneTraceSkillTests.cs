using System.Globalization;
using Impact.Server.Domain;
using Impact.Server.Hosting;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SharedSceneTraceSkillTests
{
    // Pure scene/runtime checks plus the existing read-only current Catalog.
    // Synthetic programs are not retained-account or native skill acceptance.
    public static Task Run()
    {
        VerifyCurrentMacroFamily();
        VerifyActualAdapterZeroDurationRoot();
        VerifyCommittedFloatAndTraceCut();
        VerifyMissingSelectionAndGroundTarget();
        VerifyPublishedIdentityAndFixedCapture();
        VerifySelectionAndTrajectoryReplacement();
        VerifyMovedSourceAndUnknownFrame();
        VerifyDelayedExpiryAndChangedSelection();
        VerifyReservedTraceTargetWaitsForRelease();
        Console.WriteLine("Trace skill public mechanisms: current1997 family, committed victim sample, exact selection/capture, read-only dependency and delayed refusal PASS; no native acceptance claimed.");
        return Task.CompletedTask;
    }

    private static void VerifyActualAdapterZeroDurationRoot()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var services = new PlayerTargetSkillServices(new(resources), new(resources), new(resources), new(resources), new(resources));
        var rig = new Rig(services);
        // A current raw float command is applied to memory participants through
        // their public runtime. This is not a legal learned skill/native producer.
        Require(services.Effects.Programs.Get(37086).Program is { Gaps.Count: 0 } floatProgram
            && floatProgram.Once.Count == 1 && floatProgram.Once.Single() is CandidateEffectFloatCommand,
            "The current memory-only victim-float source changed.");
        void FloatCurrent() => Require(rig.World.TryCommitCombatEffectState(rig.Runtime.PrepareBatch(
            [new(37086, rig.Owner, rig.TargetEntity, 1, 1, -1)], rig.Now)), "Current float failed its public memory commit.");
        FloatCurrent(); rig.Clock.Advance(TimeSpan.FromMilliseconds(100)); rig.Select(rig.TargetEntity);
        Require(services.Effects.TryQualifyUnmodifiedSpellSource(rig.Runtime.KnownState(rig.Owner),
            out var qualification, out var reason, rig.World.ReadCombatAttributes(rig.Owner)),
            "Actual adapter source qualification failed: " + reason);
        var definition = services.Definitions.Get(62009, 1, out reason)!;
        Require(definition is { IsActionlessSelfEffect: true, IsSelfEffectCast: true, RootEffects.CandidateDurationTenths: 0 }
            && definition.RawFields[64].Length == 0, "The actual62009 empty duration did not map to zero.");
        definition = definition! with { RegisteredFormulaSelection = new(62009, 1, definition.Kind, 1, definition.FormulaKey, qualification!.Formula) };
        Require(ClientPlayerSkillTimingCatalog.TryReadCastGateTenths(definition, out var gate, out reason),
            "Actual62009 cast interval failed: " + reason);
        Require(services.Timing.TryCreateQualified(CharacterInitialProfile.Create(4), new byte[32], definition,
            new(1, 1, 100, 0, 100, 0, 0), rig.Cache, .5f, .5f,
            new(0, 0, gate, "Current62009 zero-duration adapter memory check"), out var timing, out reason),
            "Actual62009 timing failed: " + reason);
        Require(PlayerSkillExecutionAdapter.TryAttachSelf(rig.World, rig.Player, services, qualification!,
            timing! with { ControlQualification = CandidatePlayerSkillControlClassification.Resolve(definition) },
            out var executable, out reason, publishedInterest: rig.Interest)
            && executable!.TraceAirSkill is not null, "Actual62009 self adapter failed: " + reason);
        var targetHp = rig.TargetHp;
        var targetInstances = rig.Runtime.Snapshot(rig.TargetEntity).ToArray();
        Require(rig.World.TryBeginPlayerCenteredSkill(rig.Player, executable!, () => new(true), out var plan) is null
            && plan is not null && rig.World.DispatchPlayerTargetSkills() == 1, "Actual62009 self graph did not commit.");
        var snapshot = rig.World.Snapshot();
        var cut = snapshot.PlayerSkillEvents!.Single(item => item.Plan.CastId == plan!.CastId
            && item.Kind == SceneOrdinaryCombatEventKind.CutCommitted);
        Require(cut.Effects is { Accepted: true } actual
            && actual.Outcomes.Any(item => item.Application.EffectId == 62009 && item.Application.DurationTenths == 0)
            && actual.Transitions.Any(item => item.Owner == rig.Owner
                && item.Change.Before.Definition.EffectId == 62009
                && (item.Change.After ?? item.Change.Before).ExpiresAt == cut.At),
            "The real adapter extended/replaced62009's zero-duration root or bypassed the registered root application.");
        var launch = snapshot.WorldEffectEvents.Last(item => item.Owner == rig.Owner && item.ActiveAirMotion?.TraceCapture is not null);
        var motion = launch.ActiveAirMotion!;
        Require(motion.SourceInstance is null && ReferenceEquals(motion.Runtime, rig.Runtime)
            && motion.TraceCapture is not null && motion.HeightOrigin > 0 && motion.Until > launch.At,
            "The independent trace motion retained the instantaneous root's expiry dependency.");
        Require(rig.TargetHp == targetHp && rig.Runtime.Snapshot(rig.TargetEntity).SequenceEqual(targetInstances),
            "The actual self adapter changed its selected victim instead of using a read dependency.");
        // Once committed, the local free-fall segment is independent of later
        // selection and victim generations. Its own lifetime remains bounded.
        rig.World.SetPlayerSummonTarget(rig.Player, 0); FloatCurrent();
        rig.Clock.Advance(TimeSpan.FromMilliseconds(10)); snapshot = rig.World.Snapshot();
        Require(!rig.Runtime.Snapshot(rig.Owner).Any(item => item.Definition.EffectId == 62009)
            && snapshot.ActiveAirMotions.Any(item => item.Owner == rig.Owner
                && item.StartedAt == motion.StartedAt && Math.Abs(item.Motion.RelativeHeight - motion.HeightAt(snapshot.Elapsed)) < .0001f),
            "Expired zero-duration root, retarget or victim renewal cancelled/rebased an already committed trace segment.");
        rig.Clock.Advance(motion.Until - snapshot.Elapsed + TimeSpan.FromMilliseconds(100)); snapshot = rig.World.Snapshot();
        Require(!snapshot.ActiveAirMotions.Any(item => item.Owner == rig.Owner)
            && rig.World.CanBeginPlayerJump(rig.Player), "The actual adapter's independent trace segment did not retire at its own end.");
        var terminalCount = snapshot.WorldEffectEvents.Count(item => item.Owner == rig.Owner && item.At >= launch.At
            && item.ActiveAirMotion is null && item.AirMotion is { Mode: 0, ActivationParameter: 0 });
        Require(terminalCount == 1 && rig.World.Snapshot().WorldEffectEvents.Count(item => item.Owner == rig.Owner
            && item.At >= launch.At && item.ActiveAirMotion is null && item.AirMotion is { Mode: 0, ActivationParameter: 0 }) == terminalCount,
            "Trace retirement omitted/replayed its one terminal motion notification.");
    }

    private static void VerifyCurrentMacroFamily()
    {
        var resources = new ClientResourceCatalog(ClientResourceIdentity.DatabasePath(Directory.GetCurrentDirectory()),
            ClientResourceIdentity.GameSha256, ClientResourceIdentity.PackageIndexSha256);
        var effects = new CurrentSkillEffectCatalog(resources);
        var factory = effects.Programs.CommandFactory;
        foreach (var id in new uint[] { 910001, 910002 })
        {
            var program = factory.Compile(Definition(id, Macro(1, 1997, -1, 0, 0, 0, 0, 0)));
            Require(program.Gaps.Count == 0 && program.Once.Single() is CandidateEffectTraceFloatCommand { SourceSlot: 1 },
                "1997/-1 decoding depends on a particular effect ID or lost its typed trace command.");
        }
        for (var parameter = 1; parameter < 6; parameter++)
        {
            var values = new decimal[] { -1, 0, 0, 0, 0, 0 };
            values[parameter] = 1;
            var rejected = factory.Compile(Definition(910003, Macro(1, 1997, values)));
            Require(rejected.Gaps.Count > 0 && !rejected.Once.OfType<CandidateEffectTraceFloatCommand>().Any(),
                "1997/-1 accepted an extra control parameter/" + parameter);
        }
        var victimTrace = factory.Compile(Definition(910004, Macro(1, 2000, -1, 0, 0, 0, 0, 0)));
        Require(victimTrace.Gaps.Any(gap => gap.Contains("life-float-trace-participant-unavailable", StringComparison.Ordinal))
            && !victimTrace.Once.OfType<CandidateEffectFloatCommand>().Any()
            && !victimTrace.Once.OfType<CandidateEffectTraceFloatCommand>().Any(),
            "The separate2000/-1 participant family was admitted with active trace.");
        var currentSkill = new ClientSkillCatalog(resources).GetByClientId(62009);
        Require(currentSkill is { Kind: 2, Targeting.TargetMode: 1 }
            && effects.Programs.Get(62009).Program is { Gaps.Count: 0 } current
            && current.Once.OfType<CandidateEffectTraceFloatCommand>().Count() == 1,
            "Current62009 source changed or lost its actual1997/-1 graph; this is static qualification only.");
    }

    private static void VerifyCommittedFloatAndTraceCut()
    {
        var rig = new Rig();
        rig.Float();
        rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var captured = rig.Capture();
        Require(captured.Capture.Trajectory.TrySample(rig.Now, out var admittedSample)
            && admittedSample.RelativeHeight > 0, "A committed victim float supplied no positive sample.");
        var profile = rig.Profile(captured, TimeSpan.FromMilliseconds(200));
        var participants = rig.World.MapSkillAcceptanceParticipants(rig.Player, null, profile);
        Require(participants.Contains(rig.TargetEntity) && !participants.Contains(rig.SecondEntity)
            && participants.Count(value => value == rig.TargetEntity) == 1,
            "The self cast did not reserve exactly its selected victim as a read dependency.");
        var reservation = rig.World.TryReserveMapAction(Guid.NewGuid(), rig.Player, participants);
        try { Require(reservation is not null, "The exact caster/victim Map dependency set could not be reserved."); }
        finally { reservation?.AbortBeforeCommit(); }
        Require(rig.World.TryQualifyPlayerTraceSkill(rig.Player, rig.Runtime, captured, rig.Interest,
            out var retained, out _) && ReferenceEquals(retained, captured),
            "Requalification replaced a valid original capture.");
        var targetBefore = rig.Runtime.Snapshot(rig.TargetEntity).ToArray();
        var hpBefore = rig.TargetHp;
        var resources = 0;
        Require(rig.World.TryBeginPlayerCenteredSkill(rig.Player, profile, () => { resources++; return new(true); }, out var plan) is null
            && plan is not null && plan.TargetActorId == rig.Player.ActorId && resources == 1,
            "The trace graph did not use ordinary self admission exactly once.");
        Require(rig.World.DispatchPlayerTargetSkills() == 0, "Trace committed before its actual self cut.");
        rig.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(captured.Capture.Trajectory.TrySample(rig.Now, out var releaseSample)
            && releaseSample.RelativeHeight > admittedSample.RelativeHeight,
            "The test did not distinguish admission and effect-point samples.");
        Require(rig.World.DispatchPlayerTargetSkills() == 1 && resources == 1,
            "A qualified trace self cut failed or accepted resources twice.");
        var launched = rig.World.Snapshot().WorldEffectEvents.Last(item => item.Owner == rig.Owner && item.ActiveAirMotion is not null);
        Require(launched.ActiveAirMotion is { Mode: 4, Parameter: 0, ActivationParameter: > 0 } motion
            && ReferenceEquals(motion.TraceCapture, captured.Capture)
            && ReferenceEquals(motion.SupportFrame, captured.Capture.Trajectory.SupportFrame)
            && Math.Abs(motion.HeightOrigin - releaseSample.RelativeHeight) < .0001f
            && Math.Abs(motion.HeightOrigin - admittedSample.RelativeHeight) > .01f,
            "Trace used stale admission height, a new impulse or an unrelated support frame.");
        var packet = WorldEffectPackets.FromEvent(launched, launched.At);
        Require(packet.Length == 20 && BitConverter.ToUInt16(packet) == JumpPackets.AirMotionMessage
            && BitConverter.ToUInt32(packet, 2) == rig.Player.ActorId
            && BitConverter.ToSingle(packet, 10) == 0 && BitConverter.ToSingle(packet, 14) > 0
            && BitConverter.ToUInt16(packet, 18) == 4,
            "The committed trace did not publish zero-initial-speed relative mode4.");
        Require(rig.TargetHp == hpBefore && rig.Runtime.Snapshot(rig.TargetEntity).SequenceEqual(targetBefore)
            && !rig.Runtime.Snapshot(rig.TargetEntity).Any(item => item.Definition.EffectId == Rig.TraceRoot),
            "A read-only selected victim gained trace damage or an extra trace Buff.");
        Require(rig.World.DispatchPlayerTargetSkills() == 0, "The one-use trace cut replayed.");
        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(!rig.World.Snapshot().ActiveAirMotions.Any(item => item.Owner == rig.Owner)
            && rig.World.CanBeginPlayerJump(rig.Player), "The caster's trace motion did not retire naturally.");
    }

    private static void VerifyMissingSelectionAndGroundTarget()
    {
        var rig = new Rig();
        Require(!rig.Qualify(null, out _, out var missing) && missing == "selected-target-unavailable",
            "A missing selection was fabricated for a self request.");
        rig.Select(rig.TargetEntity);
        Require(!rig.Qualify(null, out _, out var ground) && ground == "active-life-float-trace-trajectory-unavailable",
            "A live grounded target supplied a fabricated float trajectory.");
        rig.RequireNoCasterMotion();
    }

    private static void VerifyPublishedIdentityAndFixedCapture()
    {
        var rig = new Rig(); rig.Float(); rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
        rig.Select(rig.TargetEntity);
        Require(!rig.World.TryQualifyPlayerTraceSkill(rig.Player, rig.Runtime, null,
                new HashSet<CombatEffectEntity> { rig.TargetEntity with { Incarnation = Guid.NewGuid() } }, out _, out var unpublished)
            && unpublished == "active-life-float-trace-selection-not-published",
            "A same-number wrong incarnation counted as the published victim.");
        var captured = rig.Capture();
        var wrongIdentity = captured with { Capture = captured.Capture with
            { Selection = captured.Capture.Selection with { Target = rig.TargetEntity with { Incarnation = Guid.NewGuid() } } } };
        Require(!rig.Qualify(wrongIdentity, out _, out _), "A capture with the wrong target incarnation survived.");
        var wrongOwner = captured with { Capture = captured.Capture with { Source = new(rig.Player.ActorId, Guid.NewGuid()) } };
        Require(!rig.Qualify(wrongOwner, out _, out var ownerReason)
            && ownerReason == "active-life-float-trace-runtime-or-owner-changed", "A stale source lease requalified a captured cast.");
        rig.RequireNoCasterMotion();
    }

    private static void VerifySelectionAndTrajectoryReplacement()
    {
        var retarget = new Rig(); retarget.Float(); retarget.Float(second: true);
        retarget.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var first = retarget.Capture();
        retarget.Select(retarget.SecondEntity);
        Require(!retarget.Qualify(first, out _, out var changed) && changed == "selected-target-selection-changed"
            && retarget.Qualify(null, out var fresh, out _) && fresh!.Capture.Selection.Target == retarget.SecondEntity,
            "Requalification silently switched the original input to another floating target.");
        retarget.RefuseBeforeResources(first);

        var clear = new Rig(); clear.Float(); clear.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var old = clear.Capture();
        clear.World.SetPlayerSummonTarget(clear.Player, 0);
        clear.Select(clear.TargetEntity);
        Require(clear.World.TryReadPlayerSelectedTarget(clear.Player, out var selected)
            && selected.Generation > old.Capture.Selection.Generation
            && !clear.Qualify(old, out _, out _), "Clear/reselect revived an old selection generation.");
        clear.RefuseBeforeResources(old);

        var renewed = new Rig(); renewed.Float(); renewed.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var original = renewed.Capture(); renewed.Float();
        Require(!renewed.Qualify(original, out _, out var replaced)
            && replaced == "active-life-float-trace-trajectory-replaced"
            && renewed.Qualify(null, out var replacement, out _)
            && replacement!.Capture.Trajectory.Generation > original.Capture.Trajectory.Generation,
            "A renewed public float reused an old trajectory generation.");
        renewed.RefuseBeforeResources(original);
    }

    private static void VerifyMovedSourceAndUnknownFrame()
    {
        var moved = new Rig(); moved.Float(); moved.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var captured = moved.Capture();
        Require(moved.World.MovePlayer(moved.Player, new(10.5f, 10))
            && moved.World.MovePlayer(moved.Player, new(10, 10)), "Source movement setup failed.");
        Require(!moved.Qualify(captured, out _, out var movement)
            && movement == "active-life-float-trace-source-anchor-changed",
            "Moving away and back revived the captured stationary support generation.");
        moved.RefuseBeforeResources(captured);

        var unknown = new Rig(); unknown.Float(withMovement: true);
        var trajectory = unknown.World.Snapshot().WorldEffectEvents.Last(item => item.VictimFloatTrajectory is not null).VictimFloatTrajectory!;
        Require(trajectory.SupportFrame is null && trajectory.FrameIssue is not null,
            "A same-batch forced move/float invented a stationary supporting frame.");
        unknown.Clock.Advance(TimeSpan.FromMilliseconds(100)); unknown.Select(unknown.TargetEntity);
        Require(!unknown.Qualify(null, out _, out var frame)
            && frame == "active-life-float-trace-height-frame-unavailable", "An unknown target support frame was traceable.");
        unknown.RequireNoCasterMotion();
    }

    private static void VerifyDelayedExpiryAndChangedSelection()
    {
        foreach (var change in new[] { "expiry", "retarget", "renew" })
        {
            var rig = new Rig(); rig.Float(); rig.Float(second: true);
            rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
            var captured = rig.Capture(); var hpBefore = rig.TargetHp; var resources = 0;
            var delay = change == "expiry" ? TimeSpan.FromSeconds(2) : TimeSpan.FromMilliseconds(200);
            Require(rig.World.TryBeginPlayerCenteredSkill(rig.Player, rig.Profile(captured, delay),
                () => { resources++; return new(true); }, out _) is null && resources == 1,
                "Delayed trace setup failed/" + change);
            if (change == "retarget") rig.Select(rig.SecondEntity);
            if (change == "renew") rig.Float();
            rig.Clock.Advance(delay);
            Require(rig.World.DispatchPlayerTargetSkills() == 0 && resources == 1 && rig.TargetHp == hpBefore
                && !rig.Runtime.Snapshot(rig.Owner).Any(item => item.Definition.EffectId == Rig.TraceRoot),
                "A delayed stale capture committed a motion/effect or consumed resources again/" + change);
            rig.RequireNoCasterMotion();
            if (change == "expiry")
                Require(!rig.Qualify(captured, out _, out _), "Expired capture was requalified after its refused cut.");
        }
    }

    private static void VerifyReservedTraceTargetWaitsForRelease()
    {
        foreach (var expiresWhileHeld in new[] { false, true })
        {
            var rig = new Rig(); rig.Float(); rig.Clock.Advance(TimeSpan.FromMilliseconds(100));
            var captured = rig.Capture(); var profile = rig.Profile(captured, TimeSpan.FromMilliseconds(200));
            var resources = 0;
            Require(rig.World.TryBeginPlayerCenteredSkill(rig.Player, profile,
                () => { resources++; return new(true); }, out _) is null && resources == 1,
                "Reserved-target delayed trace admission failed.");
            // Reserve only the victim and a different source. Holding the trace
            // caster itself would exercise the old self-target wait instead of
            // proving the newly added selected-victim read dependency.
            var external = rig.World.RegisterPlayer(2, 2, new(12, 10), 351, 351);
            var reservation = rig.World.TryReserveMapAction(Guid.NewGuid(), external, [rig.TargetEntity]);
            Require(reservation is not null && reservation.Source == external
                && reservation.Participants.Contains(rig.TargetEntity) && !reservation.Participants.Contains(rig.Owner),
                "External Map operation accidentally reserved the trace caster.");
            try
            {
                rig.Clock.Advance(expiresWhileHeld ? TimeSpan.FromSeconds(2) : TimeSpan.FromMilliseconds(200));
                Require(rig.World.DispatchPlayerTargetSkills() == 0 && resources == 1
                    && rig.World.ReadPlayerTargetSkillFaults().Count == 0
                    && !rig.Runtime.Snapshot(rig.Owner).Any(item => item.Definition.EffectId == Rig.TraceRoot),
                    "A held trace dependency was sampled/committed or incorrectly faulted before release.");
                Require(!rig.Qualify(captured, out _, out var reservedReason)
                    && reservedReason is not null && reservedReason.Contains("reserved", StringComparison.Ordinal),
                    "Private capture validation read through another operation's victim reservation.");
                rig.RequireNoCasterMotion();
                if (!expiresWhileHeld)
                {
                    rig.Clock.Advance(TimeSpan.FromMilliseconds(200));
                    Require(rig.World.DispatchPlayerTargetSkills() == 0 && rig.World.ReadPlayerTargetSkillFaults().Count == 0,
                        "A second dispatch bypassed the selected victim's Map reservation.");
                }
                reservation!.AbortBeforeCommit();
                if (expiresWhileHeld)
                {
                    Require(rig.World.DispatchPlayerTargetSkills() == 0 && resources == 1
                        && !rig.Qualify(captured, out _, out _)
                        && !rig.Runtime.Snapshot(rig.Owner).Any(item => item.Definition.EffectId == Rig.TraceRoot),
                        "A target trajectory that expired while held was revived after Map release.");
                    rig.RequireNoCasterMotion();
                }
                else
                {
                    Require(rig.Qualify(captured, out var sameCapture, out _) && ReferenceEquals(sameCapture, captured),
                        "Map release replaced the still-valid original capture.");
                    Require(captured.Capture.Trajectory.TrySample(rig.Now, out var currentSample),
                        "Map release lost the original trajectory's current sample.");
                    Require(rig.World.DispatchPlayerTargetSkills() == 1 && resources == 1,
                        "An unchanged trace capture did not resume after the external Map root released.");
                    var launch = rig.World.Snapshot().WorldEffectEvents.Last(item => item.Owner == rig.Owner && item.ActiveAirMotion is not null);
                    Require(launch.ActiveAirMotion is { } motion && ReferenceEquals(motion.TraceCapture, captured.Capture)
                        && Math.Abs(motion.HeightOrigin - currentSample.RelativeHeight) < .0001f
                        && motion.StartedAt == launch.At && launch.At == rig.Now,
                        "Resumed trace used its original due/admission sample instead of the actual post-release effect point.");
                }
            }
            finally { reservation!.AbortBeforeCommit(); }
        }
    }

    private sealed class Rig
    {
        internal const uint TraceRoot = 910010;
        private const uint FloatRoot = 910011;
        private const uint MovingFloatRoot = 910012;
        internal Clock Clock { get; } = new();
        internal SharedSceneInstance World { get; }
        internal ScenePlayerLease Player { get; }
        internal CombatEffectEntity Owner => new(Player.ActorId, Player.Token);
        internal CombatEffectEntity TargetEntity { get; }
        internal CombatEffectEntity SecondEntity { get; }
        internal CandidateCombatEffectRuntime Runtime { get; }
        internal IReadOnlySet<CombatEffectEntity> Interest { get; }
        private IReadOnlyDictionary<CombatEffectEntity, uint> SourceKeys { get; }
        internal PlayerOffensiveCacheSnapshot Cache { get; }
        internal TimeSpan Now => World.Snapshot().Elapsed;
        internal uint TargetHp => World.Snapshot().Actors.Single(actor => actor.ActorId == TargetEntity.ActorId).CurrentHp;

        internal Rig(PlayerTargetSkillServices? services = null)
        {
            var fields = Enumerable.Repeat("", 71).ToArray(); fields[0] = "1"; fields[1] = "M1"; fields[10] = "5";
            var biology = new SceneBiologyDefinition(1, "Memory trace target", null, "1", fields,
                TemplateMaxHp: 1000, TemplateLevel: 1, TemplateCategory: 1);
            var map = new SceneMapData(2, "Memory trace scene", "S002",
                [SceneTestData.Placement(1, biology, 10, 10), SceneTestData.Placement(2, biology, 10, 10)], [], [])
                { Collision = new(new(0, 0, 32, 32, 0x40, new byte[32 * 32])) };
            World = ZoneSceneRuntime.CreateSharedScene(map, Clock, new(SpawnRadius: 20, DespawnRadius: 30)).World;
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Memory source cache missing.");
            Cache = cache!;
            Player = World.RegisterPlayer(1, 1, new(10, 10), 351, 351, offensiveCache: Cache);
            var targets = World.Snapshot().Actors.Where(actor => actor.Kind == SceneActorKind.Biology).OrderBy(actor => actor.PlacementId).ToArray();
            Require(World.TryGetBiologyCombatTarget(Player, targets[0].ActorId, out var target), "First memory target capability missing.");
            Require(World.TryGetBiologyCombatTarget(Player, targets[1].ActorId, out var second), "Second memory target capability missing.");
            TargetEntity = new(target!.Actor.ActorId, target!.Incarnation);
            SecondEntity = new(second!.Actor.ActorId, second!.Incarnation);
            Interest = new HashSet<CombatEffectEntity> { TargetEntity, SecondEntity };
            if (services is not null)
            {
                Require(PlayerSkillExecutionAdapter.TryPrepareRuntime(World, Player, services, out var actualRuntime, out var actualKeys),
                    "Current production adapter runtime did not bind to memory scene participants.");
                Runtime = actualRuntime!;
                SourceKeys = actualKeys!;
                return;
            }
            var programs = new Dictionary<uint, CandidateCombatEffectProgram>
            {
                [TraceRoot] = Program(TraceRoot, new CandidateEffectTraceFloatCommand(1)),
                [FloatRoot] = Program(FloatRoot, new CandidateEffectFloatCommand(1, TimeSpan.FromSeconds(1.6))),
                [MovingFloatRoot] = Program(MovingFloatRoot, new CandidateEffectDisplacementCommand(1, 1, 102, 100, false, 0),
                    new CandidateEffectFloatCommand(2, TimeSpan.FromSeconds(1.6)))
            };
            Require(World.TrySelectCombatEffectRuntime(new(new('a', 64), new('b', 16), "memory-trace-public-mechanisms"),
                    random => new CandidateCombatEffectRuntime(id => programs.TryGetValue(id, out var p) ? new(p, null) : new(null, "memory-program-missing"),
                        (_, _, _) => null, random.Next), out var runtime), "Memory runtime selection failed.");
            Runtime = runtime!;
            Require(World.TryCommitCombatEffectState(Runtime.PrepareOwnerRegistrations(
                [new(Owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty),
                 new(TargetEntity, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty),
                 new(SecondEntity, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])),
                "Memory runtime did not bind to its actual scene owners.");
            Require(World.TryPrepareSpellParticipants(Player, Runtime, out var sourceKeys),
                "Memory graph lacks actual scene-assigned Buff source keys.");
            SourceKeys = sourceKeys!;
        }

        internal void Float(bool second = false, bool withMovement = false)
        {
            var target = second ? SecondEntity : TargetEntity;
            var proposal = Runtime.PrepareBatch([new(withMovement ? MovingFloatRoot : FloatRoot, Owner, target, 1, 1, 100)], Now);
            Require(World.TryCommitCombatEffectState(proposal, ResolveBindings(proposal.Result)),
                "The public memory victim-float proposal did not commit.");
        }

        internal void Select(CombatEffectEntity target) => World.SetPlayerSummonTarget(Player, target.ActorId, Interest);
        internal bool Qualify(ScenePlayerTraceSkillSource? original, out ScenePlayerTraceSkillSource? result, out string? reason)
            => World.TryQualifyPlayerTraceSkill(Player, Runtime, original, Interest, out result, out reason);
        internal ScenePlayerTraceSkillSource Capture()
        {
            Select(TargetEntity);
            Require(Qualify(null, out var source, out var reason), "Memory trace capture failed: " + reason);
            return source!;
        }
        internal ScenePlayerTargetSkillProfile Profile(ScenePlayerTraceSkillSource source, TimeSpan delay)
        {
            var raw = Enumerable.Repeat("", 87).ToArray(); raw[0] = "60001";
            var definition = new CurrentTargetedSkillDefinition(60001, 4, 0, 60001, 0, 0, 0, 0, 0, 1,
                new(0, 0, 0, 0, 0, 0, 0, 0, 0), "memory-trace-spell", "memory-trace-formula", raw)
                { TargetMode = 1, EffectIds = [TraceRoot], Presentation = new(0, 0, 1) };
            return new(definition, new(1, 1, 100, 0, 100, 0, 0), Cache, [delay], 0, 0, 0, "memory actionless trace self graph")
            {
                TraceAirSkill = source,
                SelfEffects = now => Runtime.PrepareBatch([new(TraceRoot, Owner, Owner, 1, 1, 100)], now),
                BuffNotifications = new((batch, _) => ResolveBindings(batch),
                    "Memory trace: ordinary metadata and actual scene-assigned source keys")
            };
        }
        private IReadOnlyList<CurrentEffectBuffBinding> ResolveBindings(CandidateEffectBatchResult batch)
            => CurrentOrdinaryEffectBuffBindings.Resolve(batch,
                transition => SourceKeys.GetValueOrDefault((transition.Change.After ?? transition.Change.Before).Caster),
                "Memory public ordinary graph; actual opaque scene-incarnation source key");
        internal void RefuseBeforeResources(ScenePlayerTraceSkillSource source)
        {
            var resources = 0;
            Require(World.TryBeginPlayerCenteredSkill(Player, Profile(source, TimeSpan.Zero),
                    () => { resources++; return new(true); }, out _) == ScenePlayerTargetSkillError.TraceTargetUnavailable
                && resources == 0, "Invalid original trace capture crossed the resource boundary.");
            RequireNoCasterMotion();
        }
        internal void RequireNoCasterMotion() => Require(!World.Snapshot().WorldEffectEvents.Any(item => item.Owner == Owner && item.ActiveAirMotion is not null),
            "A rejected trace published a caster air motion.");
    }

    private static CandidateCombatEffectProgram Program(uint id, params CandidateEffectOnceCommand[] commands)
        => new(Definition(id), [], [], commands, []);
    private static CurrentCombatEffectMacro Macro(int slot, uint kind, params decimal[] values) => new(slot, kind,
        Array.AsReadOnly(values.Select(value => value.ToString(CultureInfo.InvariantCulture)).ToArray()), new(kind, Array.AsReadOnly(values)));
    private static CurrentCombatEffectDefinition Definition(uint id, params CurrentCombatEffectMacro[] macros) => new(id,
        id.ToString(CultureInfo.InvariantCulture), 1, 1, 0, 0, 0, 0, 1, Array.AsReadOnly(macros), [], 0, 0,
        new('a', 64), new('b', 64), Array.AsReadOnly(Enumerable.Repeat("", 63).ToArray()));
    private sealed class Clock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(ticks);
        public void Advance(TimeSpan time) => ticks += time.Ticks;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
