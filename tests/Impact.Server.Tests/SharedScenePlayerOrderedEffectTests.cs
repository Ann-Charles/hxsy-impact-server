using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static void VerifyOrderedEffectsBetweenVictims()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        foreach (var failure in new[] { "", "damage", "effect", "roots", "stale", "probability", "wrong-probability", "wrong-duration", "base", "base-unknown",
            "buff-missing", "buff-owner", "buff-reentry", "wrong-level" })
        {
            var clock = new Clock();
            var world = new SharedSceneInstance(new("ordered-area-fixture"),
            [new(1, 1, new(4, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f),
             new(2, 2, new(5, 0), IsOffensiveTarget: true, InitialMaxHp: 1000, InitialLevel: 1, BodyRadius: .5f)],
                clock, combatRandom: new UnusedOrderedRandom());
            Require(PlayerOffensiveCacheSnapshot.TryCreate(CharacterInitialProfile.Create(4), out var cache), "Cache fixture failed.");
            var player = world.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var actors = world.Snapshot().Actors.Where(a => a.Kind == SceneActorKind.Biology).OrderBy(a => a.PlacementId).ToArray();
            var targets = actors.Select(a => { world.TryGetBiologyCombatTarget(player, a.ActorId, out var t); return t!; }).ToArray();
            var primary = targets[1]; // Prove primary precedes the smaller actor ID.
            var source = new CombatEffectEntity(player.ActorId, player.Token);
            var draws = new List<int>();
            var runtime = new CandidateCombatEffectRuntime(programs.Get,
                (_, _, target) => failure == "effect" && target.ActorId == targets[0].Actor.ActorId ? "fixture-later-admission-unknown" : null,
                bound => { draws.Add(bound); return 0; }, (_, _, _) => null);
            runtime.RegisterOwner(source, SceneKnownEnchantState.KnownEmpty);
            foreach (var target in targets) runtime.RegisterOwner(new(target.Actor.ActorId, target.Incarnation), SceneKnownEnchantState.KnownEmpty);
            var definition = new CurrentTargetedSkillDefinition(51502, 4, 2030, 51502, 35, 0, 2, 5, 0, 1,
                new(100, 0, 0, 0, 4, 0, 0, 0, 0), "synthetic-spell", "synthetic-formula", [])
                { Presentation = new(0, 0, 1), EnchantId = 120678, EffectIds = [120678],
                    RootEffects = new ClientTargetedSkillCatalog(resources).Get(52334, 1)!.RootEffects,
                    RegisteredFormulaSelection = new(51502, 1, 2, 1, 1,
                        new(0, 0, 0, "explicit synthetic ordered registration fixture")) };
            if (failure == "probability") definition = definition with { RootEffects = definition.RootEffects! with { ProbabilityByte = 0 } };
            if (failure is "base" or "base-unknown")
                definition = definition with { Damage = definition.Damage with { AttrPlus = 1, AttrPlusRate = 50 } };
            var seen = new List<uint>();
            var profile = new ScenePlayerTargetSkillProfile(definition, new(1, 1, 100, 0, 100, 0, 0), cache!,
                [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400)], 35, 12, 6.5f, "ordered fixture")
            {
                EffectKeys = [true, false],
                Area = new(5, new Dictionary<uint, CandidatePlayerMeleeTarget> { [1] = TargetAttributes, [2] = TargetAttributes },
                    state => state.IsComplete, "qualified target-circle fixture"),
                OrderedEffects = new(runtime, (context, execution) =>
                {
                    seen.Add(context.Target.Actor.ActorId);
                    Require(runtime.Snapshot(source).Count == 0, "Staged source buff published during damage planning.");
                    if (failure == "damage" && seen.Count == 2) return null;
                    var elements = CandidateCombatEffectElementComposition.Compose(4, 0, EmptyElements,
                        execution.ElementState(source), execution.ElementState(new(context.Target.Actor.ActorId, context.Target.Incarnation)),
                        true, "qualified staged fixture elements");
                    Require(elements.SelfSpellElementRate == (seen.Count == 1 || failure == "probability" ? 0 : 3),
                        "Later damage read live effects or a target buff instead of staged source buff.");
                    Require(execution.ReadPlayerAttributes(source)!.TryRead(
                        BuffAttributeProjection.ElementId(CandidateEffectElementField.SelfSpellRate, 4),
                        new(SkillElement: 4), out var stagedRate, out _) && stagedRate == elements.SelfSpellElementRate,
                        "Detached compiled attribute frame lost the staged source contribution.");
                    return new(context.Profile.Attacker, TargetAttributes, elements with { SelfSpellElementRate = 0 })
                    {
                        BaseDamageModifiers = failure is "base" or "base-unknown"
                            ? seen.Count == 2 && failure == "base-unknown" ? null
                                : new(1, null, seen.Count == 1 ? 0 : 10, 0, "explicit evolving staged base fixture")
                            : null
                    };
                }, (context, _) =>
                {
                    if (failure == "stale" && seen.Count == 2) runtime.UpdateKnownExternal(source, SceneKnownEnchantState.KnownEmpty);
                    var roots = CandidatePlayerSpellEffectRoots.CreateRegistered(context.Plan.Profile.Definition, source,
                        new(context.Plan.TargetActorId, context.Plan.TargetIncarnation),
                        new(2, 3, "known per-spell and group-duration fixture"),
                        new Dictionary<uint, CandidateSpellRootEffectEligibility> { [120678] = new(true, true, "known fixture admission") });
                    if (seen.Count == 2 && failure == "roots") roots = [roots[0] with { EffectId = 120675 }];
                    if (seen.Count == 2 && failure == "wrong-probability") roots = [roots[0] with
                    { RootAdmission = roots[0].RootAdmission! with { ProbabilityPercent = 50 } }];
                    if (seen.Count == 2 && failure == "wrong-duration") roots = [roots[0] with { DurationTenths = 50 }];
                    if (seen.Count == 2 && failure == "wrong-level") roots = [roots[0] with { Level = 7 }];
                    return roots;
                }, "explicit ordered native-graph fixture"),
                BuffNotifications = new((result, at) =>
                {
                    Require(runtime.Snapshot(source).Count == 0, "Ordered effects published before native metadata preparation.");
                    if (failure == "buff-missing") return null;
                    if (failure == "buff-reentry") { _ = world.Snapshot(); return null; }
                    var bindings = CurrentOrdinaryEffectBuffBindings.Resolve(result,
                        transition => (transition.Change.After ?? transition.Change.Before).Caster.ActorId,
                        "explicit ordered source discriminator fixture");
                    return failure == "buff-owner" ? bindings.Select(binding => binding with
                        { Owner = new(binding.Owner.ActorId, Guid.NewGuid()) }).ToArray() : bindings;
                }, "explicit whole-batch native metadata fixture")
            };
            var resourceCalls = 0;
            var invalid = profile with { Effects = new(_ => null, "ambiguous adapter") };
            try
            {
                world.TryBeginPlayerTargetSkill(player, primary, TargetAttributes, invalid,
                    () => { resourceCalls++; return new(true); }, out _);
                throw new Exception("Ambiguous effects accepted.");
            }
            catch (ArgumentException) { }
            Require(resourceCalls == 0, "Ambiguous adapters consumed resources.");
            Require(world.TryBeginPlayerTargetSkill(player, primary, TargetAttributes, profile, () => new(true), out _) is null,
                "Ordered area cast did not reserve.");
            clock.Advance(TimeSpan.FromMilliseconds(200));
            var committed = world.DispatchPlayerTargetSkills();
            uint Hp(int index) => world.Snapshot().Actors.Single(a => a.ActorId == targets[index].Actor.ActorId).CurrentHp;
            Require(seen.SequenceEqual(new[] { targets[1].Actor.ActorId, targets[0].Actor.ActorId }), "Primary was not processed first.");
            if (failure == "probability")
            {
                Require(committed == 2 && Hp(0) == 950 && Hp(1) == 950 && runtime.Snapshot(source).Count == 0
                    && draws.SequenceEqual(new[] { 10000, 10000, 100, 10000, 10000, 100 })
                    && world.Snapshot().PlayerSkillEvents!.Single(e => e.Effects is not null).Effects!.Outcomes.All(o => !o.Accepted)
                    && world.ReadPlayerTargetSkillFaults().Count == 0,
                    "A probability refusal skipped damage, child RNG leaked or refusal became a graph fault.");
                clock.Advance(TimeSpan.FromMilliseconds(200));
                Require(world.DispatchPlayerTargetSkills() == 2 && Hp(0) == 900 && Hp(1) == 900, "Refused effects lost later damage slices.");
                continue;
            }
            if (failure.Length != 0 && failure != "base")
            {
                Require(committed == 0 && Hp(0) == 1000 && Hp(1) == 1000 && runtime.Snapshot(source).Count == 0
                    && targets.All(t => runtime.Snapshot(new(t.Actor.ActorId, t.Incarnation)).Count == 0)
                    && world.Snapshot().PlayerSkillEvents!.All(e => e.Kind != SceneOrdinaryCombatEventKind.CutCommitted)
                    && world.ReadPlayerTargetSkillFaults().Count == 1,
                    "A later ordered failure left a partial cut, effect or receipt.");
                Require(world.Snapshot().CombatBuffs!.Active.Count == 0,
                    "Rejected ordered metadata published a buff binding.");
                continue;
            }
            Require(committed == 2 && Hp(1) == (failure == "base" ? 925u : 950u) && Hp(0) == (failure == "base" ? 918u : 949u)
                && runtime.ElementState(source).Get(CandidateEffectElementField.SelfSpellRate, 4) == 3
                && draws.SequenceEqual(new[] { 10000, 10000, 100, 100, 100, 1, 10000, 10000, 100, 100, 100, 1 }),
                "Ordered damage/effect RNG or evolving source rate differs.");
            var receipt = world.Snapshot().PlayerSkillEvents!.Single(e => e.Effects is not null).Effects!;
            Require(receipt.Outcomes.Select(o => o.Application.Target.ActorId).SequenceEqual(seen), "Receipt reordered roots.");
            var cutEvents = world.Snapshot().PlayerSkillEvents!.Where(e => e.Kind == SceneOrdinaryCombatEventKind.CutCommitted).ToArray();
            Require(cutEvents[0].BuffNotifications.Count == receipt.Transitions.Count && cutEvents[1].BuffNotifications.Count == 0
                && world.Snapshot().CombatBuffs!.Active.Single(frame => frame.Owner == source).Binding.SourceKey == seen[1],
                "Ordered metadata did not publish once or preserve the final staged source migration.");
            Require(cutEvents[0].BuffNotifications.All(frame => frame.Binding.Presentation.Field58 == frame.Instance.Level
                && frame.Binding.Presentation.Field60 == ushort.MaxValue),
                "Ordinary metadata borrowed fixture words instead of the committed level and no-period sentinel.");
            Require(world.TryCommitCombatEffectState(runtime.PrepareRemoval(source, [120679])),
                "The scene could not publish a detached source buff removal between cuts.");
            Require(world.Snapshot().CombatBuffs!.Active.All(frame => frame.Owner != source),
                "A tracked ordered source buff remained after explicit removal.");
            var drawCount = draws.Count;
            clock.Advance(TimeSpan.FromMilliseconds(200));
            Require(world.DispatchPlayerTargetSkills() == 2 && Hp(1) == (failure == "base" ? 850u : 900u)
                && Hp(0) == (failure == "base" ? 835u : 897u)
                && seen.Count == 2 && draws.Count == drawCount && world.DispatchPlayerTargetSkills() == 0,
                "Later slices rerolled or lost the previously captured per-victim total.");
        }
    }

    private sealed class UnusedOrderedRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int bound) => throw new InvalidOperationException("Ordered damage must use the effect runtime RNG.");
    }
}
