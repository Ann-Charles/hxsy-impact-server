using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class PlayerHealthCheckpointTests
{
    public static async Task Run()
    {
        using var f = new Fixture();
        var first = f.Create("HealthOne");
        var second = f.Create("HealthTwo");
        for (uint hp = 99; hp >= 70; hp--) first.Checkpoint.Observe(first.Actor with { CurrentHp = hp });
        second.Checkpoint.Observe(second.Actor with { CurrentHp = 80 });
        first.Checkpoint.Flush();
        Require(f.Store.FlushPendingHealth() == 0 && f.Store.SchedulePendingHealth(retiredOnly: false) == 0
            && f.Read(first.Character) == 100 && f.Read(second.Character) == 100,
            "An online flush or legacy periodic setting wrote live HP.");
        Require(f.Target.RuntimeHealth.TryRead(first.Character.Id, out var live) && live.CurrentHp == 70
            && f.Target.RuntimeHealth.IsTracked(first.Character.Id) && !f.Target.RuntimeHealth.CanWriteCurrentHp(first.Character.Id),
            "The database target did not retain the online authoritative HP and write fence.");
        Require(first.Checkpoint.BeginSave(first.Checkpoint.Capture()!) is null,
            "An online checkpoint obtained final-save authority.");
        Expect<InvalidDataException>(() => f.Store.OpenRuntimeHealth(first.Character.AccountId, first.Character.Id, 100));
        first.Checkpoint.Observe(first.Actor with { CurrentHp = 70 });
        Require(!first.Checkpoint.IsRetired && f.Read(first.Character) == 100,
            "A competing registration retired or saved an active incarnation.");
        using (var connection = BusinessDatabase.Open(f.Target))
        using (var transaction = connection.BeginTransaction())
        {
            CharacterProfilePersistence.Patch(connection, transaction, first.Character.Id,
                new Dictionary<string, object?> { [nameof(CharacterInitialProfile.CurrentHp)] = 99 });
            transaction.Commit();
        }
        Require(f.Read(first.Character) == 100 && f.Target.RuntimeHealth.TryRead(first.Character.Id, out live) && live.CurrentHp == 70,
            "A generic profile patch wrote or replaced tracked online HP.");

        first.Checkpoint.AcceptPersisted(65);
        Require(first.Checkpoint.IsDirty && f.Read(first.Character) == 100,
            "A gameplay publication falsely advanced the durable HP baseline.");
        first.Checkpoint.Retire(); first.Checkpoint.Flush();
        Require(f.Read(first.Character) == 65 && !f.Target.RuntimeHealth.IsTracked(first.Character.Id)
            && f.Read(second.Character) == 100 && second.Checkpoint.IsDirty,
            "Final retirement lost HP, leaked the registry entry or flushed another online role.");
        using (var db = f.Open())
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT json_extract(profile_json,'$.FutureField') FROM character_progress WHERE character_id=$c";
            command.Parameters.AddWithValue("$c", first.Character.Id);
            Require((string)command.ExecuteScalar()! == "preserve", "Final HP save overwrote unrelated profile data.");
        }

        // The database's old HP/cache can differ for an entire online session.
        // Retirement must save the final observation without those old checks.
        second.Checkpoint.Observe(second.Actor with { CurrentHp = 60, CombatCache = null });
        f.Write(second.Character, 12);
        second.Checkpoint.Retire(); second.Checkpoint.Flush();
        Require(f.Read(second.Character) == 60 && !second.Checkpoint.IsDirty,
            "The final HP save still required the stale stored HP or combat cache.");

        await VerifySceneCombatUnderDatabaseLock(f);
        VerifyUnknownCommitRecovery(f);
        var shutdown = f.Create("HealthShutdown");
        shutdown.Checkpoint.Observe(shutdown.Actor with { CurrentHp = 30 });
        f.Store.RetireAllRuntimeHealth();
        Require(f.Store.FlushPendingHealth() == 1 && f.Read(shutdown.Character) == 30
            && !f.Target.RuntimeHealth.IsTracked(shutdown.Character.Id), "Normal shutdown did not save and retire live HP.");
        await f.Store.StopHealthCheckpointsAsync();
        Console.WriteLine("HP ownership: online memory only; final scope; retired receipt recovery; exact incarnation; shutdown final save PASS.");
    }

    private static void VerifyUnknownCommitRecovery(Fixture f)
    {
        var player = f.Create("HealthReceipt");
        player.Checkpoint.Observe(player.Actor with { CurrentHp = 80 }); player.Checkpoint.Retire();
        f.Store.AfterHealthCheckpointCommit = () =>
        {
            f.Store.AfterHealthCheckpointCommit = null;
            throw new IOException("simulated final HP commit acknowledgement loss");
        };
        Expect<IOException>(player.Checkpoint.Flush);
        var frozen = player.Checkpoint.Capture()!;
        Require(f.Read(player.Character) == 80 && frozen.OperationId != Guid.Empty && frozen.Health.CurrentHp == 80
            && f.Target.RuntimeHealth.IsTracked(player.Character.Id), "Unknown final HP commit discarded its identity or tracking fence.");
        Expect<InvalidDataException>(() => player.Checkpoint.Observe(player.Actor with { CurrentHp = 65 }));
        var replacement = f.Store.OpenRuntimeHealth(player.Character.AccountId, player.Character.Id,
            f.Profile(player.Character) with { CurrentHp = 80 });
        Require(!player.Checkpoint.IsDirty && !replacement.IsDirty && f.Target.RuntimeHealth.IsTracked(player.Character.Id),
            "Unknown final commit was not resolved before admitting a new incarnation.");
        player.Checkpoint.Flush(); player.Checkpoint.Acknowledge(frozen);
        Require(f.Target.RuntimeHealth.IsTracked(player.Character.Id), "An old finalizer removed the replacement incarnation.");
        replacement.Observe(player.Actor with { CurrentHp = 45 });
        f.Write(player.Character, 45); // Equal HP alone is not an operation receipt.
        replacement.Retire(); replacement.Flush();
        using var db = f.Open(); using var command = db.CreateCommand();
        command.CommandText = "SELECT count(*) FROM character_health_checkpoint_receipts WHERE character_id=$c AND checkpoint_incarnation=$i";
        command.Parameters.AddWithValue("$c", player.Character.Id);
        command.Parameters.AddWithValue("$i", replacement.Incarnation.ToString("N"));
        Require(Convert.ToInt64(command.ExecuteScalar()) == 1 && f.Read(player.Character) == 45,
            "Equal stored HP was mistaken for this incarnation's committed operation without recording a receipt.");
    }

    private static async Task VerifySceneCombatUnderDatabaseLock(Fixture f)
    {
        var player = f.Create("HealthScene");
        var clock = new AutomaticCombatTestData.Clock();
        var world = new SharedSceneInstance(new("S002"), [AutomaticCombatTestData.Placement()],
            clock, combatRandom: new AutomaticCombatTestData.Draws());
        var authority = ScenePlayerCombatAuthority.BufferedRuntimeAttributes(player.Checkpoint.Observe,
            player.Checkpoint.Flush, player.Checkpoint.AcceptPersisted, player.Checkpoint.Retire);
        var lease = world.RegisterPlayer(checked((uint)player.Character.Id), player.Character.Id, new(0, 0), 100, 100,
            combatCache: player.Actor.CombatCache, combatAuthority: authority);
        var monster = world.Snapshot().Actors.Single(a => a.Kind == SceneActorKind.Biology).ActorId;
        Require(world.TryDamage(lease, monster, 1, 10).Accepted, "Buffered scene did not accept initial threat.");
        var start = world.DispatchOrdinaryCombat();
        Require(start.Started == 1,
            "Buffered scene did not reserve its automatic attack: " + string.Join(';', start.Faults.Select(fault => fault.Reason)));
        using (var locked = f.Open())
        using (var transaction = locked.BeginTransaction(deferred: false))
        {
            foreach (var step in new[] { 200, 100, 100 })
            {
                clock.Advance(TimeSpan.FromMilliseconds(step));
                Require(world.DispatchOrdinaryCombat().CommittedCuts == 1, "DB contention interrupted a memory combat cut.");
            }
            await Task.Run(player.Checkpoint.Flush).WaitAsync(TimeSpan.FromSeconds(2));
            Require(f.Store.FlushPendingHealth() == 0 && f.Store.SchedulePendingHealth() == 0
                && f.Read(player.Character) == 100 && world.Snapshot().Actors.Single(a => a.ActorId == lease.ActorId).CurrentHp == 89,
                "An online compatibility barrier reached SQL or discarded combat HP.");
            transaction.Rollback();
        }
        world.DetachPlayer(lease);
        player.Checkpoint.Flush();
        Require(f.Read(player.Character) == 89 && !f.Target.RuntimeHealth.IsTracked(player.Character.Id),
            "Scene retirement did not persist the last memory observation.");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", "hp-" + Guid.NewGuid().ToString("N"));
        private readonly CharacterStore characters;
        private readonly CharacterProgressStore progress;
        public string DatabasePath { get; }
        public BusinessDatabaseTarget Target { get; }
        public CharacterCombatStore Store { get; }
        private readonly long account;
        public Fixture()
        {
            Directory.CreateDirectory(directory); DatabasePath = Path.Combine(directory, "health.db"); Target = DatabasePath;
            characters = new(Target); characters.Initialize();
            account = characters.GetOrCreateLocalAccount("health-checkpoint"); progress = new(Target); Store = new(Target);
        }
        public (Character Character, SharedSceneActor Actor, PlayerHealthCheckpoint Checkpoint) Create(string name)
        {
            var character = characters.Create(account, characters.List(account).Count, name, 4, []);
            _ = progress.GetOrCreate(character);
            using var connection = Open(); using var command = connection.CreateCommand();
            command.CommandText = "UPDATE character_vitals SET current_hp=100,max_hp=100 WHERE character_id=$c; UPDATE character_progress SET profile_json=json_set(profile_json,'$.DerivedField36',0,'$.DerivedField40',0,'$.FutureField','preserve') WHERE character_id=$c";
            command.Parameters.AddWithValue("$c", character.Id); command.ExecuteNonQuery();
            var profile = progress.GetOrCreate(character);
            Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var cache), "Checkpoint cache fixture unavailable.");
            var actor = new SharedSceneActor(checked((uint)character.Id), SceneActorKind.Player, 0, 0, new(0, 0), 1, 100, 100, false,
                CombatCache: cache) { CommittedMaxHp = 100 };
            return (character, actor, Store.OpenRuntimeHealth(account, character.Id, profile));
        }
        public CharacterInitialProfile Profile(Character character) => progress.GetOrCreate(character);
        public uint Read(Character character)
        {
            using var connection = Open(); using var command = connection.CreateCommand();
            command.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=$c";
            command.Parameters.AddWithValue("$c", character.Id); return checked((uint)(long)command.ExecuteScalar()!);
        }
        public void Write(Character character, uint hp)
        {
            using var connection = Open(); using var command = connection.CreateCommand();
            command.CommandText = "UPDATE character_vitals SET current_hp=$hp WHERE character_id=$c";
            command.Parameters.AddWithValue("$c", character.Id); command.Parameters.AddWithValue("$hp", hp); command.ExecuteNonQuery();
        }
        public SqliteConnection Open()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, ForeignKeys = true }.ToString());
            connection.Open(); return connection;
        }
        public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
    private static void Expect<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
