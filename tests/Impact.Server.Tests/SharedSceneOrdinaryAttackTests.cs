using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class SharedSceneOrdinaryAttackTests
{
    public static async Task Run()
    {
        VerifyEligibilityAndDeadlines();
        VerifyInvalidationAndInstanceIsolation();
        VerifyGodModeCutsAndLeases();
        await VerifyTransactionalCuts();
    }

    private static void VerifyEligibilityAndDeadlines()
    {
        var fixture = new Fixture();
        var world = fixture.World;
        var target = fixture.Target;
        Require(world.TryBeginOrdinaryAttack(fixture.Monster, target, [TimeSpan.Zero], out _) ==
            SceneOrdinaryAttackError.AttackerIneligible, "Passive visibility reserved an attack without threat.");
        var neutral = world.Snapshot().Actors.Single(actor => actor.PlacementId == 2);
        Require(world.TryBeginOrdinaryAttack(neutral.ActorId, target, [TimeSpan.Zero], out _) ==
            SceneOrdinaryAttackError.AttackerIneligible, "A static NPC acquired an ordinary attack plan.");
        Require(world.TryBeginOrdinaryAttack(target.ActorId, target, [TimeSpan.Zero], out _) ==
            SceneOrdinaryAttackError.UnknownAttacker, "Player actors entered the ordinary biology path.");
        Engage(fixture);
        var delays = new[] { TimeSpan.FromSeconds(.4), TimeSpan.FromSeconds(.4), TimeSpan.FromSeconds(1) };
        var plan = Begin(fixture, delays);
        delays[0] = TimeSpan.Zero;
        Require(plan.Deadlines[0] == TimeSpan.FromSeconds(.4), "External cut mutation changed an owned plan.");
        Require(world.TryBeginOrdinaryAttack(fixture.Monster, target, [TimeSpan.Zero], out _) ==
            SceneOrdinaryAttackError.AttackAlreadyPending, "Two attacks overlapped for one biology incarnation.");
        var calls = 0;
        ScenePersistedHealth<int> Persist(long character, uint before, uint max, uint after)
        {
            calls++;
            Require(character == 1 && max == 100, "A cut persisted against another character.");
            return new(calls, after, max);
        }
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 10, Persist, out _) ==
            SceneOrdinaryAttackError.SliceNotDue && calls == 0, "A cut ran before its source deadline.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(.4));
        Require(world.TryCommitOrdinaryAttackSlice(plan, 1, 10, Persist, out _) ==
            SceneOrdinaryAttackError.SliceOutOfOrder && calls == 0, "A later equal-time cut bypassed source order.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 10, Persist, out var first) is null
            && first?.Change is { BeforeHp: 100, AfterHp: 90, ActualDamage: 10 }, "The first due cut failed.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 0, 10, Persist, out _) ==
            SceneOrdinaryAttackError.SliceOutOfOrder && calls == 1, "Duplicate dispatch applied damage twice.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 1, 0, Persist, out var miss) is null
            && miss?.Change is { BeforeHp: 90, AfterHp: 90, ActualDamage: 0 }, "A miss failed to consume its distinct cut.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, -1, 10, Persist, out _) ==
            SceneOrdinaryAttackError.SliceInvalid && calls == 2, "An invalid cut reached storage.");
        Require(world.CancelOrdinaryAttack(plan) && !world.CancelOrdinaryAttack(plan), "Cancellation was not once-only.");
        Require(world.TryCommitOrdinaryAttackSlice(plan, 2, 10, Persist, out _) ==
            SceneOrdinaryAttackError.PlanExpired && calls == 2, "A cancelled plan continued damaging.");
        Expect<ArgumentException>(() => world.TryBeginOrdinaryAttack(fixture.Monster, target, [], out _));
        Expect<ArgumentException>(() => world.TryBeginOrdinaryAttack(fixture.Monster, target,
            [TimeSpan.FromSeconds(1), TimeSpan.Zero], out _));
        foreach (var flags in new[] { Flags with { NoAttack = true }, Flags with { NoMeleeAttack = true } })
        {
            var denied = new Fixture(flags);
            Engage(denied);
            Require(denied.World.TryBeginOrdinaryAttack(denied.Monster, denied.Target, [TimeSpan.Zero], out _) ==
                SceneOrdinaryAttackError.AttackerIneligible, "NoAttack/NoMelee gates were bypassed.");
        }
    }

    private static void VerifyInvalidationAndInstanceIsolation()
    {
        ScenePersistedHealth<int> Forbidden(long character, uint before, uint max, uint after) =>
            throw new Exception("An invalid plan reached persistence.");
        var leaving = new Fixture();
        Engage(leaving);
        var plan = Begin(leaving, [TimeSpan.FromSeconds(1)]);
        var other = new Fixture();
        Engage(other);
        _ = Begin(other, [TimeSpan.FromSeconds(1)]);
        other.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(other.World.Key == leaving.World.Key && other.Monster == leaving.Monster
            && other.World.TryCommitOrdinaryAttackSlice(plan, 0, 1, Forbidden, out _) == SceneOrdinaryAttackError.PlanExpired,
            "A plan crossed instances with identical map and numeric actor IDs.");
        leaving.World.MovePlayer(leaving.Target, new(20, 0));
        leaving.World.MovePlayer(leaving.Target, new(0, 0));
        leaving.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(leaving.World.TryCommitOrdinaryAttackSlice(plan, 0, 1, Forbidden, out _) ==
            SceneOrdinaryAttackError.PlanExpired, "Leaving and returning to range revived an invalidated plan.");

        var replaced = new Fixture();
        Engage(replaced);
        plan = Begin(replaced, [TimeSpan.FromSeconds(1)]);
        _ = replaced.World.RegisterPlayer(1, 1, new(0, 0), 100, 100);
        replaced.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(replaced.World.TryCommitOrdinaryAttackSlice(plan, 0, 1, Forbidden, out _) ==
            SceneOrdinaryAttackError.PlanExpired, "A replacement login inherited an old target lease.");

        var killed = new Fixture();
        Engage(killed);
        plan = Begin(killed, [TimeSpan.FromSeconds(1)]);
        Require(killed.World.TryDamage(killed.Target, killed.Monster, 999, 100).Accepted, "The death fixture failed.");
        killed.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(killed.World.TryCommitOrdinaryAttackSlice(plan, 0, 1, Forbidden, out _) ==
            SceneOrdinaryAttackError.PlanExpired, "A dead biology retained delayed damage.");
    }

    private static void VerifyGodModeCutsAndLeases()
    {
        var fixture = new Fixture();
        Engage(fixture);
        var plan = Begin(fixture, [TimeSpan.Zero, TimeSpan.Zero]);
        Require(fixture.World.TrySetPlayerGodMode(fixture.Target, true, out var enabled) && enabled,
            "God mode did not bind to the current lease.");
        ScenePersistedHealth<bool> Persist(long id, uint before, uint max, uint after) => new(true, after, max);
        Require(fixture.World.TryCommitOrdinaryAttackSlice(plan, 0, uint.MaxValue, Persist, out var immune) is null
            && immune!.Change is { AfterHp: 100, ActualDamage: 0, Death: null },
            "A reserved lethal cut bypassed god mode or produced death.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Target, false, out enabled) && !enabled
            && fixture.World.TryCommitOrdinaryAttackSlice(plan, 1, 10, Persist, out var normal) is null
            && normal!.Change is { AfterHp: 90, ActualDamage: 10 }, "Disabling god mode did not restore the next cut.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Target, null, out enabled) && enabled,
            "Atomic god toggle failed.");
        var other = fixture.World.RegisterPlayer(2, 2, new(0, 0), 100, 100);
        Require(fixture.World.TrySnapshot(other, out var observed) && !observed.Player.GmGodMode,
            "God mode leaked to another player.");
        var replacement = fixture.World.RegisterPlayer(1, 1, new(0, 0), 90, 100);
        Require(!fixture.World.TrySetPlayerGodMode(fixture.Target, true, out _)
            && fixture.World.TrySnapshot(replacement, out observed) && !observed.Player.GmGodMode,
            "A replacement lease inherited god mode or allowed a stale GM write.");
    }

    private static async Task VerifyTransactionalCuts()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", "attack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "business.db");
        try
        {
            var characters = new CharacterStore(path);
            characters.Initialize();
            var account = characters.GetOrCreateLocalAccount("attack-test");
            var character = characters.Create(account, 0, "AttackTarget", 4, []);
            var progress = new CharacterProgressStore(path);
            _ = progress.GetOrCreate(character);
            Execute(path, "UPDATE character_vitals SET current_hp=100,max_hp=100; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureState','keep');");
            var fixture = new Fixture(characterId: character.Id);
            var store = new CharacterCombatStore(path);
            Engage(fixture);
            var plan = Begin(fixture, [TimeSpan.Zero, TimeSpan.Zero]);
            ScenePersistedHealth<CharacterDamageCommit> Persist(long id, uint before, uint max, uint after)
            {
                var result = store.CommitDamage(account, id, before, max, after);
                return new(result, result.After.CurrentHp, result.After.MaxHp);
            }
            Execute(path, "CREATE TRIGGER block_attack AFTER UPDATE ON character_progress BEGIN SELECT RAISE(ABORT,'injected attack failure'); END;");
            Expect<SqliteException>(() => fixture.World.TryCommitOrdinaryAttackSlice(plan, 0, 10, Persist, out _));
            Require(PlayerHp(fixture) == 100 && progress.GetOrCreate(character).CurrentHp == 100,
                "Failed persistence changed shared HP or committed a partial SQLite write.");
            Execute(path, "DROP TRIGGER block_attack;");
            var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() =>
                fixture.World.TryCommitOrdinaryAttackSlice(plan, 0, 10, Persist, out var commit))));
            Require(results.Count(value => value is null) == 1 && PlayerHp(fixture) == 90
                && progress.GetOrCreate(character).CurrentHp == 90, "Concurrent dispatch duplicated a cut or diverged HP.");

            // A stale saved HP and an unrelated future JSON field must not undo authority.
            Execute(path, "UPDATE character_vitals SET current_hp=100;");
            Require(fixture.World.TryCommitOrdinaryAttackSlice(plan, 1, uint.MaxValue, Persist, out var death) is null
                && death?.Change is { BeforeHp: 90, AfterHp: 0, ActualDamage: 90, Death.KillerActorId: var killer }
                && killer == fixture.Monster && death.Result.PersistedBeforeHp == 100,
                "A lethal cut used stale database HP or lost the biology killer identity.");
            Require(PlayerHp(fixture) == 0 && progress.GetOrCreate(character).CurrentHp == 0
                && ReadFutureState(path) == "keep", "Lethal persistence lost HP or unrelated progress fields.");
            Require(fixture.World.TryCommitOrdinaryAttackSlice(plan, 1, 1, Persist, out _) ==
                SceneOrdinaryAttackError.PlanExpired, "A completed lethal plan committed twice.");

            // Recovery continues to use the same gate and cannot resurrect the target.
            var recovery = new ItemUseStore(path, new InventoryStore(path, _ => null), _ => null);
            Require(fixture.World.TryCommitPlayerHealth(fixture.Target, actor =>
            {
                var result = recovery.Advance(account, character.Id, 1000, actor.CurrentHp);
                return new ScenePersistedHealth<ItemRecoveryAdvanceResult>(result, result.Profile.CurrentHp, result.Profile.MaxHp);
            }, out var healed) && healed.Change is { AfterHp: 0, Death: null }, "Recovery revived a dead damage target.");
            Expect<InvalidDataException>(() => store.CommitDamage(account + 1, character.Id, 1, 100, 0));
            Expect<InvalidDataException>(() => store.CommitDamage(account, character.Id, 1, 101, 0));
            Require(progress.GetOrCreate(character).CurrentHp == 0, "Owner/MaxHp rejection changed progress.");
            Expect<SqliteException>(() => Execute(path, "UPDATE character_progress SET level=0;"));
            Require(progress.GetOrCreate(character) is { Level: 1, CurrentHp: 0 } && ReadFutureState(path) == "keep",
                "An invalid typed level changed the durable profile or its residual JSON.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, true);
        }
    }

    private static readonly SceneOrdinaryAiCandidateFlags Flags = new(false, true, false, false, false);
    private sealed class Fixture
    {
        public Clock Clock { get; } = new();
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Target { get; }
        public uint Monster { get; }
        public Fixture(SceneOrdinaryAiCandidateFlags? flags = null, long characterId = 1)
        {
            var profile = new SceneOrdinaryAiProfile(2, 4, 2, .5f, 45,
                SceneOrdinaryAiGuardDefault.V15Ordinary45, SceneOrdinaryAiReturnPolicy.GroupNoneBirth, flags ?? Flags);
            World = new(new("S002"),
                [new(1, 40323, new(0, 0), IsOffensiveTarget: true, InitialMaxHp: 100, AiProfile: profile),
                    new(2, 10027, new(0, 0), InitialMaxHp: 100)], Clock);
            Target = World.RegisterPlayer(1, characterId, new(0, 0), 100, 100);
            Monster = World.Snapshot().Actors.Single(actor => actor.PlacementId == 1).ActorId;
        }
    }
    private sealed class Clock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref timestamp);
        public void Advance(TimeSpan value) => Interlocked.Add(ref timestamp, value.Ticks);
    }
    private static void Engage(Fixture fixture) => Require(fixture.World.TryDamage(fixture.Target,
        fixture.Monster, 1, 100).Accepted, "Passive engagement failed.");
    private static SceneOrdinaryAttackPlan Begin(Fixture fixture, IReadOnlyList<TimeSpan> delays)
    {
        Require(fixture.World.TryBeginOrdinaryAttack(fixture.Monster, fixture.Target, delays, out var plan) is null
            && plan is not null, "An eligible server attack plan failed to reserve.");
        return plan!;
    }
    private static uint PlayerHp(Fixture fixture) => fixture.World.Snapshot().Actors.Single(actor =>
        actor.ActorId == fixture.Target.ActorId).CurrentHp;
    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
    private static string ReadFutureState(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT json_extract(profile_json,'$.FutureState') FROM character_progress;";
        return (string)command.ExecuteScalar()!;
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Expect<T>(Action run) where T : Exception
    {
        try { run(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
