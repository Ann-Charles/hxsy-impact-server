using Impact.Server.Domain;

internal static class PlayerOffensiveCacheSnapshotTests
{
    public static Task Run()
    {
        var profile = CharacterInitialProfile.Create(4) with
        {
            CurrentHp = 100,
            MaxHp = 100,
            DerivedField72 = 190,
            DerivedField76 = 211,
            DerivedField32 = 4,
            DerivedField80 = 9,
            DerivedField48 = 130.25f,
            DerivedField52 = 7.5f,
            DerivedField56 = 100
        };
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile, out var offense)
            && offense is
            {
                WeaponDamage1: 190, WeaponDamage2: 211, Critical: 4, Speed: 9,
                CriticalDamagePercent: 130.25f, HitRatePercent: 7.5f, HealingPercent: 100
            },
            "The separately labelled current weapon, critical and speed values were conflated.");
        foreach (var invalid in new[]
        {
            profile with { ClassMask = 8 }, profile with { Level = 2 }, profile with { Provenance = "unknown" },
            profile with { DerivedField72 = 0x80000000 }, profile with { DerivedField76 = uint.MaxValue },
            profile with { DerivedField32 = uint.MaxValue }, profile with { DerivedField80 = 0x80000000 },
            profile with { DerivedField48 = float.NaN }, profile with { DerivedField52 = float.PositiveInfinity },
            profile with { DerivedField56 = -1 }
        })
            Require(!PlayerOffensiveCacheSnapshot.TryCreate(invalid, out var absent) && absent is null,
                "An unqualified offensive cache silently became a usable local baseline.");
        Require(PlayerOffensiveCacheSnapshot.TryCreate(profile with
        {
            DerivedField72 = 0,
            DerivedField76 = int.MaxValue,
            DerivedField32 = 0,
            DerivedField80 = 0,
            DerivedField48 = 0,
            DerivedField52 = -0f,
            DerivedField56 = 0
        }, out var zero) && zero.WeaponDamage2 == int.MaxValue && zero.HitRatePercentBits == 0x80000000,
            "Known zeros, signed boundaries or raw float32 bits were discarded.");

        var clock = new Clock();
        var ai = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
            SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth,
            new(false, true, false, false, false));
        var world = new SharedSceneInstance(new("S002"),
            [new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 100, AiProfile: ai)], clock);
        Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var defense), "Missing target fixture cache.");
        Expect<ArgumentException>(() => world.RegisterPlayer(1, 1, new(0, 0), 100, 100, 2,
            offensiveCache: offense));
        var lease = world.RegisterPlayer(1, 1, new(0, 0), 100, 100, combatCache: defense, offensiveCache: offense);
        var monster = world.Snapshot().Actors.Single(actor => actor.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryDamage(lease, monster, 1, 100).Accepted, "The passive AI fixture did not engage.");
        Require(world.TryBeginOrdinaryAttack(monster, lease, [TimeSpan.FromSeconds(1)], out var plan) is null,
            "The qualified incoming cut could not reserve a plan.");
        var original = Player();
        Commit(profile with { DerivedField72 = 333 });
        Require(Player() is { CombatCacheRevision: 1, OffensiveCacheRevision: 2, OffensiveCache.WeaponDamage1: 333 }
            && original.OffensiveCache!.WeaponDamage1 == 190,
            "An offensive-only update changed defense qualification or mutated an earlier observation.");
        clock.Advance(TimeSpan.FromSeconds(1));
        Require(world.TryCommitOrdinaryAttackSlice(plan!, 0, 1,
            (_, _, max, after) => new ScenePersistedHealth<int>(0, after, max), out _) is null,
            "An offensive-only change incorrectly cancelled the already qualified incoming damage.");
        var current = Player();
        Require(world.TryCommitPlayerHealth(lease, _ => new ScenePersistedHealth<int>(0, 90, 100), out _)
            && Player().OffensiveCache == current.OffensiveCache
            && Player().OffensiveCacheRevision == current.OffensiveCacheRevision,
            "HP-only persistence lost or revised the offensive cache.");
        Commit(profile with { CurrentHp = 90, DerivedField72 = 333, DerivedField36 = 77 });
        Require(Player() is { CombatCacheRevision: 2, OffensiveCacheRevision: 2 },
            "A defense-only update revised the independent offensive cache.");
        Commit(profile with { CurrentHp = 90, DerivedField36 = 77, DerivedField52 = float.NaN });
        Require(Player() is
        {
            CombatCacheRevision: 2, CombatCache.Defence: 77,
            OffensiveCacheRevision: 3, OffensiveCache: null
        },
            "A malformed offensive scalar removed an otherwise qualified target defense cache.");
        Commit(profile with { CurrentHp = 90, Level = 2 });
        Require(Player() is
        {
            Level: 2, CombatCache: null, OffensiveCache: null,
            CombatCacheRevision: 3, OffensiveCacheRevision: 4
        },
            "An unsupported replacement level retained old baseline qualification.");
        var replacement = world.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        Require(!world.TrySnapshot(lease, out _) && world.TrySnapshot(replacement, out var observation)
            && observation.Player is { OffensiveCache: null, OffensiveCacheRevision: 0 },
            "A new lease inherited an earlier character's offensive cache.");
        return Task.CompletedTask;

        SharedSceneActor Player() => world.Snapshot().Actors.Single(actor => actor.ActorId == lease.ActorId);
        void Commit(CharacterInitialProfile committed) => Require(world.TryCommitPlayerHealth(lease,
            _ => new ScenePersistedHealth<int>(0, committed.CurrentHp, committed.MaxHp, committed), out _),
            "The committed profile bridge rejected the active lease.");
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
