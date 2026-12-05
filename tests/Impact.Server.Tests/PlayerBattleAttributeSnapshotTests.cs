using Impact.Server.Domain;

internal static class PlayerBattleAttributeSnapshotTests
{
    public static Task Run()
    {
        VerifyCompiledTimelineAndRollback();
        VerifyScenePublication();
        return Task.CompletedTask;
    }

    private static void VerifyCompiledTimelineAndRollback()
    {
        var pending = new PlayerAttributeDefinition("pending.fire", "Pending fire", AttributeStage.OutgoingDamage,
            AttributeUnit.Unknown, new(SkillElement: 2), false, "Current selector; consumer pending");
        var conditional = pending with { Id = "qualified.fire", Unit = AttributeUnit.PercentagePoints, ConsumerQualified = true };
        var factory = new PlayerAttributeFactory(17, PlayerAttributeMacroFactory.QualifiedDefinitions.Concat([pending, conditional]));
        var now = DateTimeOffset.UnixEpoch;
        var baseline = CharacterInitialProfile.Create(4);
        int compileCalls = 0;
        factory.CompileCombatCore(totals =>
        {
            compileCalls++;
            var flat = totals.SingleOrDefault(t => t.Definition.Id == "basic.flat.attack")?.Value ?? 0;
            return PlayerCombatAttributeCore.FromProfile(baseline with
            { DerivedField72 = checked((uint)(baseline.DerivedField72 + flat)) });
        });
        var source = new AttributeSource(AttributeSourceKind.Buff, "timed-instance");
        var rule = new AttributeRule(AttributeMerge.Add, "Explicit test addition");
        factory.ReplaceSource(source, [factory.Create(source, 0, "basic.flat.attack", 5, rule, now.AddSeconds(1)),
            factory.Create(source, 1, "qualified.fire", 10, rule, now.AddSeconds(2))]);
        int calls = compileCalls;
        var first = factory.ReadSnapshot(now);
        var second = factory.ReadSnapshot(now.AddSeconds(1));
        var third = factory.ReadSnapshot(now.AddSeconds(2));
        Require(first.Core!.MainWeaponAttack == baseline.DerivedField72 + 5 && second.Core!.MainWeaponAttack == baseline.DerivedField72
            && first.Revision < second.Revision && second.Revision < third.Revision,
            "Expiration did not publish distinct precompiled final cores.");
        Require(first.IsValidAt(now) && !first.IsValidAt(now.AddSeconds(1))
            && second.TryRead("qualified.fire", new(SkillElement: 2), out var fire, out _) && fire == 10
            && third.TryRead("qualified.fire", new(SkillElement: 2), out fire, out _) && fire == 0,
            "Deadline boundary or known zero was wrong.");
        Parallel.For(0, 1000, _ => Require(ReferenceEquals(first, factory.ReadSnapshot(now)), "Read rebuilt a snapshot."));
        Require(compileCalls == calls, "Combat reads invoked the producer/calculator.");
        Require(second.TryRead("qualified.fire", new(SkillElement: 1), out fire, out _) && fire == 0
            && second.Select(AttributeStage.OutgoingDamage, new(SkillElement: 1)).Count == 0,
            "A conditional channel escaped its selector.");
        Require(!second.TryRead("qualified.fire", new(), out _, out var missingFact)
            && missingFact?.Code == "attribute-context-unqualified" && first.Generation == third.Generation,
            "Unknown conditions became known zero or generation changed across expiry frames.");
        Require(!third.TryRead("pending.fire", new(), out _, out var gap) && gap?.Code == "attribute-consumer-unqualified"
            && !third.TryRead("does-not-exist", new(), out _, out gap) && gap?.Code == "unknown-attribute",
            "Pending/unknown channels became known zero.");
        Expect(() => factory.ReplaceSource(source, [factory.Create(source, 0, "basic.flat.attack", -100000, rule)]));
        Require(ReferenceEquals(first, factory.ReadSnapshot(now)), "A failed core calculation changed the published exit.");
        factory.ReplaceSource(source, [factory.Create(source, 0, "pending.fire", 3, rule, now.AddSeconds(1))],
            [new("unmapped-macro", null, "Raw macro preserved", source, 999, 2, ["opaque"], now.AddSeconds(1))]);
        var blocked = factory.ReadSnapshot(now);
        Require(!blocked.CanCalculateCombat && blocked.Diagnostics.Any(d => d.Source == source && d.EffectId == 999
            && d.RawParameters!.Single() == "opaque") && blocked.PendingDefinitions.Any(d => d.Id == "pending.fire"),
            "Active gaps were dropped or granted combat qualification.");
        Require(factory.ReadSnapshot(now.AddSeconds(1)).CanCalculateCombat, "Expired gaps blocked a clean future state.");
        Require(first.Core!.MainWeaponAttack == baseline.DerivedField72 + 5 && first.Totals.Count == 2,
            "An old published snapshot changed after replacement.");
        Require(factory.Expire(now.AddSeconds(1)) == 1 && factory.ReadSnapshot(now).CanCalculateCombat,
            "Ledger cleanup retained expired source diagnostics.");

        // Today is valid, but a negative timed row hides tomorrow's overflow.
        var integers = new PlayerAttributeFactory(18, PlayerAttributeMacroFactory.QualifiedDefinitions);
        var one = new AttributeSource(AttributeSourceKind.Equipment, "one");
        var two = new AttributeSource(AttributeSourceKind.Equipment, "two");
        integers.ReplaceSource(one, [integers.Create(one, 0, "basic.flat.attack", int.MaxValue, rule),
            integers.Create(one, 1, "basic.flat.attack", -1, rule, now.AddSeconds(1))]);
        var old = integers.ReadSnapshot(now);
        Expect(() => integers.ReplaceSource(two, [integers.Create(two, 0, "basic.flat.attack", 1, rule)]));
        Require(ReferenceEquals(old, integers.ReadSnapshot(now)), "Future overflow was not rejected atomically.");
        Require(!integers.ReadSnapshot(now).CanCalculateCombat, "A ledger without a compiled core became combat-ready.");
    }

    private static void VerifyScenePublication()
    {
        var clock = new Clock();
        var world = new SharedSceneInstance(new("snapshot-test"), [], clock);
        var observed = CharacterInitialProfile.Create(4);
        // The raw 4038 evidence deliberately retains current 362/max 351.
        // This fixture tests a committed live profile, whose HP must be valid.
        var profile = observed with { CurrentHp = Math.Min(observed.CurrentHp, observed.MaxHp) };
        var core = PlayerCombatAttributeCore.FromProfile(profile);
        var lease = world.RegisterPlayer(17, 1, new(0, 0), profile.CurrentHp, profile.MaxHp,
            profile.Level, core.Defensive, offensiveCache: core.Offensive);
        var initial = world.ReadPlayerAttributes(lease)!;
        Require(initial.CanCalculateCombat && initial.Core!.MaxHp == profile.MaxHp && initial.Core.Defence == 58,
            "Scene did not publish the existing qualified final values.");
        Require(world.TryCommitPlayerHealth(lease, a => new ScenePersistedHealth<int>(0, a.CurrentHp - 1, a.MaxHp), out _)
            && ReferenceEquals(initial, world.ReadPlayerAttributes(lease)), "HP-only changes rebuilt attributes.");
        var factory = new PlayerAttributeFactory(17, PlayerAttributeMacroFactory.QualifiedDefinitions);
        factory.CompileCombatCore(_ => core);
        Require(world.BindPlayerAttributeFactory(lease, factory)
            && ReferenceEquals(factory.ReadSnapshot(clock.GetUtcNow()), world.ReadPlayerAttributes(lease)),
            "Scene did not expose the bound immutable factory snapshot.");
        var before = world.Snapshot().Actors.Single();
        var buff = new AttributeSource(AttributeSourceKind.Buff, "hit-buff");
        factory.ReplaceSource(buff, [factory.Create(buff, 0, "core.hit", 2,
            PlayerAttributeMacroFactory.EquipmentAdd, clock.GetUtcNow().AddSeconds(1))]);
        var active = world.ReadPlayerAttributes(lease)!;
        Require(active.TryRead("core.hit", new(), out var hit, out _) && hit == 2
            && world.Snapshot().Actors.Single().OffensiveCacheRevision > before.OffensiveCacheRevision,
            "Source changes did not replace the scene exit/invalidate old plans.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var expired = world.ReadPlayerAttributes(lease)!;
        Require(expired.TryRead("core.hit", new(), out hit, out _) && hit == 0
            && expired.Revision > active.Revision, "Scene kept an expired precompiled frame.");
        factory.CompileCombatCore(_ => PlayerCombatAttributeCore.FromProfile(profile with { DerivedField72 = profile.DerivedField72 + 5 }));
        var uncommitted = world.ReadPlayerAttributes(lease)!;
        Require(uncommitted.Offensive is null && !uncommitted.CanCalculateCombat
            && uncommitted.Diagnostics.Any(d => d.Code == "uncommitted-combat-core"),
            "An uncommitted factory core replaced persistence authority.");
        var updated = profile with { CurrentHp = profile.CurrentHp - 1, DerivedField72 = profile.DerivedField72 + 5 };
        Require(world.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<int>(0, updated.CurrentHp, updated.MaxHp, updated), out _)
            && world.ReadPlayerAttributes(lease)!.CanCalculateCombat,
            "Matching committed profile did not restore the bound exit.");
        var replacement = world.RegisterPlayer(17, 1, new(0, 0), profile.CurrentHp, profile.MaxHp,
            profile.Level, core.Defensive, offensiveCache: core.Offensive);
        Require(world.ReadPlayerAttributes(lease) is null && !world.BindPlayerAttributeFactory(lease, factory)
            && world.ReadPlayerAttributes(replacement)!.Core == core, "A stale lease read/bound the new incarnation.");
        var maxOnly = profile with { MaxHp = profile.MaxHp + 10 };
        Require(world.TryCommitPlayerHealth(replacement, _ => new ScenePersistedHealth<int>(0, maxOnly.CurrentHp, maxOnly.MaxHp, maxOnly), out _)
            && world.ReadPlayerAttributes(replacement)!.Core!.MaxHp == maxOnly.MaxHp,
            "Maximum HP did not participate in the immutable attribute exit.");
    }

    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(timestamp);
        public void Advance(TimeSpan value) => timestamp += value.Ticks;
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or OverflowException) { return; }
        throw new Exception("Expected atomic validation failure.");
    }
}
