using Impact.Server.Domain;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static void VerifyBaseDamageAtImpact()
    {
        var f = new Fixture();
        var groupFlat = 0;
        var reads = 0;
        var committed = false;
        var changed = CharacterInitialProfile.Create(4) with { DerivedField72 = 200 };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(changed, out var changedCache), "Changed source fixture failed.");
        f.Profile = f.Profile with
        {
            Definition = f.Profile.Definition with { Damage = f.Profile.Definition.Damage with { AttrPlus = 1, AttrPlusRate = 50 } },
            BaseDamage = new(context =>
            {
                reads++;
                Require(committed && context.At == TimeSpan.FromMilliseconds(200)
                    && context.Attacker.FinalMagicDamage == 200 && context.SourceCache == changedCache
                    && context.Target.Incarnation == f.Target.Incarnation,
                    "Base inputs were read before impact resources or from a stale participant.");
                try { f.World.MovePlayer(f.Player, new(1, 1)); throw new Exception("Base provider mutated the scene."); }
                catch (InvalidOperationException) { }
                return new(1, null, groupFlat, null, "qualified live base input fixture");
            }, "explicit base source fixture")
        };
        Require(f.World.TryBeginPlayerTargetSkill(f.Player, f.Target, TargetAttributes, f.Profile, () => new(true), out _,
            impactCommit: (_, _) =>
            {
                committed = true;
                return new(true, changed, f.Profile.Attacker with { FinalMagicDamage = 200 }, changedCache);
            }) is null && reads == 0, "A base source was resolved at reservation instead of first impact.");
        groupFlat = 30;
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 835 && reads == 1,
            "First impact did not use the committed magic input, AttrPlus and live group value.");
        groupFlat = 500;
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchPlayerTargetSkills() == 1 && f.Hp == 670 && reads == 1,
            "Later cuts reran the base source instead of retaining the first-impact total.");
    }

    private static void VerifyPerVictimBaseDamageQualification()
    {
        foreach (var failure in new[] { "", "unknown", "selector", "overflow" })
        {
            var clock = new Clock();
            var random = new HitRandom();
            var world = new SharedSceneInstance(new("base-area-fixture"),
                [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
                 new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f)],
                clock, combatRandom: random);
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Base area cache failed.");
            var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToDictionary(a => a.PlacementId, a => a.ActorId);
            Require(world.TryGetBiologyCombatTarget(player, actors[1], out var target), "Base area target failed.");
            var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
                new(100, 0, 0, 0, 0, 0, 0, 2, 50), "synthetic-spell", "synthetic-formula", [])
                { Presentation = new(0, 0, 1) };
            var reads = new List<uint>();
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(200)], 35, 12, 6.5f, "qualified per-victim base fixture")
            {
                Area = new(5, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = TargetAttributes, [2] = TargetAttributes },
                    state => state.IsComplete, "qualified circle fixture"),
                BaseDamage = new(context =>
                {
                    reads.Add(context.Target.Actor.ActorId);
                    var second = context.Target.Actor.ActorId == actors[2];
                    if (second && failure == "unknown") return null;
                    return new(second && failure == "selector" ? (ushort)3 : (ushort)2,
                        second ? 200 : 100, second && failure == "overflow" ? int.MaxValue : 10,
                        null, "explicit selected ability fixture");
                }, "per-victim base input source fixture")
            };
            Require(world.TryBeginPlayerTargetSkill(player, target!, TargetAttributes, profile, () => new(true), out _) is null,
                "A qualified base adapter could not reserve the skill.");
            clock.Advance(TimeSpan.FromMilliseconds(200));
            var cuts = world.DispatchPlayerTargetSkills();
            var hp = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).ToDictionary(a => a.PlacementId, a => a.CurrentHp);
            Require(reads.SequenceEqual(new[] { actors[1], actors[2] }), "Base inputs were shared between area victims.");
            Require(failure.Length == 0 ? cuts == 2 && hp[1] == 840 && hp[2] == 790 && random.Calls == 4
                : cuts == 0 && hp[1] == 1000 && hp[2] == 1000
                    && (failure == "overflow" ? random.Calls > 0 : random.Calls == 0)
                    && world.ReadPlayerTargetSkillFaults().Count == 1,
                "An unavailable later base owner consumed RNG or left a partial area hit.");
            Require(failure == "overflow" ? world.ReadPlayerTargetSkillFaults().Single().Reason.StartsWith("skill-damage-calculation-failed:", StringComparison.Ordinal)
                : failure.Length == 0 || world.ReadPlayerTargetSkillFaults().Single().Reason == "skill-base-damage-owner-qualification-failed",
                "The fault journal attributed the new base stage to an unrelated element failure.");
            Require(world.DispatchPlayerTargetSkills() == 0, "A completed or failed base action was retried.");
        }
    }
}
