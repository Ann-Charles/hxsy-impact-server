using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;

internal static class SceneMemoryCommitFoundationTests
{
    internal static async Task Run()
    {
        var profile = LoadProfile();
        SingleUseAndFailureBoundaries(profile);
        await LeaseReplacement(profile);
        await UnrelatedPlayerAndIncomingHp(profile, lethal: false);
        await UnrelatedPlayerAndIncomingHp(profile, lethal: true);
        await UnrelatedGraphRevision(profile);
        await TargetAttributeRebase(profile);
        BuffEndDeath(profile);
    }

    private static void SingleUseAndFailureBoundaries(CharacterInitialProfile profile)
    {
        var f = new Fixture(profile);
        var accepts = 0;
        Action<Action>? retained = null;
        SceneMemoryCommitAuthority? authority = null;
        Require(f.World.TryCommitPlayerMemoryAssets(f.First, (_, commit) =>
        {
            retained = commit;
            authority = commit.Target as SceneMemoryCommitAuthority;
            Require(authority is not null && authority.Identity.Player == f.First
                && authority.Identity.Scene == f.World.Key && authority.Identity.ActorIncarnation != Guid.Empty,
                "The public item entry did not bind its actual typed player/scene authority.");
            Task.Run(() => Expect<InvalidOperationException>(() => commit(() => accepts++))).GetAwaiter().GetResult();
            commit(() => accepts++);
            Expect<InvalidOperationException>(() => commit(() => accepts++));
            return new Result(1);
        }, out var result) && result.Value == 1 && accepts == 1
            && authority!.State == SceneMemoryCommitState.Committed
            && f.World.TryReadPlayerMemoryCommit(f.First, out var receipt) && receipt == authority.Receipt,
            "Item assets did not accept exactly once and return their exact common receipt.");
        Expect<InvalidOperationException>(() => retained!(() => accepts++));
        Require(accepts == 1 && !SceneMemoryProfileCommit.IsActive, "Closed acceptance escaped its thread/lifetime scope.");

        var reject = new Fixture(profile);
        Expect<InvalidDataException>(() => reject.World.TryCommitPlayerMemoryAssets<Result>(reject.First,
            (_, _) => throw new InvalidDataException("qualified-input-rejected"), out _));
        Require(reject.World.TryCommitPlayerMemoryAssets(reject.First, (_, commit) =>
        {
            commit(() => { }); return new Result(2);
        }, out _), "An input rejection leaked its player reservation or faulted an untouched owner.");

        var fault = new Fixture(profile);
        Action<Action>? faulted = null;
        SceneMemoryCommitAuthority? failedAuthority = null;
        var accepted = 0;
        Expect<InvalidDataException>(() => fault.World.TryCommitPlayerMemoryAssets<Result>(fault.First, (_, commit) =>
        {
            faulted = commit; failedAuthority = (SceneMemoryCommitAuthority)commit.Target!;
            commit(() => { accepted++; throw new InvalidDataException("unexpected-after-owner-install"); });
            return new Result(3);
        }, out _));
        Require(accepted == 1 && failedAuthority!.State == SceneMemoryCommitState.FaultedAfterAcceptance
            && !fault.World.TryCommitPlayerMemoryAssets(fault.First, (_, _) => throw new InvalidOperationException("fault bypass"), out Result? _),
            "An accepted internal fault was converted into a reusable rejection.");
        Expect<InvalidOperationException>(() => faulted!(() => accepted++));
        Require(fault.World.TryCommitPlayerMemoryAssets(fault.Second, (_, commit) =>
        { commit(() => { }); return new Result(4); }, out _)
            && fault.World.MovePlayer(fault.Second, new(1, 0)) && accepted == 1,
            "A failed owner replayed consumption or isolated an unrelated player.");
    }

    private static async Task LeaseReplacement(CharacterInitialProfile profile)
    {
        var f = new Fixture(profile);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var accepts = 0;
        SceneMemoryCommitAuthority? old = null;
        var work = Task.Run(() => f.World.TryCommitPlayerMemoryAssets(f.First, (_, commit) =>
        {
            old = (SceneMemoryCommitAuthority)commit.Target!;
            entered.Set(); Wait(release);
            commit(() => accepts++); return new Result(1);
        }, out _));
        ScenePlayerLease replacement;
        try
        {
            await Entered(entered);
            replacement = await Task.Run(() =>
            {
                Require(f.World.DetachPlayer(f.First), "Pending player could not detach.");
                return f.Register(f.First.ActorId, 17);
            }).WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { release.Set(); }
        Require(!await work.WaitAsync(TimeSpan.FromSeconds(3)) && accepts == 0
            && old!.State == SceneMemoryCommitState.RejectedBeforeAcceptance
            && f.Actor(replacement).CurrentHp == 17 && !f.World.TryReadPlayerMemoryCommit(replacement, out _),
            "A prepared old lease modified assets or published into its replacement.");
        Require(f.World.TryCommitPlayerMemoryAssets(replacement, (_, commit) =>
        {
            var current = (SceneMemoryCommitAuthority)commit.Target!;
            Require(current.Identity.Player != old!.Identity.Player
                && current.Identity.ActorIncarnation != old.Identity.ActorIncarnation,
                "Replacement kept the old incarnation or lease token.");
            commit(() => accepts++); return new Result(2);
        }, out _) && accepts == 1, "An old-lease rejection leaked into the replacement's resource scope.");
    }

    private static async Task UnrelatedPlayerAndIncomingHp(CharacterInitialProfile profile, bool lethal)
    {
        var f = new Fixture(profile);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var accepts = 0;
        SceneHealthCommit<Result>? receipt = null;
        var work = Task.Run(() => f.World.TryCommitPlayerMemoryEquipment(f.First, (_, _, scope) =>
        {
            var proposed = profile with { CurrentHp = scope.ProjectCurrentHp(profile) };
            entered.Set(); Wait(release);
            scope.Commit(proposed, () => accepts++);
            return new ScenePersistedHealth<Result>(new(1), proposed.CurrentHp, proposed.MaxHp, proposed);
        }, out receipt, growth: true));
        var initial = f.Actor(f.First).CurrentHp;
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                Require(f.World.MovePlayer(f.Second, new(2, 0)), "A's profile calculation held the shared scene gate.");
                Require(f.World.TryCommitPlayerMemoryEquipment(f.Second, (_, _, scope) =>
                {
                    var next = profile with { CurrentHp = scope.ProjectCurrentHp(profile) };
                    scope.Commit(next, () => { });
                    return new ScenePersistedHealth<Result>(new(2), next.CurrentHp, next.MaxHp, next);
                }, out _), "A's profile reservation blocked unrelated B's profile commit.");
                f.DamageFirst(lethal ? initial : 10);
            }).WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { release.Set(); }
        var expected = lethal ? 0 : initial - 10;
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && accepts == 1
            && f.Actor(f.First).CurrentHp == expected && receipt!.AppliedProfile!.CurrentHp == expected
            && receipt.CommonCommit!.Identity.Player == f.First,
            "Unrelated B invalidated A, or the accepted profile overwrote the latest incoming damage/death.");
    }

    private static async Task UnrelatedGraphRevision(CharacterInitialProfile profile)
    {
        var f = new Fixture(profile);
        var programs = new[] { Program(700001), Program(700002) }.ToDictionary(p => p.Definition.EffectId);
        var runtime = f.Runtime(programs);
        var first = runtime.PrepareBatch([new(700001, f.FirstOwner, f.FirstOwner, 1, 1, 100)], TimeSpan.Zero);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var accepts = 0;
        var work = Task.Run(() => f.World.TryCommitMemoryCombatEffectState(f.First, first, Bindings(first), commit =>
        { entered.Set(); Wait(release); commit(() => accepts++); }));
        try
        {
            await Entered(entered);
            await Task.Run(() =>
            {
                var second = runtime.PrepareBatch([new(700002, f.SecondOwner, f.SecondOwner, 1, 1, 100)], TimeSpan.Zero);
                Require(f.World.TryCommitCombatEffectState(second, Bindings(second)), "A's effect reservation blocked an unrelated B graph.");
            }).WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && accepts == 1
            && runtime.Snapshot(f.FirstOwner).Single().Definition.EffectId == 700001
            && runtime.Snapshot(f.SecondOwner).Single().Definition.EffectId == 700002,
            "A's fixed graph was invalidated by B or overwrote B's newer graph during rebase.");
    }

    private static async Task TargetAttributeRebase(CharacterInitialProfile profile)
    {
        var f = new Fixture(profile);
        var originalHp = profile.MaxHp - 50;
        Require(f.World.TryChangePlayerHealth(f.Second, _ => originalHp, out _), "Target HP fixture failed.");
        var source = f.World.PlayerBuffAttributeSource(f.Second, BuffAttributeProducer.ItemRecovery, "temporary-limit")!;
        var factory = profile.AttributeBuildPlan!.CreateFactory(f.Second.ActorId);
        Require(f.World.ApplyPlayerBuffAttributeSnapshot(f.Second, BuffAttributeProducer.ItemRecovery, 1,
            [new(source, [factory.Create(source, 0, "basic.flat.hp", -40, PlayerAttributeBuildPlan.Add)])]),
            "Temporary target limit did not publish.");
        Require(f.Actor(f.Second).MaxHp < profile.MaxHp, "The target limit fixture did not change its actual core.");
        var healing = Program(700003) with
        { Once = [new CandidateEffectPeriodicHealthAction(1, 700003, 0, 0, 0, 1, null) { EffectKind = 1, FixedHealthAmount = 30 }] };
        var runtime = f.Runtime(new() { [700003] = healing });
        var proposal = runtime.PrepareBatch([new(700003, f.SecondOwner, f.SecondOwner, 1, 1, 100)], TimeSpan.Zero);
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var accepts = 0;
        var work = Task.Run(() => f.World.TryCommitMemoryCombatEffectState(f.First, proposal, Bindings(proposal), commit =>
        { entered.Set(); Wait(release); commit(() => accepts++); }));
        try
        {
            await Entered(entered);
            await Task.Run(() => Require(f.World.ApplyPlayerBuffAttributeSnapshot(f.Second,
                BuffAttributeProducer.ItemRecovery, 2, []), "Target's independent temporary limit could not expire.")).WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { release.Set(); }
        Require(await work.WaitAsync(TimeSpan.FromSeconds(3)) && accepts == 1
            && f.Actor(f.Second).CurrentHp == originalHp + 30 && f.Actor(f.Second).MaxHp == profile.MaxHp,
            "Fixed health rebase retained a stale caster/target frame, old maximum or redrew its fixed amount.");
    }

    private static void BuffEndDeath(CharacterInitialProfile profile)
    {
        var f = new Fixture(profile);
        var blockedReentry = 0;
        f.EffectQualification = () =>
        {
            Expect<InvalidOperationException>(() => f.World.MovePlayer(f.Second, new(3, 0)));
            blockedReentry++; return true;
        };
        var ending = Program(700004) with
        { End = [new CandidateEffectPeriodicHealthAction(1, 700004, 0, 0, 0, 1, null)
            { EffectKind = 2, FixedDamageAmount = checked((int)profile.MaxHp + 1) }] };
        var runtime = f.Runtime(new() { [700004] = ending });
        var grant = runtime.PrepareBatch([new(700004, f.FirstOwner, f.FirstOwner, 1, 1, 100)], TimeSpan.Zero);
        Require(f.World.TryCommitCombatEffectState(grant, Bindings(grant)), "End-damage Buff did not grant.");
        var accepts = 0;
        Require(f.World.TryCommitPlayerMemoryEquipment(f.First, (_, _, scope) =>
        {
            var proposed = profile with { CurrentHp = scope.ProjectCurrentHp(profile, [700004]) };
            scope.Commit(proposed, () => accepts++, [700004]);
            return new ScenePersistedHealth<Result>(new(1), proposed.CurrentHp, proposed.MaxHp, proposed);
        }, out var receipt, growth: true) && accepts == 1 && f.Actor(f.First).CurrentHp == 0
            && receipt!.AppliedProfile!.CurrentHp == 0 && runtime.Snapshot(f.FirstOwner).Count == 0
            && blockedReentry > 0 && f.Actor(f.Second).Position == new ScenePoint(0, 0),
            "Profile finalization restored HP from before its Buff End death or recycled an effect twice.");
    }

    private sealed record Result(int Value);
    private static CharacterInitialProfile LoadProfile()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var items = new ClientItemCatalog(new(resources.DatabasePath, resources.GameSha256, resources.PackageIndexSha256), resources);
        var attributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        return attributes.Rebuild(CharacterInitialProfile.Create(4),
            new InventorySnapshot([new(0, 30), new(1, 18, InventoryContainerKind.Equipment)], [])).Profile;
    }

    private static CandidateCombatEffectProgram Program(uint id)
    {
        var fields = Enumerable.Repeat("", 63).ToArray();
        fields[0] = id.ToString(System.Globalization.CultureInfo.InvariantCulture); fields[40] = "1";
        var definition = new CurrentCombatEffectDefinition(id, fields[0], 1, 1, 0, 0, 0, 0, 1,
            [], [], 0, 0, new('a', 64), new('b', 64), fields);
        return new(definition, [], [], [], []);
    }
    private static IReadOnlyList<CurrentEffectBuffBinding> Bindings(CandidateEffectBatchProposal proposal)
        => proposal.Result.Transitions.Select(t =>
        {
            var instance = t.Change.After ?? t.Change.Before;
            return new CurrentEffectBuffBinding(instance.InstanceId, t.Owner, new(instance.Stack, 0, 3, 77, 0),
                941, "Synthetic common-commit lifetime and atomicity fixture");
        }).ToArray();

    private sealed class Fixture
    {
        internal readonly CharacterInitialProfile Profile;
        internal readonly SharedSceneInstance World;
        internal readonly ScenePlayerLease First;
        internal readonly ScenePlayerLease Second;
        internal CombatEffectEntity FirstOwner => new(First.ActorId, First.Token);
        internal CombatEffectEntity SecondOwner => new(Second.ActorId, Second.Token);
        internal Func<bool>? EffectQualification { get; set; }
        private readonly uint incoming;
        internal Fixture(CharacterInitialProfile profile)
        {
            Profile = profile;
            var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
                SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
                new(false, true, false, false, false));
            World = new(new("common-memory-commit"),
                [new(1, 1, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 10000, AiProfile: ai)],
                timeProvider: new FrozenClock(), combatRandom: new FixedRandom());
            First = Register(1, Math.Min(100u, profile.MaxHp));
            Second = Register(2, Math.Min(100u, profile.MaxHp));
            incoming = World.Snapshot().Actors.Single(a => a.PlacementId == 1).ActorId;
        }
        internal ScenePlayerLease Register(uint actor, uint hp)
        {
            Require(PlayerCombatCacheSnapshot.TryCreate(Profile, out var defensive)
                && PlayerOffensiveCacheSnapshot.TryCreate(Profile, out _), "The canonical profile caches are not qualified.");
            PlayerOffensiveCacheSnapshot.TryCreate(Profile, out var offensive);
            return World.RegisterPlayer(actor, actor, new(0, 0), hp, Profile.MaxHp, Profile.Level, defensive,
                ScenePlayerCombatAuthority.BufferedRuntimeAttributes(_ => { }, () => { },
                    effectsQualified: () => EffectQualification?.Invoke() ?? true), offensive,
                attributeProfile: Profile);
        }
        internal SharedSceneActor Actor(ScenePlayerLease lease)
            => World.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId);
        internal CandidateCombatEffectRuntime Runtime(Dictionary<uint, CandidateCombatEffectProgram> programs)
        {
            var runtime = new CandidateCombatEffectRuntime(id => new(programs.GetValueOrDefault(id), "Synthetic graph lookup"),
                (_, _, _) => null, _ => 0);
            runtime.RegisterOwner(FirstOwner, SceneKnownEnchantState.KnownEmpty);
            runtime.RegisterOwner(SecondOwner, SceneKnownEnchantState.KnownEmpty);
            Require(World.TryEnsureCombatEffectOwners(runtime, [FirstOwner, SecondOwner]), "Shared graph owners did not bind to the actual scene.");
            return runtime;
        }
        internal void DamageFirst(uint damage)
        {
            Require(World.TryDamage(First, incoming, 1, 100).Accepted, "Incoming threat fixture failed.");
            Require(World.TryBeginOrdinaryAttack(incoming, First, [TimeSpan.Zero], out var plan) is null && plan is not null,
                "Incoming ordinary damage did not reserve.");
            Require(World.TryCommitOrdinaryAttackSlice(plan!, 0, damage,
                (_, _, maximum, hp) => new ScenePersistedHealth<int>(0, hp, maximum), out _) is null,
                "Incoming ordinary damage was blocked by a role calculation.");
        }
    }
    private sealed class FixedRandom : ICandidateOrdinaryMeleeRandom
    { public int Next(int upperBound) => 0; }
    private sealed class FrozenClock : TimeProvider
    {
        public override long GetTimestamp() => 0;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    }
    private static void Wait(ManualResetEventSlim release)
        => Require(release.Wait(TimeSpan.FromSeconds(10)), "Synthetic proposal release timed out.");
    private static Task Entered(ManualResetEventSlim entered)
        => Task.Run(() => Require(entered.Wait(TimeSpan.FromSeconds(5)), "The scene proposal did not enter its outside-gate phase."));
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected rejection: " + typeof(T).Name);
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
