using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static partial class SharedScenePlayerTargetSkillTests
{
    private static void VerifySceneOwnedEffectRuntimeSelection()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var effects = new CurrentSkillEffectCatalog(resources);
        var key = effects.GetRuntimeKey("explicit scene selection fixture");
        var f = new Fixture();
        var calls = 0;
        CandidateCombatEffectRuntime Create()
        {
            Interlocked.Increment(ref calls);
            return new(effects.Programs.Get, (_, _, _) => null, _ => 0);
        }
        var selected = new CandidateCombatEffectRuntime?[8];
        Parallel.For(0, selected.Length, i => Require(f.World.TrySelectCombatEffectRuntime(key, Create, out selected[i]),
            "Concurrent Session selection failed."));
        var runtime = selected[0]!;
        Require(calls == 1 && selected.All(value => ReferenceEquals(value, runtime)),
            "Sessions on the same scene selected separate effect runtimes.");
        Require(!f.World.TrySelectCombatEffectRuntime(key with { SourceSha256 = "unknown" }, Create, out _)
            && calls == 1, "An invalid source identity invoked the runtime factory.");
        Require(!f.World.TrySelectCombatEffectRuntime(key with { Policy = "different policy" }, () => runtime, out _),
            "One runtime was published under incompatible policy identities.");
        var other = new Fixture();
        Require(!other.World.TrySelectCombatEffectRuntime(key, () => runtime, out _),
            "An empty selected runtime crossed scene ownership.");
        var alreadyBound = Create();
        Require(other.World.TryCommitCombatEffectState(alreadyBound.PrepareOwnerRegistrations([]))
            && !other.World.TrySelectCombatEffectRuntime(key, () => alreadyBound, out _),
            "Selection silently adopted an existing unkeyed scene runtime's policy.");
        try
        {
            runtime.RegisterOwner(new(f.Player.ActorId, f.Player.Token), SceneKnownEnchantState.KnownEmpty);
            throw new Exception("A selected runtime allowed standalone mutation before its first cast.");
        }
        catch (InvalidOperationException) { }
        var caster = new CombatEffectEntity(f.Player.ActorId, f.Player.Token);
        var target = new CombatEffectEntity(f.Target.Actor.ActorId, f.Target.Incarnation);
        Require(f.World.TryEnsureCombatEffectOwners(runtime, [caster, target]), "First cast participants failed to join.");
        Require(f.World.TryCommitCombatEffectState(runtime.PrepareBatch([new(120675, caster, target, 1, 1, 10)], TimeSpan.Zero))
            && runtime.ElementState(target).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "Canonical effect contribution did not publish through the selected scene runtime.");
        var second = f.World.RegisterPlayer(2, 2, new(0, 0), 351, 351, offensiveCache: f.Profile.SourceCache);
        var secondCaster = new CombatEffectEntity(second.ActorId, second.Token);
        Require(f.World.TrySelectCombatEffectRuntime(key, () => throw new Exception("Repeated selection invoked its factory."), out var again)
            && ReferenceEquals(again, runtime) && f.World.TryEnsureCombatEffectOwners(again!, [secondCaster, target])
            && again!.Snapshot(target).Count == 1
            && again.ElementState(target).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 3,
            "A later caster lost the target's earlier effect state.");
        var replacement = f.World.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: f.Profile.SourceCache);
        var replacementCaster = new CombatEffectEntity(replacement.ActorId, replacement.Token);
        Require(f.World.TryEnsureCombatEffectOwners(runtime, [replacementCaster, target])
            && runtime.Snapshot(replacementCaster).Count == 0
            && !runtime.PrepareBatch([new(120675, caster, target, 1, 1, 10)], TimeSpan.Zero).Result.Accepted,
            "A reconnect inherited or could still use the old caster incarnation.");
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        f.World.Snapshot();
        Require(runtime.Snapshot(target).Count == 0
            && runtime.ElementState(target).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0
            && f.World.TryReadCombatEnchantState(target, out var state) && state!.Stacks.Count == 0
            && f.World.ReadCombatEffectFaults().Count == 0,
            "The selected runtime stopped expiry after its originating caster left.");
        var reentrantKey = key with { Policy = "reentrant factory fixture" };
        try
        {
            f.World.TrySelectCombatEffectRuntime(reentrantKey, () => { f.World.Snapshot(); return Create(); }, out _);
            throw new Exception("A runtime factory reentered its scene.");
        }
        catch (InvalidOperationException) { }
        Require(f.World.TrySelectCombatEffectRuntime(reentrantKey, Create, out _),
            "A rejected factory poisoned subsequent scene selection.");
        var empty = new SharedSceneInstance(new("empty-runtime-scene-fixture"), [], new Clock());
        var firstLease = empty.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: f.Profile.SourceCache);
        var firstOwner = new CombatEffectEntity(firstLease.ActorId, firstLease.Token);
        Require(empty.TrySelectCombatEffectRuntime(key, Create, out var emptyRuntime)
            && empty.TryEnsureCombatEffectOwners(emptyRuntime!, [firstOwner])
            && empty.TryCommitCombatEffectState(emptyRuntime!.PrepareBatch([new(120675, firstOwner, firstOwner, 1, 1, 100)], TimeSpan.Zero))
            && empty.UnregisterPlayer(firstLease), "Last-owner departure fixture failed.");
        empty.Snapshot();
        var nextLease = empty.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: f.Profile.SourceCache);
        var nextOwner = new CombatEffectEntity(nextLease.ActorId, nextLease.Token);
        Require(empty.TrySelectCombatEffectRuntime(key, () => throw new Exception("An empty scene replaced its selected runtime."), out var reused)
            && ReferenceEquals(reused, emptyRuntime) && empty.TryEnsureCombatEffectOwners(reused!, [nextOwner])
            && reused!.Snapshot(nextOwner).Count == 0
            && reused.ElementState(nextOwner).Get(CandidateEffectElementField.ReceivedSpellRate, 4) == 0,
            "Last-owner cleanup discarded selection or retained an old incarnation's live effect.");
        var draws = new SceneSelectionRandom();
        var ordered = new SharedSceneInstance(new("selected-rng-scene-fixture"), [], new Clock(), combatRandom: draws);
        var orderedLease = ordered.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: f.Profile.SourceCache);
        var orderedOwner = new CombatEffectEntity(orderedLease.ActorId, orderedLease.Token);
        Require(ordered.TrySelectCombatEffectRuntime(key, sceneRandom =>
            new(effects.Programs.Get, (_, _, _) => null, sceneRandom.Next), out var orderedRuntime)
            && ordered.TryEnsureCombatEffectOwners(orderedRuntime!, [orderedOwner]),
            "Scene RNG fixture failed to select/register.");
        var orderedProposal = orderedRuntime!.PrepareBatch(
                [new(120675, orderedOwner, orderedOwner, 1, 1, 10)
                { RootAdmission = new(new(true, true, "explicit RNG fixture admission"), 100, "explicit RNG fixture probability") }], TimeSpan.Zero);
        Require(ordered.TryCommitCombatEffectState(orderedProposal)
            // Root100, then the real120675 7011 vector still draws its sole
            // child before that child's3107 predicate suppresses execution.
            && draws.Bounds.SequenceEqual(new[] { 100, 1 }),
            $"Scene RNG root publication failed: {orderedProposal.Result.Reason}; draws={string.Join(',',draws.Bounds)}");
    }

    private sealed class SceneSelectionRandom : ICandidateOrdinaryMeleeRandom
    {
        public List<int> Bounds { get; } = new();
        public int Next(int exclusiveUpperBound) { Bounds.Add(exclusiveUpperBound); return 0; }
    }
}
