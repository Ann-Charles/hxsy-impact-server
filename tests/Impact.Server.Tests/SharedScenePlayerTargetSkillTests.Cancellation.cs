using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyTerminalCancellation()
    {
        var faulted = new Fixture();
        faulted.Profile = faulted.Profile with
        {
            Definition = faulted.Profile.Definition with { EffectIds = [900001], EnchantId = 900001 },
            EffectKeys = [true, false],
            Effects = new(_ => throw new InvalidDataException("fixture-terminal-effect-preparation"),
                "Explicit whole-cut rejection before effect/HP publication")
        };
        await using (var wire = await Transport.Open(faulted.Scene, faulted.Player))
        {
            await wire.Refresh(); await wire.Drain();
            Require(faulted.Begin(() => new(true), out var plan) is null && await wire.Refresh(),
                "Terminal fault fixture did not publish its admitted action.");
            var start = await wire.Drain();
            Require(start.Any(packet => Id(packet) == SkillCastPackets.StartMessage)
                && start.Any(packet => Id(packet) == SkillCastPackets.ActionMessage),
                "Terminal fault fixture lacks its real native start/action.");
            faulted.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(faulted.World.DispatchPlayerTargetSkills() == 0 && faulted.Hp == 1000,
                "An aborted effect preparation published an HP cut.");
            var fault = faulted.World.ReadPlayerTargetSkillFaults().Single();
            Require(fault.CastId == plan!.CastId && fault.Reason == "skill-effect-adapter-error: InvalidDataException",
                "The terminal cancel hid the actual production failure diagnostic.");
            Require(await wire.Refresh(), "Terminal fault observer lost its lease.");
            var terminal = await wire.Drain();
            Require(terminal.Count == 1 && terminal[0].SequenceEqual(
                    SkillCastPackets.ClearPreparation(faulted.Player.ActorId, plan.Profile.Definition.SkillId)),
                "A started instant fault did not send exactly one native cancellation, or invented a hit/result.");
            faulted.World.DispatchPlayerTargetSkills();
            Require(await wire.Refresh() && (await wire.Drain()).Count == 0
                && faulted.World.Snapshot().PlayerSkillEvents!.Count(item => item.Kind == SceneOrdinaryCombatEventKind.Cancelled) == 1,
                "The same aborted action repeated its cancellation after a later Tick/refresh.");
        }

        var controlled = new Fixture();
        controlled.Profile = controlled.Profile with
        { ControlQualification = new(CandidateSpellControlKind.Magic, "Explicit real NoMagic interruption fixture") };
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        await VerifyDirectFloatAndUnknownControls(programs);
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0,
            (_, _, _) => null, (_, _, _, _) => new(true, true, "Qualified living-player NoMagic source"));
        var own = new CombatEffectEntity(controlled.Player.ActorId, controlled.Player.Token);
        var target = new CombatEffectEntity(controlled.Target.Actor.ActorId, controlled.Target.Incarnation);
        runtime.RegisterOwner(own, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        var unrelatedLease = controlled.World.RegisterPlayer(2, 2, new(0, 0), 351, 351);
        await using (var owner = await Transport.Open(controlled.Scene, controlled.Player))
        await using (var unrelated = await Transport.Open(controlled.Scene, unrelatedLease))
        {
            await owner.Refresh(); await unrelated.Refresh(); await owner.Drain(); await unrelated.Drain();
            Require(controlled.Begin(() => new(true), out var plan) is null, "Controlled instant action did not begin.");
            await owner.Refresh(); await owner.Drain();
            Require(controlled.World.TryCommitCombatEffectState(runtime.PrepareBatch(
                    [new(43713, target, own, 1, 1, 10)], TimeSpan.Zero)),
                "The existing real control effect could not interrupt the action.");
            Require(controlled.World.ReadPlayerTargetSkillFaults().Single().Reason == "skill-interrupted-by-control-effect"
                && controlled.Hp == 1000, "A lawful control cancellation was confused with a successful damage cut.");
            await owner.Refresh(); await unrelated.Refresh();
            var cancelled = await owner.Drain(); var unrelatedFrames = await unrelated.Drain();
            Require(cancelled.Count(packet => packet.SequenceEqual(SkillCastPackets.ClearPreparation(
                    controlled.Player.ActorId, plan!.Profile.Definition.SkillId))) == 1
                && cancelled.All(packet => Id(packet) != SkillResultPackets.Message)
                && unrelatedFrames.All(packet => Id(packet) != SkillCastPackets.CancellationMessage),
                "A real control lost its exact native terminal state or cancelled an unrelated player's native action.");
            controlled.Clock.Advance(TimeSpan.FromSeconds(1));
            controlled.World.Snapshot();
            Require(controlled.Begin(() => new(true), out _) is null, "Control expiry did not restore ordinary casting.");
            await owner.Refresh(); await owner.Drain();
            controlled.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(controlled.World.DispatchPlayerTargetSkills() == 1 && controlled.Hp < 1000,
                "A role did not resume real damage after a legitimate interruption.");
            await owner.Refresh();
            var recovered = await owner.Drain();
            Require(recovered.Any(packet => Id(packet) == SkillResultPackets.Message)
                && recovered.All(packet => Id(packet) != SkillCastPackets.CancellationMessage),
                "A successful recovered cut emitted cancellation or lacked its native result.");
        }

        var preparing = PreparedFixture();
        await using (var wire = await Transport.Open(preparing.Scene, preparing.Player))
        {
            await wire.Refresh(); await wire.Drain();
            Require(preparing.Begin(() => new(true), out var plan) is null, "Preparation cancellation fixture did not begin.");
            await wire.Refresh(); await wire.Drain();
            Require(preparing.World.MovePlayer(preparing.Player, new(1, 0)), "Preparation movement failed.");
            Require(preparing.World.ReadPlayerTargetSkillFaults().Single().Reason == "skill-cancellation-cause-unclassified",
                "An unclassified cancellation silently lost its diagnostic or became a lawful control interruption.");
            await wire.Refresh();
            var frames = await wire.Drain();
            Require(frames.Count(packet => packet.SequenceEqual(SkillCastPackets.ClearPreparation(
                    preparing.Player.ActorId, plan!.Profile.Preparation!.SkillId))) == 1
                && frames.All(packet => Id(packet) != SkillResultPackets.Message),
                "The common terminal path lost the original native preparation master skill or invented damage.");
        }
    }

    private static async Task VerifyDirectFloatAndUnknownControls(ClientCombatEffectProgramCatalog programs)
    {
        foreach (var mode in new[] { "float", "ground-displacement", "unknown-state", "unknown-classification" })
        {
            var fixture = mode == "ground-displacement"
                ? new Fixture(collision: SceneCollisionTests.OpenMap(), sourcePosition: new(20, 20), targetPosition: new(10, 20))
                : new Fixture();
            var own = new CombatEffectEntity(fixture.Player.ActorId, fixture.Player.Token);
            var target = new CombatEffectEntity(fixture.Target.Actor.ActorId, fixture.Target.Incarnation);
            var floating = new CandidateCombatEffectProgram(
                new(900002, "synthetic-float", 0, 1, 0, 0, 0, 0, 1, [], [], 0, 0,
                    new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()),
                [], [], mode == "ground-displacement"
                    ? [new CandidateEffectDisplacementCommand(1, 20, 105, 30, false, 0)]
                    : [new CandidateEffectFloatCommand(1, TimeSpan.FromMilliseconds(1600))], []);
            var runtime = new CandidateCombatEffectRuntime(id => id == floating.Definition.EffectId
                    ? new(floating, null) : programs.Get(id), (_, _, _) => null, _ => 0,
                (_, _, _) => null, (_, _, _, _) => new(true, true, "Qualified explicit control fixture"));
            Require(fixture.World.TryEnsureCombatEffectOwners(runtime, [own, target]),
                "Control diagnostic fixture failed real scene owner registration.");
            await using var wire = await Transport.Open(fixture.Scene, fixture.Player);
            await wire.Refresh(); await wire.Drain();
            Require(fixture.Begin(() => new(true), out var plan) is null && await wire.Refresh(),
                "Control diagnostic fixture did not publish its started action.");
            await wire.Drain();
            var proposal = mode == "unknown-state"
                ? runtime.PrepareExternalStateUpdate(own, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.Unknown)
                : runtime.PrepareBatch([new(mode is "float" or "ground-displacement" ? floating.Definition.EffectId : 43713,
                    target, own, 1, 1, 10)], TimeSpan.Zero);
            Require(fixture.World.TryCommitCombatEffectState(proposal), "Control diagnostic fixture could not publish its input.");
            Require(fixture.World.DispatchPlayerTargetSkills() == 0 && fixture.Hp == 1000,
                "A directly floating or unknown-control role committed damage.");
            var reason = mode switch
            {
                "float" => "skill-interrupted-by-control-effect",
                "ground-displacement" => "skill-interrupted-by-forced-movement",
                "unknown-state" => "skill-control-state-unqualified",
                _ => "skill-control-classification-unqualified"
            };
            var fault = fixture.World.ReadPlayerTargetSkillFaults().Single();
            Require(fault.CastId == plan!.CastId && fault.Reason == reason,
                "The exact native cancellation lost its control cause or misclassified unknown qualification as lawful control.");
            await wire.Refresh();
            var frames = await wire.Drain();
            Require(frames.Count(packet => packet.SequenceEqual(SkillCastPackets.ClearPreparation(
                    fixture.Player.ActorId, plan.Profile.Definition.SkillId))) == 1
                && frames.All(packet => Id(packet) != SkillResultPackets.Message)
                && (mode == "ground-displacement"
                    ? fixture.World.Snapshot().WorldEffectEvents is [{ Action: 105, FloatDuration: null }]
                    : fixture.Begin(() => new(true), out _) == ScenePlayerTargetSkillError.SourceControlled),
                "A blocked role lost its one native cancellation or the existing admission qualification was loosened.");
        }
    }
}
