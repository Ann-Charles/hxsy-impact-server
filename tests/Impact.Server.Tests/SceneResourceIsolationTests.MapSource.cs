using Impact.Server.Domain;

internal static partial class SceneResourceIsolationTests
{
    internal static Task ImpactResourcePhaseInputs()
    {
        var f = new Fixture(); var calls = 0;
        ScenePlayerImpactResourceInputs? captured = null;
        var before = f.FirstHp;
        Require(f.World.TryBeginPlayerTargetSkill(f.First, f.Target, Fixture.TargetAttributes, f.Skill,
            () => new(true), out var plan, impactObservationCommit: inputs =>
            {
                calls++; captured = inputs;
                var stillProtected = false;
                try { _ = f.World.PlayerFuryAttackPercent(f.First); }
                catch (InvalidOperationException) { stillProtected = true; }
                Require(stillProtected, "Typed impact capture removed the no-reentry resource boundary.");
                return new(true, f.Profile with { CurrentHp = inputs.CurrentHp }, f.Skill.Attacker, inputs.SourceCache);
            }) is null && plan is not null, "Typed impact resource fixture failed cast admission.");
        f.DamageFirst(10);
        Require(f.World.DispatchPlayerTargetSkills() == 1 && calls == 1 && captured is { } frame
            && frame.Source == f.First && frame.CastId == plan!.CastId
            && frame.Target == new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation)
            && frame.CurrentHp == before - 10 && frame.FuryAttackPercent == 0
            && frame.SourceCache == f.Skill.SourceCache && f.World.DispatchPlayerTargetSkills() == 0 && calls == 1,
            "Impact callback used cast-time HP, lost the actual target/cast/cache/Fury phase, or ran twice.");
        return Task.CompletedTask;
    }

    internal static Task NonFreezingMapSource()
    {
        var f = new Fixture();
        var root = Guid.NewGuid();
        var held = f.World.TryObserveMapSource(root, f.First)
            ?? throw new InvalidOperationException("Actual role source observation was unavailable.");
        try
        {
            Require(held.IsObservation && !f.World.IsMapActionReserved(f.First),
                "Read-only source entered the mutating actor reservation set.");
            var before = held.Inspect(() => f.World.Snapshot().Actors.Single(actor => actor.ActorId == f.First.ActorId));
            Require(f.World.ObservePlayerMovement(f.First, new(1, 0)) is { Accepted: true },
                "Read-only asset source blocked its own role's actual movement.");
            f.DamageFirst(10);
            Require(f.FirstHp == before.CurrentHp - 10 && before.Position == new ScenePoint(0, 0),
                "Read-only source blocked incoming monster damage or mutated its frozen source value.");
            Require(f.Begin(f.First, () => new(true), out _) is null && f.World.DispatchPlayerTargetSkills() == 1,
                "Read-only asset source blocked its own role's real skill/impact Tick.");
            Require(f.World.MovePlayer(f.Second, new(1, 1)), "Source observation blocked an unrelated role.");
            Require(!f.World.DetachPlayer(f.First) && !f.World.UnregisterPlayer(f.First),
                "A still-owned source observation lost its actual entry through direct detach.");
            var refusedMutation = false;
            try { held.Inspect(() => { f.World.ValidateMapBusinessChange(f.First, new() { CurrentHp = 1 }); return true; }); }
            catch (InvalidDataException) { refusedMutation = true; }
            Require(refusedMutation, "A read-only source became a mutating Map preparation capability.");
            Require(f.World.FreezeMapPlayerRetirement(f.First)
                && !f.World.TryCaptureRetiredMapPlayer(f.First, out _, out _, out _, out _, out _),
                "Retirement detached a role with an unresolved original source observation.");
        }
        finally { held.AbortBeforeCommit(); }
        Require(f.World.TryCaptureRetiredMapPlayer(f.First, out _, out _, out _, out _, out _)
            && f.World.TryObserveMapSource(Guid.NewGuid(), f.First) is null,
            "Exact observation closure failed to release retirement or a retired lease gained a new source.");
        return Task.CompletedTask;
    }
}
