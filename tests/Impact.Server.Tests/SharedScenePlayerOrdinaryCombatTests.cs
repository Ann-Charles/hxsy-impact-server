using Impact.Server.Domain;
using Impact.Server.Persistence.ClientData;

internal static class SharedScenePlayerOrdinaryCombatTests
{
    public static Task Run()
    {
        VerifyCutsAndCancellation();
        VerifyQualificationBeforeCommit();
        VerifyExplicitNoWeaponCapability();
        VerifyCurrencyDoesNotInvalidateCombatCache();
        VerifyCommittedOffensiveRecalculation();
        VerifyTerminalCutIdentity();
        VerifyControlBeforeResources();
        VerifyAttributeGapBeforeResources();
        return Task.CompletedTask;
    }
    private static void VerifyAttributeGapBeforeResources()
    {
        var f = new Fixture();
        var definition = new PlayerAttributeDefinition("fixture.unmapped", null, AttributeStage.OutgoingDamage,
            AttributeUnit.PercentagePoints, new(), true, "Qualified fixture producer with no formula owner");
        var factory = new PlayerAttributeFactory(f.Player.ActorId,
            PlayerAttributeMacroFactory.QualifiedDefinitions.Concat(BuffAttributeProjection.Definitions).Append(definition));
        Require(f.World.TryCommitPlayerHealth(f.Player, a => new ScenePersistedHealth<bool>(true,
            a.CurrentHp, a.MaxHp, CharacterInitialProfile.Create(4) with { CurrentHp = a.CurrentHp }), out _), "Attribute-gap core fixture failed.");
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(CharacterInitialProfile.Create(4)));
        Require(f.World.BindPlayerAttributeFactory(f.Player, factory), "Attribute-gap fixture failed to bind.");
        var source = new AttributeSource(AttributeSourceKind.Passive, "fixture/unmapped");
        factory.ReplaceSource(source, [factory.Create(source, 0, definition.Id, 3,
            new(AttributeMerge.Add, "fixture additive producer"))]);
        var calls = 0;
        Require(f.World.TryBeginPlayerOrdinaryAttack(f.Player, f.Target, TargetAttributes, f.Profile,
            () => { calls++; return new(true); }, out _) == ScenePlayerOrdinaryAttackError.AttributeUnavailable
            && calls == 0 && f.Hp == 1000, "An attribute gap escaped or consumed resources before rejection.");
    }

    private static void VerifyControlBeforeResources()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var programs = new ClientCombatEffectProgramCatalog(new(resources), new(resources));
        var fixture = new Fixture();
        var player = new CombatEffectEntity(fixture.Player.ActorId, fixture.Player.Token);
        var target = new CombatEffectEntity(fixture.Target.Actor.ActorId, fixture.Target.Incarnation);
        var runtime = new CandidateCombatEffectRuntime(programs.Get, (_, _, _) => null, _ => 0, (_, _, _) => null,
            (_, _, _, _) => new(true, true, "qualified alive ordinary control fixture"));
        runtime.RegisterOwner(player, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        runtime.RegisterOwner(target, SceneKnownEnchantState.KnownEmpty, CandidateEffectControlSnapshot.KnownEmpty);
        Require(fixture.World.TryCommitCombatEffectState(runtime.PrepareBatch([new(43713, target, player, 1, 1, 1)], TimeSpan.Zero)),
            "Ordinary attack control grant failed.");
        var calls = 0;
        ScenePlayerOrdinaryAttackError? Begin() => fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, () => { calls++; return new(true); }, out _);
        Require(Begin() == ScenePlayerOrdinaryAttackError.SourceControlled && calls == 0, "NoAttack consumed resources or began a plan.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        fixture.World.Snapshot();
        Require(runtime.Snapshot(player).Count == 0 && Begin() == ScenePlayerOrdinaryAttackError.Cooldown && calls == 0,
            "NoAttack bypassed the independent native request interval reservation.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Require(Begin() is null && calls == 1, "Control removal did not restore ordinary attacks.");
    }

    private static void VerifyCutsAndCancellation()
    {
        var fixture = new Fixture();
        var calls = 0;
        ScenePlayerMeleeResourceCommit Commit() { calls++; return new(true); }
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, Commit, out var plan) is null && plan is not null && calls == 1,
            "Qualified player attack did not reserve exactly once.");
        Require(fixture.World.ReadPlayerOrdinaryCombatEvents(0) is [
            {
                Kind: SceneOrdinaryCombatEventKind.Started,
                ActionId: 1020, PresentationAmount: 190
            }], "Ordinary player start did not retain the selected action/result.");
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 0, "A player cut ran before its deadline.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(.4));
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 1 && fixture.Hp == 905,
            "The first player cut failed or late dispatch collapsed equal-time cuts.");
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 1 && fixture.Hp == 810,
            "The second equal-time player cut was lost or duplicated.");
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 0 && fixture.Hp == 810,
            "Completed player cuts ran twice.");
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, Commit, out _) == ScenePlayerOrdinaryAttackError.Cooldown && calls == 1,
            "Finished hit keys bypassed the independent request cooldown.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(1.3));
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, Commit, out _) is null, "The player cooldown did not expire.");
        Require(fixture.World.CancelPlayerOrdinaryAttack(fixture.Player), "The ordinary plan could not be cancelled.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 0 && fixture.Hp == 810,
            "A cancelled player plan still committed delayed HP.");
    }

    private static void VerifyQualificationBeforeCommit()
    {
        var fixture = new Fixture();
        var calls = 0;
        ScenePlayerMeleeResourceCommit Commit() { calls++; return new(true); }
        try
        {
            fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
                TargetAttributes with { FinalDodge = -1 }, fixture.Profile, Commit, out _);
            throw new Exception("Invalid target Dodge was accepted.");
        }
        catch (ArgumentException) { }
        Require(calls == 0, "Invalid calculator inputs reached the resource commit.");
        fixture.World.MovePlayer(fixture.Player, new(100, 0));
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, Commit, out _) == ScenePlayerOrdinaryAttackError.OutOfRange && calls == 0,
            "Out-of-range attack committed resources.");
        fixture.World.MovePlayer(fixture.Player, new(0, 0));
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, Commit, out _) == ScenePlayerOrdinaryAttackError.Cooldown,
            "The V15 cooldown-before-range reservation was omitted.");
        var second = new Fixture();
        Require(second.World.TryBeginPlayerOrdinaryAttack(second.Player, second.Target,
            TargetAttributes, second.Profile, () => new(false), out _) == ScenePlayerOrdinaryAttackError.ResourceRejected
            && second.World.ReadPlayerOrdinaryCombatEvents(0).Count == 0,
            "A rejected explicit resource capability emitted a successful attack start.");
        var oldLease = second.Player;
        var replacement = second.World.RegisterPlayer(1, 1, new(0, 0), 351, 351,
            offensiveCache: second.Profile.SourceCache);
        Require(replacement != oldLease && second.World.TryBeginPlayerOrdinaryAttack(oldLease,
            second.Target, TargetAttributes, second.Profile, Commit, out _) == ScenePlayerOrdinaryAttackError.SourceLeaseInvalid,
            "A replacement login inherited the old source lease.");
    }

    private static void VerifyExplicitNoWeaponCapability()
    {
        var equipment = new InventoryContainer(100, 18, InventoryContainerKind.Equipment, 0);
        Require(ClientPlayerOrdinaryCombatCatalog.CommitNoMainWeaponResources(new([equipment], [])).Accepted,
            "A known empty current main-weapon slot failed its explicit durability no-op.");
        Require(!ClientPlayerOrdinaryCombatCatalog.CommitNoMainWeaponResources(new([], [])).Accepted,
            "Missing inventory structure silently became an accepted no-op.");
        Require(!ClientPlayerOrdinaryCombatCatalog.CommitNoMainWeaponResources(new([equipment],
            [new(1, 1, 100, 5, 10001, 1)])).Accepted,
            "An equipped main weapon bypassed its unavailable durability adapter.");
    }

    private static void VerifyCurrencyDoesNotInvalidateCombatCache()
    {
        var original = CharacterInitialProfile.Create(4);
        var funded = original with
        {
            ExtendedProperties = new Dictionary<ushort, ulong>
            { [1] = 500000, [2] = 1234, [27] = 99 }
        };
        Require(ClientPlayerOrdinaryCombatCatalog.TryGetStarterAttacker(original, out var before,
            out var attackerBefore, out _) && ClientPlayerOrdinaryCombatCatalog.TryGetStarterAttacker(funded,
            out var after, out var attackerAfter, out _) && before == after && attackerBefore == attackerAfter,
            "A currency balance invalidated or changed the otherwise identical offensive cache.");
    }

    private static void VerifyTerminalCutIdentity()
    {
        var fixture = new Fixture(100);
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, () => new(true), out _) is null, "The lethal cut fixture failed.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(.4));
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 1 && fixture.World.DispatchPlayerOrdinaryCombat() == 1,
            "The lethal second player cut was lost.");
        var snapshot = fixture.World.Snapshot();
        var terminal = snapshot.PlayerOrdinaryEvents!.Last();
        Require(terminal.HealthChange is { AfterHp: 0, ActualDamage: 5, Death: not null }
            && terminal.PresentationAmount == 95 && snapshot.LastPlayerOrdinarySequence == terminal.Sequence,
            "The terminal cut lost actual HP/death or mixed its journal with another snapshot.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(.6));
        var retired = fixture.World.Snapshot();
        Require(!retired.Actors.Any(actor => actor.ActorId == terminal.TargetActorId)
            && retired.RetiredBiology!.Any(actor => actor.ActorId == terminal.TargetActorId)
            && fixture.World.OwnsPlayerOrdinaryCombatTarget(terminal)
            && !fixture.World.OwnsPlayerOrdinaryCombatTarget(terminal with { TargetIncarnation = Guid.NewGuid() }),
            "Retirement lost the final result identity or accepted a different incarnation.");
    }

    private static void VerifyCommittedOffensiveRecalculation()
    {
        var fixture = new Fixture();
        var committed = CharacterInitialProfile.Create(4) with
        { CurrentHp = 351, DerivedField72 = 100, DerivedField76 = 100, DerivedField60 = 26 };
        Require(ClientPlayerOrdinaryCombatCatalog.TryGetStarterAttacker(committed,
            out var cache, out var attacker, out _), "Synthetic post-durability cache failed.");
        Require(fixture.World.TryBeginPlayerOrdinaryAttack(fixture.Player, fixture.Target,
            TargetAttributes, fixture.Profile, () => new(true, committed, "synthetic-durability",
                attacker, cache), out var plan) is null && plan is not null,
            "An explicit committed durability recalculation rejected its attack.");
        Require(plan!.Result.ResolvedDamage == 100 && plan.Deadlines[0] == TimeSpan.FromSeconds(.4),
            "The attack used the old weapon damage or replaced its pre-resource action deadline.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(.4));
        Require(fixture.World.DispatchPlayerOrdinaryCombat() == 1 && fixture.World.DispatchPlayerOrdinaryCombat() == 1
            && fixture.Hp == 900,
            "Post-resource cache revision cancelled the new attack or committed the old damage.");
    }

    private static CandidatePlayerMeleeTarget TargetAttributes { get; } = new(1, 1, 0, 0);

    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Player { get; }
        public SceneBiologyCombatTarget Target { get; }
        public ScenePlayerOrdinaryAttackProfile Profile { get; }
        public uint Hp => World.Snapshot().Actors.Single(actor => actor.ActorId == Target.Actor.ActorId).CurrentHp;

        public Fixture(uint targetHp = 1000)
        {
            var initial = CharacterInitialProfile.Create(4);
            Require(PlayerOffensiveCacheSnapshot.TryCreate(initial, out var cache), "Synthetic observed cache failed.");
            World = new(new("synthetic-player-combat"),
                [new(1, 1, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: targetHp, InitialLevel: 1,
                    DeathCleanupProfile: new(false))],
                Clock, combatRandom: new HitRandom());
            Player = World.RegisterPlayer(1, 1, new(0, 0), 351, 351, offensiveCache: cache);
            var id = World.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
            Require(World.TryGetBiologyCombatTarget(Player, id, out var target), "Synthetic target capability failed.");
            Target = target!;
            var keys = new[] { (.4f, "hit_l"), (.4f, "hit_r"), (1f, "end") };
            var timeline = new MotionTimelineDefinition("synthetic", 1020, 3, "synthetic", "synthetic", 1,
                [], keys.Select((key, index) => new MotionTextKeyDefinition(key.Item1, key.Item2,
                    $"synthetic-{index}", index + 1, [])).ToArray(), "synthetic", "synthetic", 1, "synthetic", "synthetic");
            var slices = CandidateOrdinaryAttackTiming.CreateSlices(new(0, 0, 0, 20, 20), timeline,
                TimeSpan.Zero, CandidateMotionTimeQuantization.TruncateCurrentSecondsToV15Tenths);
            Profile = new(new(1, 190, 4, 100, 0, 0, 0), slices, 20, 5, "synthetic-qualified", cache!);
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(TimeSpan value) => timestamp += value.Ticks;
    }

    private sealed class HitRandom : ICandidateOrdinaryMeleeRandom
    {
        private int draws;
        public int Next(int upperBound) => ++draws % 2 == 1 ? 0 : upperBound - 1;
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
}
