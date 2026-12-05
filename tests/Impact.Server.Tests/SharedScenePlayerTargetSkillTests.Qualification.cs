using Impact.Server.Domain;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyReservedQualification()
    {
        var f = new Fixture();
        f.World.UseScheduledSnapshots();
        var source = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        var other = f.World.RegisterPlayer(99, 99, new(1, 1), 100, 100);
        var unrelated = f.World.TryReserveMapAction(Guid.NewGuid(), other, [])
            ?? throw new InvalidOperationException("Unrelated qualification fixture reservation failed.");
        var prior = f.World.TryReserveMapAction(Guid.NewGuid(), f.Player, [target])
            ?? throw new InvalidOperationException("Actual source/target reservation failed.");
        var refused = f.World.TryReserveMapAction(Guid.NewGuid(), f.Player, [target], out var pending);
        Require(refused is null && pending.Count == 1 && !pending[0].IsCompleted,
            "Participant wait did not retain exactly the original source/target operation.");
        var stale = f.Player with { Token = Guid.NewGuid() };
        Require(f.World.TryReserveMapAction(Guid.NewGuid(), stale, [target], out var stalePending) is null
            && stalePending.Count == 0,
            "An invalid incarnation was granted another lease's completion dependency.");
        var dead = f.World.RegisterPlayer(100, 100, new(1, 1), 0, 100);
        Require(f.World.TryReserveMapAction(Guid.NewGuid(), dead, [target], out var deadSourcePending) is null
            && deadSourcePending.Count == 0,
            "A dead source waited on the valid target's actual reserved result.");
        Require(f.World.TryReserveMapAction(Guid.NewGuid(), f.Player,
            [new(dead.ActorId, dead.Token)], out var deadTargetPending) is null && deadTargetPending.Count == 0,
            "A dead target inherited a busy source's root instead of retaining its qualification refusal.");
        Require(f.World.TryReserveMapAction(Guid.NewGuid(), f.Player,
            [target with { Incarnation = Guid.NewGuid() }], out var missingTargetPending) is null
            && missingTargetPending.Count == 0,
            "A missing target incarnation inherited a busy source's completion dependency.");
        prior.AbortBeforeCommit();
        await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(1));
        var actual = f.World.TryReserveMapAction(Guid.NewGuid(), f.Player, [target], out var afterPrior)
            ?? throw new InvalidOperationException("Settled source did not admit its next real native input.");
        Require(afterPrior.Count == 0 && actual.Participants.ToHashSet().SetEquals(new[] { source, target })
            && f.World.IsMapActionReserved(other),
            "Source admission waited for an unrelated role or changed the actual participant set.");
        actual.AbortBeforeCommit(); unrelated.AbortBeforeCommit();

        // The original cache and formula guards remain authoritative. A changed
        // source must fail before the resource boundary, then a fresh complete
        // descriptor captured under a real reservation can use the same path.
        var changed = CharacterInitialProfile.Create(4) with { DerivedField72 = 200 };
        Require(f.World.TryCommitPlayerHealth(f.Player,
            actor => new ScenePersistedHealth<bool>(true, actor.CurrentHp, actor.MaxHp,
                changed with { CurrentHp = actor.CurrentHp, MaxHp = actor.MaxHp }), out _, memoryOnly: true),
            "Qualification fixture could not change its actual source attributes.");
        var held = f.World.TryReserveMapAction(Guid.NewGuid(), f.Player, [target])
            ?? throw new InvalidOperationException("Fresh qualification reservation failed.");
        Require(f.World.PreflightMapTargetSkill(held, f.Target, TargetAttributes, f.Profile, 0)
            == ScenePlayerTargetSkillError.SourceProfileChanged,
            "A stale source descriptor bypassed its original cache guard.");
        var fresh = held.Inspect(() =>
        {
            Require(f.World.TryReadPlayerState(f.Player, out var actor, out _) && actor.OffensiveCache is not null,
                "Reserved source did not expose its current exact attributes.");
            return f.Profile with { SourceCache = actor!.OffensiveCache!,
                FormulaSourceState = f.World.CaptureCommittedPlayerEnchants(f.Player) };
        });
        Require(f.World.PreflightMapTargetSkill(held, f.Target, TargetAttributes, fresh, 0) is null
            && f.World.Snapshot().PlayerSkillEvents!.Count == 0,
            "Fresh reserved qualification failed, consumed resources or published a speculative cast.");
        var calls = 0;
        Require(held.Install(() => f.World.TryBeginPlayerTargetSkill(f.Player, f.Target, TargetAttributes,
            fresh, () => { calls++; return new(true); }, out _)) is null && calls == 1,
            "Actual reserved acceptance did not consume its source exactly once.");
        Require(f.World.TryReserveMapAction(Guid.NewGuid(), f.Player, [target], out var committedPending) is null
            && committedPending.Count == 1 && !committedPending[0].IsCompleted,
            "An installed result lost its real completion dependency before publication closed.");
        held.ConfirmCompletion();
        await Task.WhenAll(committedPending).WaitAsync(TimeSpan.FromSeconds(1));
        Require(f.World.Snapshot().PlayerSkillEvents!.Count == 1,
            "One accepted native input published a duplicate or missing skill start.");
    }
}
