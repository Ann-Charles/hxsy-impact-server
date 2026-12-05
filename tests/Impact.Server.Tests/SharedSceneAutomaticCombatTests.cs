using System.Buffers.Binary;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class SharedSceneAutomaticCombatTests
{
    public static async Task Run()
    {
        VerifyQualificationAndProtocol();
        await VerifyClockAndCuts();
        VerifyCancellationMissAndFault();
        VerifyGodModeJournal();
        VerifyDurableOwnedReceipt();
        VerifyReceivedSnapshotChangesBetweenCuts();
        VerifyReceivedSnapshotChangesBetweenCuts(expire: true);
    }

    private static void VerifyGodModeJournal()
    {
        var fixture = new Fixture();
        Engage(fixture);
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(fixture.World.DispatchOrdinaryCombat().Started == 1, "God fixture did not reserve a melee action.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Lease, true, out _), "Melee god setup failed.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(fixture.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(fixture) == 100,
            "Automatic melee damaged an immune player.");
        var cut = fixture.World.Snapshot().CombatEvents!.Last();
        Require(cut is { PresentationAmount: 0, HealthChange.ActualDamage: 0, HealthChange.Death: null }
            && BinaryPrimitives.ReadInt32LittleEndian(OrdinaryMeleePackets.FromEvent(cut).AsSpan(10)) == 0,
            "An immune melee cut published a nonzero damage number.");
        Require(fixture.World.TrySetPlayerGodMode(fixture.Lease, false, out _), "Melee god disable failed.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(fixture.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(fixture) == 97,
            "The remaining reserved melee cut did not resume after disabling god mode.");
    }

    private static void VerifyQualificationAndProtocol()
    {
        var definition = AutomaticCombatTestData.Definition();
        Require(SceneAutomaticOrdinaryAttackProfile.Create(definition, AutomaticCombatTestData.Ai) is
        { Actions.Count: 2, Interval.TotalSeconds: 2 }, "Qualified current action/timing was omitted.");
        foreach (var invalid in new[] { definition with { ModelActions = null },
            definition with { MotionModel = definition.MotionModel! with { ModelResource = null } },
            definition with { ModelActions = definition.ModelActions! with
                { Source = definition.ModelActions.Source with { Sha256 = "other" } } },
            definition with { TemplateLevel = 101 },
            definition with { CandidateCombat = definition.CandidateCombat! with { WaveRaw = 1 } },
            definition with { ModelMeleeTimelines = [] },
            definition with { ModelActions = definition.ModelActions! with
                { Actions = [new(201, "idle.kf", 0, 50, 20)] } } })
            Require(SceneAutomaticOrdinaryAttackProfile.Create(invalid, AutomaticCombatTestData.Ai) is null,
                "An unqualified action, model or combat branch obtained automatic attacks.");
        Require(SceneAutomaticOrdinaryAttackProfile.Create(definition, null) is null,
            "Static map objects obtained automatic combat without ordinary AI.");
        foreach (var type in new[] { "2", "3", "", "unknown" })
        {
            var fields = definition.RawFields.ToArray(); fields[10] = type;
            Require(SceneAutomaticOrdinaryAttackProfile.Create(definition with { RawFields = fields },
                AutomaticCombatTestData.Ai) is null, "An externally supplied AI bypassed the static type gate.");
        }
        var item = new SceneOrdinaryCombatEvent(1, TimeSpan.Zero, SceneOrdinaryCombatEventKind.Started,
            0xC0000000, Guid.NewGuid(), new(1, Guid.NewGuid()), 1020,
            CandidateOrdinaryMeleeOutcome.Hit, 11, -1, null);
        var start = OrdinaryMeleePackets.FromEvent(item);
        Require(start.Length == 20 && BinaryPrimitives.ReadUInt16LittleEndian(start) == 219
            && BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(2)) == item.AttackerId
            && BinaryPrimitives.ReadUInt32LittleEndian(start.AsSpan(6)) == 1
            && BinaryPrimitives.ReadInt32LittleEndian(start.AsSpan(10)) == 11
            && BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(14)) == 1
            && BinaryPrimitives.ReadUInt16LittleEndian(start.AsSpan(16)) == 1020,
            "The current positive-action S219 layout changed.");
        var cut = OrdinaryMeleePackets.FromEvent(item with
        {
            Kind = SceneOrdinaryCombatEventKind.CutCommitted,
            Outcome = CandidateOrdinaryMeleeOutcome.Critical
        });
        Require(BinaryPrimitives.ReadUInt16LittleEndian(cut.AsSpan(14)) == 3
            && BinaryPrimitives.ReadUInt16LittleEndian(cut.AsSpan(16)) == ushort.MaxValue
            && BinaryPrimitives.ReadUInt16LittleEndian(cut.AsSpan(18)) == 0,
            "Direct result flags, action sentinel or trailing opaque policy changed.");
        Expect<ArgumentOutOfRangeException>(() => OrdinaryMeleePackets.FromEvent(item with { ActionId = 32768 }));
    }

    private static async Task VerifyClockAndCuts()
    {
        var fixture = new Fixture();
        Require(fixture.World.DispatchOrdinaryCombat().Started == 0 && fixture.Calls == 0,
            "Visibility alone attacked a passive target.");
        Engage(fixture);
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(fixture.World.DispatchOrdinaryCombat() is { Started: 1, CommittedCuts: 0 },
            "The eligible actor did not reserve exactly one model action.");
        for (var i = 0; i < 20; i++) _ = fixture.World.Snapshot();
        Require(fixture.Calls == 0 && Hp(fixture) == 100, "AOI snapshots drove damage.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(200));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(fixture.World.DispatchOrdinaryCombat)));
        Require(concurrent.Sum(result => result.CommittedCuts) == 1 && fixture.Calls == 1 && Hp(fixture) == 97,
            "Concurrent dispatch duplicated an equal-time cut.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(fixture.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(fixture) == 94,
            "Equal-time cuts were merged or all caught up in one tick.");
        fixture.Clock.Advance(TimeSpan.FromSeconds(10));
        Require(fixture.World.DispatchOrdinaryCombat() is { Started: 0, CommittedCuts: 1 } && Hp(fixture) == 89,
            "Late dispatch ran extra attacks or lost the last remainder.");
        var journal = fixture.World.Snapshot().CombatEvents!;
        Require(journal.Select(e => e.Sequence).SequenceEqual(new long[] { 1, 2, 3, 4 })
            && journal.Select(e => e.PresentationAmount).SequenceEqual(new[] { 11, 3, 3, 5 })
            && journal[3].HealthChange is { ActualDamage: 5 }, "Owned journal lost ordered actual committed cuts.");
        fixture.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(fixture.World.DispatchOrdinaryCombat().Started == 1,
            "Completed attacks never resumed their interval policy.");
        var noAuthority = new Fixture(authority: false);
        Engage(noAuthority);
        Require(noAuthority.World.DispatchOrdinaryCombat().Started == 0,
            "A mapped cache without owner-bound persistence granted damage authority.");
    }

    private static void VerifyReceivedSnapshotChangesBetweenCuts(bool expire = false)
    {
        var f = new Fixture(virtualUtc: true);
        Engage(f); Require(f.World.DispatchOrdinaryCombat().Started == 1, "Snapshot-cut fixture failed to begin.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(200));
        Require(f.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(f) == 97, "Initial captured cut differs.");
        var draws = f.Random.Calls;
        var source = f.World.PlayerBuffAttributeSource(f.Lease, BuffAttributeProducer.Fury, "received-fixture")!;
        var rows = new[] { ("buff.fury.received-mask3", -50), ("buff.fury.received-mask8", 100) }
            .Select((pair, i) => new PlayerAttributeContribution(source, i,
                BuffAttributeProjection.Definitions.Single(d => d.Id == pair.Item1), pair.Item2, BuffAttributeProjection.Add,
                expire ? f.Clock.GetUtcNow().AddMilliseconds(150) : null, f.Lease.ActorId, 77)).ToArray();
        Require(f.World.ApplyPlayerBuffAttributeSnapshot(f.Lease, BuffAttributeProducer.Fury, 1, [new(source, rows)]),
            "Received snapshot was rejected.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(f.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(f) == 95 && f.Random.Calls == draws,
            "New received channels cancelled/rerolled the captured attack or failed to apply at its next cut.");
        if (!expire)
            Require(f.World.ApplyPlayerBuffAttributeSnapshot(f.Lease, BuffAttributeProducer.Fury, 2, []), "Received removal failed.");
        f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(f.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(f) == 90 && f.Random.Calls == draws,
            "Received removal/expiry left a modifier or discarded the captured remainder.");
        if (expire)
        {
            Require(!f.World.ReadPlayerAttributes(f.Lease)!.Totals.Any(t => t.Definition.CombatRole is
                CombatAttributeRole.FuryReceivedMask3 or CombatAttributeRole.FuryReceivedMask8),
                "An expired contribution survived before producer cleanup.");
            Require(f.World.ApplyPlayerBuffAttributeSnapshot(f.Lease, BuffAttributeProducer.Fury, 2, []),
                "Delayed expiry cleanup failed.");
        }
    }

    private static void VerifyCancellationMissAndFault()
    {
        var moved = new Fixture();
        Engage(moved); _ = moved.World.DispatchOrdinaryCombat();
        moved.World.MovePlayer(moved.Lease, new(30, 0));
        moved.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(moved.World.DispatchOrdinaryCombat().CommittedCuts == 0 && moved.Calls == 0,
            "Leaving melee range retained delayed damage.");
        var replaced = new Fixture();
        Engage(replaced); _ = replaced.World.DispatchOrdinaryCombat();
        _ = replaced.World.RegisterPlayer(1, 1, new(0, 0), 100, 100, combatCache: AutomaticCombatTestData.Cache);
        replaced.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(replaced.World.DispatchOrdinaryCombat().CommittedCuts == 0 && replaced.Calls == 0,
            "An old target lease attacked a replacement login.");
        var changed = new Fixture();
        Engage(changed); _ = changed.World.DispatchOrdinaryCombat();
        var profile = AutomaticCombatTestData.PlayerProfile with { DerivedField36 = 1 };
        _ = changed.World.TryCommitPlayerHealth(changed.Lease,
            _ => new ScenePersistedHealth<bool>(true, 100, 100, profile), out _);
        changed.Clock.Advance(TimeSpan.FromMilliseconds(500));
        Require(changed.World.DispatchOrdinaryCombat().CommittedCuts == 0 && changed.Calls == 0,
            "Changed target attributes retained a precomputed cut.");
        var missProfile = AutomaticCombatTestData.PlayerProfile with { DerivedField40 = 99999 };
        PlayerCombatCacheSnapshot.TryCreate(missProfile, out var missCache);
        var miss = new Fixture(cache: missCache, random: new(1, 9999));
        Engage(miss); _ = miss.World.DispatchOrdinaryCombat();
        miss.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(miss.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(miss) == 100
            && miss.World.Snapshot().CombatEvents!.Count == 2,
            "Miss generated damage or more than its first notification cut.");
        var busy = new Fixture();
        Engage(busy); _ = busy.World.DispatchOrdinaryCombat();
        busy.Failure = new SqliteException("injected busy", 5);
        busy.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(busy.World.DispatchOrdinaryCombat() is { CommittedCuts: 0, Faults.Count: 1 }
            && Hp(busy) == 100 && busy.World.Snapshot().CombatEvents!.Count == 1,
            "Failed persistence advanced HP or published a fake committed cut.");
        var draws = busy.Random.Calls;
        busy.Failure = null;
        busy.Clock.Advance(TimeSpan.FromMilliseconds(100));
        Require(busy.World.DispatchOrdinaryCombat().CommittedCuts == 1 && Hp(busy) == 97
            && busy.Random.Calls == draws, "Retry rerolled the attack or skipped its uncommitted cut.");
        var rejected = new Fixture();
        Engage(rejected); _ = rejected.World.DispatchOrdinaryCombat();
        rejected.Failure = new InvalidDataException("owner mismatch");
        rejected.Clock.Advance(TimeSpan.FromSeconds(1));
        Require(rejected.World.DispatchOrdinaryCombat().Faults.Single().Retryable == false,
            "Invalid owned progress was treated as a transient lock.");
        rejected.Failure = null;
        rejected.Clock.Advance(TimeSpan.FromSeconds(10));
        Require(rejected.World.DispatchOrdinaryCombat() is { Started: 0, CommittedCuts: 0 },
            "A faulted authority continued automatic persistence.");
    }

    private static void VerifyDurableOwnedReceipt()
    {
        var dir = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", "auto-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "business.db");
        try
        {
            var chars = new CharacterStore(path); chars.Initialize();
            var account = chars.GetOrCreateLocalAccount("auto-owned-test");
            var character = chars.Create(account, 0, "AutoOwned", 4, []);
            var progress = new CharacterProgressStore(path); _ = progress.GetOrCreate(character);
            var store = new CharacterCombatStore(path);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE character_vitals SET current_hp=100,max_hp=100; UPDATE character_progress SET profile_json=json_set(profile_json,'$.DerivedField36',0,'$.DerivedField40',0,'$.FutureState','keep');";
            command.ExecuteNonQuery();
            var receipt = store.CommitSceneDamage(account, character.Id, 100, 100, 97, AutomaticCombatTestData.Cache);
            Require(receipt is { CurrentHp: 97, CommittedProfile.CurrentHp: 97 }
                && progress.GetOrCreate(character).CurrentHp == 97, "Durable scene receipt disagreed with SQLite HP.");
            command.CommandText = "SELECT json_extract(profile_json,'$.FutureState') FROM character_progress;";
            Require((string)command.ExecuteScalar()! == "keep", "Automatic combat destroyed unrelated future JSON.");
            Expect<InvalidDataException>(() => store.CommitSceneDamage(account + 1, character.Id, 97, 100, 96, AutomaticCombatTestData.Cache));
            command.CommandText = "UPDATE character_progress SET profile_json=json_set(profile_json,'$.DerivedField36',10);";
            command.ExecuteNonQuery();
            Expect<InvalidDataException>(() => store.CommitSceneDamage(account, character.Id, 97, 100, 96, AutomaticCombatTestData.Cache));
            Require(progress.GetOrCreate(character).CurrentHp == 97, "Cache/owner rejection partially committed HP.");
            // The residual JSON guard rejects a non-object before it can
            // damage the authoritative typed profile.
            command.CommandText = "UPDATE character_progress SET profile_json='[]';";
            Expect<SqliteException>(() => command.ExecuteNonQuery());
            Require(progress.GetOrCreate(character).CurrentHp == 97, "Rejected corrupt residual JSON changed durable health.");
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    private sealed class Fixture
    {
        public AutomaticCombatTestData.Clock Clock { get; }
        public SharedSceneInstance World { get; }
        public ScenePlayerLease Lease { get; }
        public uint Monster { get; }
        public AutomaticCombatTestData.Draws Random { get; }
        public int Calls { get; private set; }
        public Exception? Failure { get; set; }
        public Fixture(bool authority = true, PlayerCombatCacheSnapshot? cache = null,
            AutomaticCombatTestData.Draws? random = null, bool virtualUtc = false)
        {
            Clock = new(virtualUtc);
            Random = random ?? new();
            World = new(new("S002"), [AutomaticCombatTestData.Placement()], Clock, combatRandom: Random);
            var capability = authority ? ScenePlayerCombatAuthority.LocalLevelOneClass4((id, before, max, after, expected) =>
            {
                if (Failure is not null) throw Failure;
                Calls++;
                Require(id == 1 && max == 100, "Automatic cut persisted against the wrong owner.");
                return new(true, after, max);
            }) : null;
            Lease = World.RegisterPlayer(1, 1, new(0, 0), 100, 100,
                combatCache: cache ?? AutomaticCombatTestData.Cache, combatAuthority: capability);
            Monster = World.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
        }
    }
    private static uint Hp(Fixture f) => f.World.Snapshot().Actors.Single(a => a.ActorId == f.Lease.ActorId).CurrentHp;
    private static void Engage(Fixture f) => Require(f.World.TryDamage(f.Lease, f.Monster, 1, 10).Accepted, "Threat setup failed.");
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Expect<T>(Action run) where T : Exception
    { try { run(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
