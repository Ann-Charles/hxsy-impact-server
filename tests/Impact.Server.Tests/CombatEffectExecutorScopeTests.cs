using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class CombatEffectExecutorScopeTests
{
    internal static Task Run()
    {
        var f = new Fixture();
        var calls = new Dictionary<CombatEffectEntity, int>();
        PlayerBattleAttributeSnapshot? Preview(CombatEffectEntity owner, IReadOnlyList<CombatBuffAttributeState> states)
        {
            calls[owner] = calls.GetValueOrDefault(owner) + 1;
            return f.World.PreviewCombatAttributes(owner, states);
        }
        var execution = f.Runtime.BeginExecution(TimeSpan.Zero, Preview);
        Require(calls.Count == 0, "An unread execution previewed unrelated owners.");
        var initial = execution.ReadPlayerAttributes(f.A);
        Require(ReferenceEquals(initial, execution.ReadPlayerAttributes(f.A)) && calls[f.A] == 1,
            "One owner was recomputed within the same attribute phase.");
        Require(execution.ApplyBatch([f.Grant(f.A)]).Accepted && calls[f.A] == 1
            && execution.ReadPlayerAttributes(f.A)!.Channels[Fixture.Channel].Value == 3 && calls[f.A] == 2
            && !calls.ContainsKey(f.B) && !calls.ContainsKey(f.C),
            "ApplyBatch crossed an old attribute phase or eagerly previewed unrelated roles.");
        var otherFrame = f.World.ReadPlayerAttributes(f.Second);
        var granted = execution.Seal();
        Require(granted.ProposedAttributeSources.Keys.SequenceEqual([f.A])
            && f.World.TryCommitCombatEffectState(granted)
            && !f.World.TryCommitCombatEffectState(granted)
            && f.Runtime.Snapshot(f.A).Single().Stack == 1
            && ReferenceEquals(otherFrame, f.World.ReadPlayerAttributes(f.Second)),
            "One-owner publication copied unrelated producers, replayed its grant or changed B's frame.");

        var pending = f.Runtime.PrepareRemoval(f.A, [1]);
        var revision = f.Runtime.AttributeRevision;
        f.CatalogReads = 0;
        for (var index = 0; index < 100; index++)
            Require(f.World.TryEnsureCombatEffectOwners(f.Runtime, [f.A, f.B]), "Current owner qualification failed.");
        Require(f.CatalogReads == 0 && f.Runtime.AttributeRevision == revision && pending.CanCommit,
            "An empty registration rebuilt effect attribute sources or invalidated a prepared graph.");
        Require(pending.ProposedAttributeSources.Count == 1 && pending.ProposedAttributeSources[f.A].Count == 0
            && f.World.TryCommitCombatEffectState(pending)
            && !f.World.ReadPlayerAttributes(f.First)!.Channels.ContainsKey(Fixture.Channel),
            "The final effect deletion omitted its empty authoritative source snapshot.");

        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([f.Grant(f.A, 3)], TimeSpan.Zero)),
            "Shield phase fixture grant failed.");
        calls.Clear(); execution = f.Runtime.BeginExecution(TimeSpan.Zero, Preview);
        _ = execution.ReadPlayerAttributes(f.A);
        Require(execution.AbsorbDamage(f.A, 100) == 0 && calls[f.A] == 1
            && execution.ReadPlayerAttributes(f.A) is not null && calls[f.A] == 2
            && f.Runtime.ShieldSnapshot(f.A).Count == 1 && !calls.ContainsKey(f.B),
            "Absorb did not establish a fresh owner attribute phase or consumed live state before commit.");
        var absorbed = execution.Seal();
        Require(absorbed.ProposedAttributeSources.Count == 1 && absorbed.ProposedAttributeSources[f.A].Count == 0
            && f.World.TryCommitCombatEffectState(absorbed) && f.Runtime.ShieldSnapshot(f.A).Count == 0,
            "A real final shield deletion lost its producer removal.");

        var stale = f.Runtime.PrepareBatch([f.Grant(f.A)], TimeSpan.Zero);
        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([f.Grant(f.C)], TimeSpan.Zero))
            && !stale.CanCommit && !f.World.TryCommitCombatEffectState(stale)
            && f.Runtime.Snapshot(f.A).Count == 0,
            "Narrow publication weakened the original complete-runtime CAS boundary.");

        var rejected = f.Runtime.BeginExecution(TimeSpan.Zero, (_, _) => throw new InvalidDataException("preview failure"));
        Expect<InvalidDataException>(() => rejected.ReadPlayerAttributes(f.B));
        Require(!rejected.Seal().CanCommit, "A failed lazy preview left a committable partial execution.");
        VerifyAtomicFailure();
        VerifyExactRegistrationProof();
        VerifyInitialBinding();
        VerifyUnchangedEffectsWithCompletePlan();
        VerifyCopyOnWriteIsolation();
        VerifyCopyOnWriteClockAndRebase();
        VerifyCrossOwnerEndRollback();
        VerifyPublishedOwnerReadCaches();
        return Task.CompletedTask;
    }

    private static void VerifyPublishedOwnerReadCaches()
    {
        var f = new Fixture(cacheResetCondition: true);
        var initialKnown = f.Runtime.KnownState(f.A); var initialControls = f.Runtime.ControlState(f.A);
        for (var i = 0; i < 100; i++)
        {
            var noChange = f.Runtime.PrepareOwnerRegistrations([]);
            Require(ReferenceEquals(initialKnown, f.Runtime.KnownState(f.A))
                && ReferenceEquals(initialKnown, noChange.BaseKnownStates[f.A])
                && ReferenceEquals(initialKnown, noChange.ProposedKnownStates[f.A])
                && ReferenceEquals(initialControls, noChange.BaseControlStates[f.A])
                && ReferenceEquals(initialControls, noChange.ProposedControlStates[f.A]),
                "An untouched published owner rebuilt or changed its immutable known/control read.");
        }
        Expect<NotSupportedException>(() => ((IDictionary<uint, ushort>)initialKnown.Stacks).Add(99, 1));
        Expect<NotSupportedException>(() => ((IDictionary<uint, ushort>)initialKnown.TypeStacks).Add(99, 1));
        Expect<NotSupportedException>(() => ((IDictionary<CandidateEffectControl, short>)initialControls.Counts)
            .Add(CandidateEffectControl.NoMove, 1));

        var execution = f.Runtime.BeginExecution(TimeSpan.Zero);
        Require(ReferenceEquals(initialKnown, execution.KnownState(f.A))
            && execution.ApplyBatch([f.Grant(f.A, 6)]).Accepted
            && execution.KnownState(f.A).Stacks.Keys.Order().SequenceEqual(new uint[] { 1, 6 })
            && !ReferenceEquals(execution.KnownState(f.A), execution.KnownState(f.A))
            && f.Runtime.KnownState(f.A).Stacks.Count == 0,
            "A mutable Work reused published cache data or leaked a staged child before commit.");
        Require(f.World.TryCommitCombatEffectState(execution.Seal()), "Cached owner first publication failed.");
        var published = f.Runtime.KnownState(f.A);
        Require(ReferenceEquals(published, f.Runtime.KnownState(f.A)) && !ReferenceEquals(initialKnown, published),
            "A committed mutable owner was not sealed into its own published read cache.");

        // Reset detaches type6 before its Once child1 refresh. Child1 explicitly
        // requires type6 absent, including its refresh gate. A copied stale cache
        // would suppress that child and retain its old application timestamp.
        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([f.Grant(f.A, 6)], TimeSpan.FromMilliseconds(100)))
            && f.Runtime.Snapshot(f.A).Single(instance => instance.Definition.EffectId == 1).AppliedAt == TimeSpan.FromMilliseconds(100),
            "Reset qualification observed the cached parent instead of the native detached subset.");
        published = f.Runtime.KnownState(f.A);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var combine = typeof(CandidateCombatEffectRuntime).GetMethod("Combine", flags)!;
        var subset = (SceneKnownEnchantState)combine.Invoke(null, [OwnerIdentity(f.Runtime, f.A), SceneKnownEnchantState.KnownEmpty])!;
        Require(subset.Stacks.Count == 0 && !ReferenceEquals(subset, published)
            && ReferenceEquals(published, f.Runtime.KnownState(f.A)) && published.Stacks.Count == 2,
            "A noncanonical qualification subset reused or poisoned a published canonical read.");

        var failed = f.Runtime.PrepareBatch([f.Grant(f.B), f.Grant(f.C, 999)], TimeSpan.FromMilliseconds(100));
        Require(!failed.Result.Accepted && ReferenceEquals(published, f.Runtime.KnownState(f.A))
            && f.Runtime.KnownState(f.B).Stacks.Count == 0, "Failed detached work changed published cached state.");
        var oldControl = f.Runtime.ControlState(f.B);
        var controlled = f.Runtime.PrepareExternalStateUpdate(f.B, SceneKnownEnchantState.KnownEmpty,
            new(true, new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = 1 }, "published-cache external fixture"));
        Require(controlled.ProposedControlStates[f.B].Counts[CandidateEffectControl.NoMove] == 1
            && ReferenceEquals(oldControl, f.Runtime.ControlState(f.B)) && oldControl.Counts.Count == 0
            && f.World.TryCommitCombatEffectState(controlled)
            && !ReferenceEquals(oldControl, f.Runtime.ControlState(f.B))
            && ReferenceEquals(f.Runtime.ControlState(f.B), f.Runtime.ControlState(f.B)),
            "External control replacement reused old cached counters or changed the live baseline before commit.");
    }

    private static object OwnerIdentity(CandidateCombatEffectRuntime runtime, CombatEffectEntity owner)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        return ((System.Collections.IDictionary)typeof(CandidateCombatEffectRuntime).GetField("owners", flags)!
            .GetValue(runtime)!)[owner]!;
    }

    private static void VerifyCopyOnWriteIsolation()
    {
        var f = new Fixture(); var originalA = OwnerIdentity(f.Runtime, f.A); var originalC = OwnerIdentity(f.Runtime, f.C);
        var staged = f.Runtime.PrepareBatch([f.Grant(f.A), f.Grant(f.B)], TimeSpan.Zero);
        Require(staged.Result.Accepted && f.Runtime.Snapshot(f.A).Count == 0 && f.Runtime.Snapshot(f.B).Count == 0
            && ReferenceEquals(originalA, OwnerIdentity(f.Runtime, f.A)), "Detached writes escaped into the published owner graph.");
        var failed = f.Runtime.PrepareBatch([f.Grant(f.C), f.Grant(f.B, 999)], TimeSpan.Zero);
        Require(!failed.Result.Accepted && f.Runtime.Snapshot(f.C).Count == 0 && staged.CanCommit
            && ReferenceEquals(originalC, OwnerIdentity(f.Runtime, f.C))
            && f.World.TryCommitCombatEffectState(staged)
            && !ReferenceEquals(originalA, OwnerIdentity(f.Runtime, f.A))
            && ReferenceEquals(originalC, OwnerIdentity(f.Runtime, f.C)),
            "A rejected graph leaked into live/another prepared graph, or an unrelated owner was deep-copied.");

        var shield = new Fixture();
        Require(shield.World.TryCommitCombatEffectState(shield.Runtime.PrepareBatch([shield.Grant(shield.A, 3)], TimeSpan.Zero)),
            "COW descendant shield fixture failed.");
        var parent = shield.Runtime.PrepareBatch([shield.Grant(shield.B)], TimeSpan.Zero);
        var child = parent.PrepareShieldDamage!(shield.A, 100);
        Require(child.Damage == 0 && child.Proposal.ProposedKnownStates[shield.A].Stacks.Count == 0
            && parent.ProposedKnownStates[shield.A].Stacks.GetValueOrDefault(3u) == 1
            && parent.ProposedKnownStates[shield.B].Stacks.GetValueOrDefault(1u) == 1
            && child.Proposal.BaseKnownStates[shield.B].Stacks.Count == 0
            && ReferenceEquals(parent.BaseKnownStates[shield.B], child.Proposal.BaseKnownStates[shield.B])
            && ReferenceEquals(parent.BaseControlStates[shield.A], child.Proposal.BaseControlStates[shield.A])
            && shield.Runtime.ShieldSnapshot(shield.A).Single().RemainingHits == 1
            && shield.World.TryCommitCombatEffectState(parent)
            && shield.Runtime.ShieldSnapshot(shield.A).Single().RemainingHits == 1
            && !child.Proposal.CanCommit,
            "A shield descendant mutated its parent/live graph or weakened the whole-runtime CAS.");

        var controls = new Fixture();
        Require(controls.World.TryCommitCombatEffectState(controls.Runtime.PrepareBatch([controls.Grant(controls.A, 3)], TimeSpan.Zero)),
            "Shield control-baseline fixture failed.");
        var controlParent = controls.Runtime.PrepareExternalStateUpdate(controls.A, SceneKnownEnchantState.KnownEmpty,
            new(true, new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = 1 }, "prepared parent control change"));
        var controlChild = controlParent.PrepareShieldDamage!(controls.A, 100).Proposal;
        Require(controlChild.BaseControlStates[controls.A].Counts.Count == 0
            && controlChild.ProposedControlStates[controls.A].Counts[CandidateEffectControl.NoMove] == 1
            && ReferenceEquals(controlParent.BaseControlStates[controls.A], controlChild.BaseControlStates[controls.A])
            && controls.Runtime.ControlState(controls.A).Counts.Count == 0
            && controls.World.TryCommitCombatEffectState(controlChild)
            && controls.Runtime.ControlState(controls.A).Counts[CandidateEffectControl.NoMove] == 1
            && controls.Runtime.ShieldSnapshot(controls.A).Count == 0 && !controlParent.CanCommit,
            "A prepared child used its parent's changed controls as baseline or failed the atomic original-baseline commit.");
    }

    private static void VerifyCopyOnWriteClockAndRebase()
    {
        var f = new Fixture();
        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([f.Grant(f.A), f.Grant(f.B)], TimeSpan.Zero)),
            "COW clock fixture failed.");
        var beforeB = OwnerIdentity(f.Runtime, f.B); var beforeC = OwnerIdentity(f.Runtime, f.C);
        var clock = f.Runtime.PrepareClockAdvance(f.A, TimeSpan.FromMilliseconds(100));
        Require(clock.Result.Accepted && f.World.TryCommitCombatEffectState(clock)
            && ReferenceEquals(beforeB, OwnerIdentity(f.Runtime, f.B))
            && ReferenceEquals(beforeC, OwnerIdentity(f.Runtime, f.C)),
            "Advancing A's clock copied or changed unrelated owner clocks.");
        Expect<ArgumentOutOfRangeException>(() => f.Runtime.PrepareClockAdvance(f.A, TimeSpan.FromMilliseconds(50)));
        var removal = f.Runtime.PrepareRemoval(f.A, [1]);
        using var held = removal.ReserveStorage!.Invoke();
        Require(held is not null && held.Participants.SequenceEqual([f.A]), "COW save reservation lost its exact participants.");
        var laterB = f.Runtime.PrepareRemoval(f.B, [1]);
        Require(f.World.TryCommitCombatEffectState(laterB) && !removal.CanCommit, "An unrelated commit bypassed the original CAS.");
        var rebased = held!.Rebase(); var publishedB = OwnerIdentity(f.Runtime, f.B);
        Require(rebased is not null && rebased.BaseKnownStates[f.B].Stacks.Count == 0
            && f.World.TryCommitCombatEffectState(rebased)
            && f.Runtime.Snapshot(f.A).Count == 0 && f.Runtime.Snapshot(f.B).Count == 0
            && ReferenceEquals(publishedB, OwnerIdentity(f.Runtime, f.B))
            && !f.World.TryCommitCombatEffectState(rebased),
            "Rebase restored an old unrelated owner, lost the fixed removal or committed twice.");

        var external = new CandidateCombatEffectRuntime(_ => new(Fixture.Program(1), null), (_, _, _) => null, _ => 0);
        external.RegisterOwner(f.A, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        var originalKnown = external.KnownState(f.A);
        var original = OwnerIdentity(external, f.A);
        var pending = external.PrepareBatch([], TimeSpan.Zero);
        Require(external.UpdateKnownExternal(f.A, new(true, new Dictionary<uint, ushort> { [99] = 1 }))
            && !ReferenceEquals(original, OwnerIdentity(external, f.A)) && !pending.CanCommit
            && pending.BaseKnownStates[f.A].Stacks.Count == 0 && originalKnown.Stacks.Count == 0
            && !ReferenceEquals(originalKnown, external.KnownState(f.A)) && external.KnownState(f.A).Stacks[99] == 1,
            "An external enchant edit mutated a captured original owner or reused its published cache.");
        original = OwnerIdentity(external, f.A); pending = external.PrepareBatch([], TimeSpan.Zero);
        Require(external.UpdateExternalControls(f.A, new(true,
                new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = 1 }, "COW external control fixture"))
            && !ReferenceEquals(original, OwnerIdentity(external, f.A)) && !pending.CanCommit
            && pending.BaseControlStates[f.A].Counts.Count == 0, "An external control edit mutated a captured original owner.");
    }

    private static void VerifyCrossOwnerEndRollback()
    {
        var f = new Fixture();
        var application = new CandidateCombatEffectApplication(4, f.B, f.A, 1, 1, 100);
        Require(f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([application], TimeSpan.Zero)), "Cross-owner End fixture failed.");
        var rejected = f.Runtime.PrepareBatch([
            new CandidateCombatEffectApplication(5, f.B, f.A, 1, 1, 100), f.Grant(f.C, 999)], TimeSpan.Zero);
        Require(!rejected.Result.Accepted && f.Runtime.Snapshot(f.A).Single().Definition.EffectId == 4
            && f.Runtime.Snapshot(f.B).Count == 0, "A failed removal leaked its cross-owner End child.");
        var removed = f.Runtime.PrepareRemoval(f.A, [4]);
        Require(removed.ProposedAttributeSources.Count == 2 && removed.ProposedAttributeSources[f.A].Count == 0
            && removed.ProposedAttributeSources[f.B].Single().Instance.Definition.EffectId == 1
            && f.Runtime.Snapshot(f.B).Count == 0 && f.World.TryCommitCombatEffectState(removed)
            && f.Runtime.Snapshot(f.A).Count == 0 && f.Runtime.Snapshot(f.B).Single().Definition.EffectId == 1,
            "Cross-owner End did not atomically remove A and grant B through one detached graph.");
    }

    private static void VerifyAtomicFailure()
    {
        var f = new Fixture();
        var factory = new PlayerAttributeFactory(f.B.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions));
        factory.CompileCombatCore(totals => totals.Any(total => total.Definition.Id == Fixture.Channel)
            ? throw new InvalidDataException("second factory rejects staged contribution")
            : PlayerCombatAttributeCore.FromProfile(f.Profile));
        Require(f.World.BindPlayerAttributeFactory(f.Second, factory), "Rejecting factory fixture failed to bind.");
        var beforeA = f.World.ReadPlayerAttributes(f.First); var beforeB = f.World.ReadPlayerAttributes(f.Second);
        var batch = f.Runtime.PrepareBatch([f.Grant(f.A), f.Grant(f.B)], TimeSpan.Zero);
        Require(batch.ProposedAttributeSources.Count == 2 && !f.World.TryCommitCombatEffectState(batch)
            && f.Runtime.Snapshot(f.A).Count == 0 && f.Runtime.Snapshot(f.B).Count == 0
            && ReferenceEquals(beforeA, f.World.ReadPlayerAttributes(f.First))
            && ReferenceEquals(beforeB, f.World.ReadPlayerAttributes(f.Second))
            && f.World.TryCommitCombatEffectState(f.Runtime.PrepareBatch([f.Grant(f.C)], TimeSpan.Zero)),
            "A later owner rejection published an earlier owner or blocked unrelated C.");
    }

    private static void VerifyExactRegistrationProof()
    {
        // Deliberately publish only the runtime half through its real internal
        // commit, omitting the scene cache. A no-op cannot certify this mismatch.
        var known = new Fixture();
        Require(known.Runtime.ContainsOwner(known.A)
            && !known.Runtime.ContainsOwner(known.A with { Incarnation = Guid.NewGuid() })
            && known.Runtime.PrepareBatch([known.Grant(known.A)], TimeSpan.Zero).TryCommitForScene(known.World, () => { })
            && !known.World.TryEnsureCombatEffectOwners(known.Runtime, [known.A]),
            "Empty registration accepted a mismatched actual enchant baseline.");
        var control = new Fixture();
        var controls = new CandidateEffectControlSnapshot(true,
            new Dictionary<CandidateEffectControl, short> { [CandidateEffectControl.NoMove] = 1 }, "synthetic exact mismatch");
        Require(control.Runtime.PrepareExternalStateUpdate(control.A, SceneKnownEnchantState.KnownEmpty, controls)
                .TryCommitForScene(control.World, () => { })
            && !control.World.TryEnsureCombatEffectOwners(control.Runtime, [control.A])
            && control.World.TryEnsureCombatEffectOwners(control.Runtime, [control.B])
            && !control.World.TryEnsureCombatEffectOwners(control.Runtime, [control.A with { Incarnation = Guid.NewGuid() }]),
            "Empty registration skipped control equality, used a stale incarnation or scanned an unrelated owner.");
    }

    private static void VerifyInitialBinding()
    {
        var clock = new Clock(); var world = new SharedSceneInstance(new("initial-effect-bind"), [], clock);
        var profile = CharacterInitialProfile.Create(4); var core = PlayerCombatAttributeCore.FromProfile(profile);
        var player = world.RegisterPlayer(1, 1, new(0, 0), profile.CurrentHp, profile.MaxHp, profile.Level,
            core.Defensive, offensiveCache: core.Offensive);
        var other = world.RegisterPlayer(2, 2, new(0, 0), profile.CurrentHp, profile.MaxHp, profile.Level,
            core.Defensive, offensiveCache: core.Offensive);
        var owner = new CombatEffectEntity(player.ActorId, player.Token);
        var program = Fixture.Program(1) with { Start = [new(1, 4, CandidateEffectElementField.SelfSpellRate, 3, true)] };
        var runtime = new CandidateCombatEffectRuntime(_ => new(program, null), (_, _, _) => null, _ => 0);
        runtime.RegisterOwner(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(new(other.ActorId, other.Token), SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        var initial = runtime.PrepareBatch([new(1, owner, owner, 1, 1, 100)], TimeSpan.Zero);
        Require(initial.ProposedAttributeSources.Count == 2 && world.TryCommitCombatEffectState(initial)
            && world.ReadPlayerAttributes(player)!.Channels[Fixture.Channel].Value == 3,
            "First scene binding omitted an existing standalone owner from its producer publication.");
    }

    private static void VerifyUnchangedEffectsWithCompletePlan()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var catalog = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var profile = catalog.Rebuild(CharacterInitialProfile.Create(4),
            new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], [])).Profile;
        var world = new SharedSceneInstance(new("complete-plan-empty-effect-delta"), [], new Clock()); world.UseScheduledSnapshots();
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var lease = world.RegisterPlayer(1, 1, new(0, 0), profile.CurrentHp, profile.MaxHp, profile.Level,
            core.Defensive, offensiveCache: core.Offensive, attributeProfile: profile);
        var owner = new CombatEffectEntity(lease.ActorId, lease.Token);
        var runtime = new CandidateCombatEffectRuntime(_ => new(Fixture.Program(1), null), (_, _, _) => null, _ => 0);
        Require(world.TryCommitCombatEffectState(runtime.PrepareOwnerRegistrations([
            new(owner, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty)])), "Complete plan runtime bind failed.");
        var proposal = runtime.PrepareOwnerRegistrations([]);
        Require(proposal.ProposedAttributeSources.Count == 0, "An unchanged bound graph reported changed producers.");
        // Exercise the existing private shared commit kernel's explicit full-
        // plan input, without adding a test-only public production capability.
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var commit = typeof(SharedSceneInstance).GetMethod("TryCommitCombatEffects", flags)!;
        var gate = typeof(SharedSceneInstance).GetField("gate", flags)!.GetValue(world)!;
        var accepted = 0;
        var inputs = commit.GetParameters().Select(parameter => parameter.Name switch
        {
            "proposal" => (object)proposal,
            "beforeEffects" => (Action)(() => accepted++),
            "mayCommitHealth" => false,
            "compiledPlanOwner" => owner,
            "compiledPlan" => profile.AttributeBuildPlan!,
            _ => parameter.DefaultValue
        }).ToArray();
        lock (gate)
        {
            Require((bool)commit.Invoke(world, inputs)! && accepted == 1 && !(bool)commit.Invoke(world, inputs)!
                && runtime.Snapshot(owner).Count == 0 && world.ReadPlayerAttributes(lease)!.Core?.PanelProfile is not null,
                "A full profile plan with an empty effect delta omitted its owner, lost atomic acceptance or replayed.");
        }
    }

    private sealed class Fixture
    {
        internal static readonly string Channel = BuffAttributeProjection.ElementId(CandidateEffectElementField.SelfSpellRate, 4);
        internal readonly CharacterInitialProfile Profile = CharacterInitialProfile.Create(4);
        internal readonly SharedSceneInstance World;
        internal readonly CandidateCombatEffectRuntime Runtime;
        internal readonly ScenePlayerLease First, Second;
        internal readonly CombatEffectEntity A, B, C;
        internal int CatalogReads;
        internal Fixture(bool cacheResetCondition = false)
        {
            World = new(new("effect-executor-scope"), [], new Clock()); World.UseScheduledSnapshots();
            var core = PlayerCombatAttributeCore.FromProfile(Profile);
            ScenePlayerLease Register(uint id) => World.RegisterPlayer(id, id, new(0, 0), Profile.CurrentHp, Profile.MaxHp,
                Profile.Level, core.Defensive, offensiveCache: core.Offensive);
            First = Register(1); Second = Register(2); var third = Register(3);
            A = new(First.ActorId, First.Token); B = new(Second.ActorId, Second.Token); C = new(third.ActorId, third.Token);
            var programs = new Dictionary<uint, CandidateCombatEffectProgram>
            {
                [1] = Program(1) with { Start = [new(1, 4, CandidateEffectElementField.SelfSpellRate, 3, true)],
                    Conditions = cacheResetCondition ? [new(6, 1, short.MaxValue, false, false) { ByType = true }] : [] },
                [3] = Program(3) with { Shields = [new(1, 1, 100, 0, 0, 0, 0)] },
                [4] = Program(4) with { End = [new CandidateEffectChildCommand(1, [1], 100, 100, false, false, false) { AtCaster = true }] },
                [5] = Program(5) with { Once = [new CandidateEffectRemoveCommand(1, [4])] },
                [6] = Program(6) with { Definition = Program(6).Definition with { ConflictGroup = 6 },
                    Once = [new CandidateEffectChildCommand(1, [1], 100, 100, false, false, false) { AtCaster = true }] }
            };
            Runtime = new(id => { CatalogReads++; return programs.TryGetValue(id, out var program)
                ? new(program, null) : new(null, "missing synthetic program"); }, (_, _, _) => null, _ => 0);
            Require(World.TryCommitCombatEffectState(Runtime.PrepareOwnerRegistrations(new[] { A, B, C }
                .Select(owner => new CandidateEffectOwnerRegistration(owner, SceneKnownEnchantState.KnownEmpty,
                    CandidateEffectControlSnapshot.KnownEmpty)))), "Actual scope fixture binding failed.");
        }
        internal CandidateCombatEffectApplication Grant(CombatEffectEntity owner, uint effect = 1) => new(effect, owner, owner, 1, 1, 100);
        internal static CandidateCombatEffectProgram Program(uint id)
            => new(new(id, id.ToString(), 0, 1, 0, 0, 0, 0, 1, [], [], 0, 0,
                new('a', 64), new('b', 64), Enumerable.Repeat("", 63).ToArray()), [], [], [], []);
    }
    private sealed class Clock : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private static void Expect<T>(Action run) where T : Exception
    { try { run(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
}
