using System.Text.Json;
using System.Text.Json.Nodes;
using Impact.Server.Domain;

internal static class PlayerCombatCacheSnapshotTests
{
    public static Task Run()
    {
        VerifyCacheQualification();
        VerifyCommittedProfilesAndPlans();
        return Task.CompletedTask;
    }

    private static void VerifyCacheQualification()
    {
        var profile = CharacterInitialProfile.Create(4);
        Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var cache)
            && cache is { Defence: 58, Dodge: 49, DefenceRaw: 58, DodgeRaw: 49, Level: 1 },
            "The current labelled local cache did not retain its source values.");
        Require(cache!.ToCandidateTarget(3) is { Level: 1, ValidLevel: 3, FinalDefence: 58, FinalDodge: 49 },
            "ValidLevel was inferred from Level instead of the separately qualified input.");
        Expect<ArgumentOutOfRangeException>(() => cache.ToCandidateTarget(0));
        Expect<ArgumentOutOfRangeException>(() => cache.ToCandidateTarget(101));
        Require(PlayerCombatCacheSnapshot.TryCreate(profile with { DerivedField36 = 0, DerivedField40 = 0 }, out var zero)
            && zero is { Defence: 0, Dodge: 0 }, "Known zero was confused with an unavailable cache.");
        Require(PlayerCombatCacheSnapshot.TryCreate(profile with { DerivedField36 = int.MaxValue }, out var boundary)
            && boundary.Defence == int.MaxValue, "A nonnegative signed boundary was lost.");
        foreach (var unknown in new[]
        {
            CharacterInitialProfile.Create(8), profile with { Level = 0 }, profile with { Level = 2 },
            profile with { Provenance = "unverified" }, profile with { DerivedField36 = 0x80000000 },
            profile with { DerivedField40 = uint.MaxValue }
        })
            Require(!PlayerCombatCacheSnapshot.TryCreate(unknown, out var absent) && absent is null,
                "An unsupported source or signed-negative value silently became a combat baseline.");

        // Preserve the stored unsigned offset names. Old JSON may omit these properties.
        var json = JsonNode.Parse(JsonSerializer.Serialize(profile))!.AsObject();
        json.Remove("DerivedField36"); json.Remove("DerivedField40");
        var restored = JsonSerializer.Deserialize<CharacterInitialProfile>(json.ToJsonString())!;
        Require(PlayerCombatCacheSnapshot.TryCreate(restored, out var oldCache) && oldCache == cache,
            "Typed cache introduction changed old-profile defaults or value equality.");
        Require(JsonSerializer.Serialize(restored).Contains("\"DerivedField36\":58", StringComparison.Ordinal),
            "The persisted field name was renamed to a business label.");
    }

    private static void VerifyCommittedProfilesAndPlans()
    {
        var clock = new Clock();
        var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
            SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
            new(false, true, false, false, false));
        var world = new SharedSceneInstance(new("S002"),
            [new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 100, AiProfile: ai)], clock);
        var profile = CharacterInitialProfile.Create(4) with { CurrentHp = 100, MaxHp = 100 };
        Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var cache), "The fixture cache is unavailable.");
        Expect<ArgumentException>(() => world.RegisterPlayer(1, 1, new(0, 0), 100, 100, 2, cache));
        var target = world.RegisterPlayer(1, 1, new(0, 0), 100, 100, 1, cache);
        var monster = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryDamage(target, monster, 1, 100).Accepted, "The passive attack fixture did not engage.");
        var plan = Begin();
        Require(plan.TargetCombatCacheRevision == 1, "The plan did not bind the target's cache revision.");

        // Equal newly constructed snapshots and HP-only updates preserve a valid plan.
        Commit(profile with { CurrentHp = 90 });
        Require(Player().CombatCacheRevision == 1, "Healing/damage-only profile copies invalidated the cache.");
        Require(world.TryCommitPlayerHealth(target, actor => new ScenePersistedHealth<int>(0, 80, actor.MaxHp), out _),
            "HP-only state update failed.");
        clock.Advance(TimeSpan.FromSeconds(1));
        var calls = 0;
        ScenePersistedHealth<int> Persist(long id, uint before, uint max, uint after)
        {
            calls++;
            return new(0, after, max);
        }
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 1, Persist, out _) is null && calls == 1
            && Player().CombatCacheRevision == 1, "An unchanged cache cancelled a qualified delayed cut.");

        plan = Begin();
        var saved = Player();
        Commit(profile with { CurrentHp = saved.CurrentHp, DerivedField36 = 77, DerivedField40 = 0 });
        Require(Player() is { CombatCacheRevision: 2, CombatCache.Defence: 77, CombatCache.Dodge: 0 },
            "The committed attribute profile did not replace the immutable target cache.");
        Require(saved.CombatCache is { Defence: 58, Dodge: 49 }, "A published earlier observation was mutated.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 1, Persist, out _) == SceneOrdinaryAttackError.PlanExpired
            && calls == 1, "Changed defence/dodge left a precomputed delayed attack eligible.");

        plan = Begin();
        Commit(profile with { CurrentHp = Player().CurrentHp, Level = 2 });
        Require(Player() is { Level: 2, CombatCache: null, CombatCacheRevision: 3 },
            "An unsupported level retained the level-one local attribute baseline.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 1, Persist, out _) == SceneOrdinaryAttackError.PlanExpired
            && calls == 1, "An unsupported replacement cache did not invalidate pending damage.");
        var beforeInvalid = Player();
        Expect<InvalidDataException>(() => Commit(profile with { CurrentHp = 0, MaxHp = 0 }));
        Expect<InvalidDataException>(() => world.TryCommitPlayerHealth(target,
            _ => new ScenePersistedHealth<int>(0, beforeInvalid.CurrentHp, beforeInvalid.MaxHp,
                profile with { CurrentHp = 0 }), out _));
        Require(Player() == beforeInvalid, "An invalid persistence receipt partially mutated scene health/cache.");

        var replacement = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        Require(!world.TrySnapshot(target, out _) && world.TrySnapshot(replacement, out var observation)
            && observation.Player is { CombatCache: null, CombatCacheRevision: 0 },
            "A new login inherited the old lease's attribute cache.");

        SharedSceneActor Player() => world.Snapshot().Actors.Single(actor => actor.ActorId == target.ActorId);
        void Commit(CharacterInitialProfile committed) => Require(world.TryCommitPlayerHealth(target,
            _ => new ScenePersistedHealth<int>(0, committed.CurrentHp, committed.MaxHp, committed), out _),
            "The committed profile bridge rejected an active lease.");
        SceneOrdinaryAttackPlan Begin()
        {
            Require(world.TryBeginOrdinaryAttack(monster, target, [TimeSpan.FromSeconds(1)], out var pending) is null,
                "The delayed attack fixture could not reserve a plan.");
            return pending!;
        }
    }

    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(TimeSpan value) => timestamp += value.Ticks;
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
