using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static Task VerifyPlayerSkillMovement()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var effectSource = resources.GetSourceInfo("C_Enchant.ini")!;
        var moving = programs.Get(52603).Program ?? throw new Exception("Current Holy Sword root is missing.");
        Require(moving.Movement.Single() is { MoveCaster: true, Action: 108 }, "Current leap movement metadata differs.");
        Fixture Make(SceneCollisionMap? map, bool prepare = false, bool miss = false)
        {
            var f = new Fixture(collision: map, sourcePosition: new(1, 20), targetPosition: new(8, 20),
                combatRandom: miss ? new MissRandom() : new HitRandom(), periodicDefence: 0);
            Require(f.World.TrySelectCombatEffectRuntime(new(effectSource.Sha256, effectSource.ResourceHash, "synthetic-player-movement"), random =>
                f.World.CreateOrdinarySpellEffectRuntime(programs.Get, random), out var runtime)
                && f.World.TryPrepareSpellParticipants(f.Player, runtime!, out _), "Movement runtime qualification failed.");
            f.Profile = f.Profile with { Movement = new(runtime!, new uint[] { 52603 }, "current canonical movement root"),
                Definition = f.Profile.Definition with { EffectIds = new uint[] { 52603 } },
                Attacker = f.Profile.Attacker with { FinalHitRatePercent = miss ? -50 : f.Profile.Attacker.FinalHitRatePercent },
                Preparation = prepare ? new(52603, 3) : null,
                HitOffsets = prepare ? [TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(700)] : f.Profile.HitOffsets };
            Require(f.World.CanExecuteSpellMovement(runtime!, [52603], new(f.Player.ActorId, f.Player.Token),
                new(f.Target.Actor.ActorId, f.Target.Incarnation)) == (map is not null)
                && f.World.Snapshot().WorldEffectEvents.Count == 0,
                "Movement preflight changed positions or misqualified collision data.");
            return f;
        }
        foreach (var wall in new[] { false, true })
        {
            var f = Make(wall ? SceneCollisionTests.Wall(10) : SceneCollisionTests.OpenMap());
            var admission = f.Begin(() => new(true), out var plan);
            Require(admission is null && f.World.Snapshot().WorldEffectEvents.Count == 1,
                $"The admitted instant cast did not publish exactly one movement before Started: {admission}.");
            Require(f.World.DispatchPlayerTargetSkills() == 0 && f.Hp == 1000, "Leap phase committed damage too early.");
            var move = f.World.Snapshot().WorldEffectEvents.Single();
            Require(move.Owner == new CombatEffectEntity(f.Player.ActorId, f.Player.Token) && move.Action == 108
                && move.Position.X > 1 && move.Position.X < (wall ? 5 : 8)
                && f.World.Snapshot().Actors.Single(a => a.ActorId == f.Player.ActorId).Position == move.Position
                && plan!.ActionPosition == move.Position && move.PlayerSkillCastId == plan.CastId,
                "Leap did not move its caster toward the target or crossed the wall.");
            f.World.DispatchPlayerTargetSkills();
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 950, "Leap lost its first hit.");
            f.Clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 900
                && f.World.Snapshot().WorldEffectEvents.Count == 1, "Hit keys replayed leap or lost follow-up damage.");
        }
        var charged = Make(SceneCollisionTests.OpenMap(), prepare: true);
        Require(charged.Begin(() => new(true), out _) is null, "Charged leap admission failed.");
        charged.Clock.Advance(TimeSpan.FromMilliseconds(299)); charged.World.DispatchPlayerTargetSkills();
        Require(charged.World.Snapshot().WorldEffectEvents.Count == 0, "Charged leap moved during preparation.");
        charged.Clock.Advance(TimeSpan.FromMilliseconds(1)); charged.World.DispatchPlayerTargetSkills();
        Require(charged.World.Snapshot().WorldEffectEvents.Count == 1 && charged.Hp == 1000,
            "Charged leap did not move before its delayed first hit.");
        var missing = Make(null); var calls = 0;
        Require(missing.Begin(() => { calls++; return new(true); }, out _) == ScenePlayerTargetSkillError.ResourceRejected
            && calls == 0 && missing.World.Snapshot().PlayerSkillEvents!.Count == 0,
            "Missing collision consumed cast resources or silently admitted movement.");
        var cancelled = Make(SceneCollisionTests.OpenMap(), prepare: true);
        Require(cancelled.Begin(() => new(true), out _) is null, "Cancelled leap admission failed.");
        cancelled.World.TryCommitPlayerHealth(cancelled.Player, a => new ScenePersistedHealth<bool>(true, 0, a.MaxHp), out _);
        cancelled.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(cancelled.World.DispatchPlayerTargetSkills() == 0 && cancelled.World.Snapshot().WorldEffectEvents.Count == 0,
            "Dead source completed its leap.");
        var missed = Make(SceneCollisionTests.OpenMap(), miss: true);
        Require(missed.Begin(() => new(true), out _) is null, "Missed leap admission failed.");
        missed.Clock.Advance(TimeSpan.FromMilliseconds(200)); missed.World.DispatchPlayerTargetSkills();
        Require(missed.World.Snapshot().WorldEffectEvents.Count == 1 && missed.Hp == 1000,
            $"Movement/miss mismatch: moves={missed.World.Snapshot().WorldEffectEvents.Count}, hp={missed.Hp}, "
                + $"faults={string.Join(';', missed.World.ReadPlayerTargetSkillFaults().Select(f => f.Reason))}.");
        return Task.CompletedTask;
    }
}
