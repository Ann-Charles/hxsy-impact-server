using Impact.Server.Domain;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    public static async Task VerifyPreparationLifecycle()
    {
        var f = PreparedFixture();
        await using var wire = await Transport.Open(f.Scene, f.Player);
        Require(await wire.Refresh(), "Preparation observer failed."); await wire.Drain();
        Require(f.Begin(() => new(true), out var plan) is null, "Preparation cast failed.");
        await wire.Refresh(); var packets = await wire.Drain();
        Require(packets.Count == 1 && packets[0].SequenceEqual(SkillCastPackets.Preparation(52601, 3,
            f.Target.Actor.ActorId, playPreparationAction: true)), "Preparation must publish only the native master charge start.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(299));
        Require(f.World.DispatchPlayerTargetSkills() == 0 && f.Hp == 1000, "Preparation caused an early impact.");
        await wire.Refresh(); Require((await wire.Drain()).Count == 0, "Preparation replayed before its deadline.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Require(f.World.DispatchPlayerTargetSkills() == 0, "Action start committed damage before its hit key.");
        await wire.Refresh(); packets = await wire.Drain();
        Require(packets.Count == 1 && packets[0].SequenceEqual(SkillCastPackets.TargetAction(plan!.CastId, plan.TargetActorId,
                plan.Profile.Definition.SkillId, (uint)plan.Profile.CooldownTenths, plan.SourcePosition,
                plan.Profile.Definition.AnimationSelector)), "Completed preparation sent an interrupt or lost its native action/bar clear.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 950, "Preparation shifted first damage incorrectly.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 900, "Preparation lost its follow-up cut.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(300));
        Require(f.Begin(() => new(true), out _) == ScenePlayerTargetSkillError.Cooldown,
            "Prepared skill cooldown started before its action.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(300));
        Require(f.Begin(() => new(true), out _) is null, "Prepared skill cooldown did not expire at action-start equality.");

        foreach (var cancellation in new[] { "movement", "death", "target-removed", "attributes", "lease" })
        {
            var cancelled = PreparedFixture();
            await using var cancelWire = await Transport.Open(cancelled.Scene, cancelled.Player);
            await cancelWire.Refresh(); await cancelWire.Drain();
            Require(cancelled.Begin(() => new(true), out _) is null, "Cancellation fixture failed.");
            await cancelWire.Refresh(); await cancelWire.Drain();
            switch (cancellation)
            {
                case "movement": Require(cancelled.World.MovePlayer(cancelled.Player, new(100, 0)), "Movement failed."); break;
                case "death":
                    Require(cancelled.World.TryCommitPlayerHealth(cancelled.Player,
                        a => new ScenePersistedHealth<bool>(true, 0, a.MaxHp), out _), "Death failed."); break;
                case "target-removed":
                    Require(cancelled.World.TryDamage(cancelled.Player, cancelled.Target.Actor.ActorId, 1000, 10).Error is null,
                        "Target death failed."); cancelled.Clock.Advance(TimeSpan.FromSeconds(5)); break;
                case "attributes":
                    var changed = CharacterInitialProfile.Create(4) with { CurrentHp = 351, MaxHp = 351, DerivedField72 = 200 };
                    Require(cancelled.World.TryCommitPlayerHealth(cancelled.Player,
                        a => new ScenePersistedHealth<bool>(true, a.CurrentHp, a.MaxHp, changed), out _), "Attribute change failed."); break;
                case "lease":
                    cancelled.World.DetachPlayer(cancelled.Player);
                    var replacement = cancelled.World.RegisterPlayer(cancelled.Player.ActorId, 1, new(0, 0), 351, 351,
                        offensiveCache: cancelled.Profile.SourceCache);
                    await using (var newWire = await Transport.Open(cancelled.Scene, replacement))
                    {
                        await newWire.Refresh();
                        Require((await newWire.Drain()).All(p => Id(p) is not (63186 or SkillCastPackets.ActionMessage or SkillCastPackets.StartMessage)),
                            "Replacement lease inherited old preparation packets.");
                    }
                    break;
            }
            Require(cancelled.World.DispatchPlayerTargetSkills() == 0, $"{cancellation} preparation still damaged.");
            var journal = cancelled.World.Snapshot().PlayerSkillEvents!;
            Require(journal.Count(e => e.Kind == SceneOrdinaryCombatEventKind.Cancelled) == 1
                && journal.All(e => e.Kind is SceneOrdinaryCombatEventKind.Preparing or SceneOrdinaryCombatEventKind.Cancelled),
                $"{cancellation} lost or duplicated cancellation.");
            if (cancellation != "lease")
            {
                await cancelWire.Refresh(); var stopped = await cancelWire.Drain();
                Require(stopped.Count(p => p.SequenceEqual(SkillCastPackets.ClearPreparation(cancelled.Player.ActorId, 52601))) == 1
                    && stopped.All(p => Id(p) != SkillCastPackets.ActionMessage),
                    $"{cancellation} did not clear/release native preparation, including lost target visibility.");
                await cancelWire.Refresh(); Require((await cancelWire.Drain()).All(p => Id(p) is not (63186 or SkillCastPackets.ActionMessage)),
                    $"{cancellation} replayed the preparation end.");
            }
            cancelled.Clock.Advance(TimeSpan.FromSeconds(1));
            Require(cancelled.World.DispatchPlayerTargetSkills() == 0, $"{cancellation} resurrected delayed damage.");
        }
    }

    private static Fixture PreparedFixture()
    {
        var fixture = new Fixture();
        fixture.Profile = fixture.Profile with { Preparation = new(52601, 3),
            HitOffsets = [TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(700)] };
        return fixture;
    }
}
