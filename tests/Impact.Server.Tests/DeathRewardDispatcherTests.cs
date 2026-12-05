using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;

internal static class DeathRewardDispatcherTests
{
    internal static async Task Sqlite()
    {
        using var directory = new SqliteTestDirectory("death-dispatcher-tests");
        await Verify(Path.Combine(directory.Path, "business.db"));
        directory.Complete();
    }
    internal static async Task Postgres()
    {
        await PostgresRuntimeMigrationTests.WithEmptyTarget(Verify);
    }
    internal static async Task Verify(BusinessDatabaseTarget target)
    {
        const string source = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        const string packages = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";
        var resources = new ClientResourceCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages);
        var items = new ClientItemCatalog(new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages), resources);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var experience = new CharacterExperienceStore(new(resources), equipment, new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
        var characters = new CharacterStore(target); characters.Initialize();
        var fixtureId = Guid.NewGuid().ToString("N");
        var account = characters.GetOrCreateLocalAccount(DevelopmentDatabaseTestFixture.QualifyAccount("death-dispatcher-" + fixtureId));
        var character = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("死亡待测" + fixtureId[..8]), 4, new byte[32]);
        var progress = new CharacterProgressStore(target); progress.GetOrCreate(character);
        var inventory = new InventoryStore(target, id => id == 1234 ? new(id, 10, 0, null, false, "Synthetic stack") : items.GetItem(id));
        inventory.EnsureInitial(account, character.Id, "dispatcher", [new(0, 1), new(1, 18, InventoryContainerKind.Equipment)],
            [new(0, 0, 1234, 8, Field58: 1)]);
        using (var db = BusinessDatabase.Open(target)) using (var tx = db.BeginTransaction())
        { experience.ApplyRewardInTransaction(db, tx, character.Id, 500); tx.Commit(); }
        var before = progress.GetOrCreate(character);
        var store = new MonsterRewardStore(target, inventory, experience);
        var scene = new SharedSceneInstance(new("death-dispatcher", character.Id), []);
        var checkpoint = new CharacterCombatStore(target).OpenRuntimeHealth(account, character.Id, before);
        var authority = ScenePlayerCombatAuthority.BufferedRuntimeAttributes(checkpoint.Observe,
            () => throw new InvalidOperationException("Detached growth flushed HP under the scene gate."),
            _ => throw new InvalidOperationException("Detached growth acknowledged stale HP."), checkpoint.Retire);
        PlayerCombatCacheSnapshot.TryCreate(before, out var defense);
        PlayerOffensiveCacheSnapshot.TryCreate(before, out var offense);
        var lease = scene.RegisterPlayer((uint)character.Id, character.Id, new(0, 0), before.CurrentHp, before.MaxHp,
            combatCache: defense, offensiveCache: offense, attributeProfile: before, combatAuthority: authority);
        var directory = Path.GetFullPath(Path.Combine("work", "tmp", "death-rewards", Guid.NewGuid().ToString("N")));
        var entry = new MonsterRewardEntry(new(new(1, 0xC0000001, lease.ActorId), Guid.NewGuid(),
            new(0xC0000001, SceneActorKind.Biology, 1, 40323, new(0, 0), 1, 0, 10, true), TimeSpan.Zero,
            SceneBiologyDeathPhase.CorpseRetention, TimeSpan.Zero) { RewardOwnerCharacterId = character.Id },
            new(40323, 46, [new(1234, 5, 100_000_000, new(0, 0, 0, 0, 1234, 1, Field58: 1))], []));
        DeathRewardWork job;
        DeathRewardResult result;
        await using (var dispatcher = new DeathRewardDispatcher(target, inventory, store, null, directory, beforeJournalWrite: _ => throw new InvalidOperationException("New memory death wrote a journal.")))
        {
            job = dispatcher.Prepare(account, character.Id, lease.ActorId, scene.Key, [entry], []);
            using var db = target.IsPostgres ? BusinessDatabase.Open(target) : null;
            using var blocked = db?.BeginTransaction();
            blocked?.LockCharacter(character.Id);
            var settle = dispatcher.Submit(job);
            Require(!File.Exists(Path.Combine(directory, $"{job.Id:N}.json")), "New ordinary death created an intent journal.");
            if (target.IsPostgres)
            {
                await Task.Run(() =>
                {
                    Require(scene.MovePlayer(lease, new(1, 1)), "PG reward lock blocked scene movement.");
                    Require(scene.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _),
                        "Could not simulate a concurrent terminal combat HP change.");
                }).WaitAsync(TimeSpan.FromSeconds(2));
                Require(!settle.IsCompleted, "The reward bypassed its character asset lock.");
                blocked!.Rollback();
            }
            result = await settle.WaitAsync(TimeSpan.FromSeconds(10));
            Require(RawHp(target, character.Id) == before.CurrentHp,
                "Detached reward overwrote persistent HP or performed a level-up heal.");
            Require(result.Monsters!.Profile is { Level: 2, Experience: 3 }
                && result.Monsters.Settlements.Single().Receipt.Ground.Single().Item.Quantity == 5
                && result.Inventory.Items.Single().Quantity == 8, "XP growth or atomic full-bag fallback changed.");
            if (!target.IsPostgres)
                scene.TryCommitPlayerHealth(lease, actor => new ScenePersistedHealth<int>(0, 0, actor.MaxHp), out _);
            // The authority tracks live HP from the first registration; growth
            // does not flush or acknowledge it while the character is online.
            Require(scene.TryApplyCommittedGrowth(lease, _ => result.Monsters.Profile, out var dead, out _)
                && dead!.CurrentHp == 0 && checkpoint.IsDirty, "Delayed growth resurrected a dead player or erased dirty HP.");
            Require(!Directory.EnumerateFiles(directory, "*.json").Any(), "A committed intent was not retired.");
        }
        // Simulate restart between Commit and local journal deletion. Recovery
        // must read receipts and use absolute assets, with the original rolls.
        File.WriteAllBytes(Path.Combine(directory, $"{job.Id:N}.json"), JsonSerializer.SerializeToUtf8Bytes(job));
        await using (var recovered = new DeathRewardDispatcher(target, inventory, store, null, directory))
            await recovered.RecoverAsync();
        Require(progress.GetOrCreate(character).Experience == 3 && inventory.Get(account, character.Id).Items.Single().Quantity == 8
            && store.ReadGround(scene.Key, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Count == 1,
            "Restart replay granted XP/items/ground twice.");
        scene.DetachPlayer(lease);
        checkpoint.Flush();
        Require(RawHp(target, character.Id) == 0, "Latest dead HP was not recoverable after growth changed MaxHp.");
        // A second terminal source must survive independently while PG is still
        // saving the first. Claimed raw sources cannot be composed twice.
        var catalog = new ClientMonsterRewardCatalog(resources, items.GetItem,
            new ClientDataCatalog(source, PlayerCombatCacheSnapshot.ClientSha256, packages));
        var firstDeath = entry.Death with { Incarnation = Guid.NewGuid(), Death = entry.Death.Death with { Sequence = 2 } };
        var secondDeath = entry.Death with { Incarnation = Guid.NewGuid(), Death = entry.Death.Death with { Sequence = 3 } };
        await using (var inbox = new DeathRewardDispatcher(target, inventory, store, null, directory, catalog,
            beforeJournalWrite: _ => throw new InvalidOperationException("Memory staging invoked the journal writer.")))
        {
            inbox.BindOwner(account, character.Id, lease, scene.Key);
            using var db = target.IsPostgres ? BusinessDatabase.Open(target) : null;
            using var held = db?.BeginTransaction(); held?.LockCharacter(character.Id);
            inbox.StageSceneDeaths(scene.Key, new(TimeSpan.FromSeconds(1), 1, []) { BiologyDeaths = [firstDeath] }, 500);
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => inbox.StageSceneDeaths(scene.Key,
                new(TimeSpan.FromSeconds(1), 1, []) { BiologyDeaths = [firstDeath] }, 500)))).WaitAsync(TimeSpan.FromSeconds(5));
            var firstJob = inbox.ComposeStaged(character.Id, scene.Key, SceneKnownEnchantState.KnownEmpty, false)!;
            Require(firstJob.PendingMonsters.Length == 1, "Observers duplicated a memory death source.");
            var save = inbox.Submit(firstJob);
            inbox.StageSceneDeaths(scene.Key, new(TimeSpan.FromSeconds(1), 2, []) { BiologyDeaths = [firstDeath, secondDeath] }, 500);
            var next = inbox.ComposeStaged(character.Id, scene.Key, SceneKnownEnchantState.KnownEmpty, false)!;
            Require(next.PendingMonsters.Select(d => d.Incarnation).SequenceEqual([secondDeath.Incarnation]),
                "Unfinished source was re-composed or a later death disappeared while PG was blocked.");
            held?.Rollback(); await save.WaitAsync(TimeSpan.FromSeconds(10));
            Require(!Directory.EnumerateFiles(directory, "*.json").Any() && inbox.HasStaged(character.Id, scene.Key),
                "An unscheduled memory death disappeared or wrote a journal.");
        }
        await using (var restarted = new DeathRewardDispatcher(target, inventory, store, null, directory, catalog))
            await restarted.RecoverAsync();
        Require(progress.GetOrCreate(character).Experience == 95 && progress.GetOrCreate(character).CurrentHp == 0,
            "Normal disposal lost/repeated an admitted memory death grant.");
        Console.WriteLine($"VERIFIED {(target.IsPostgres ? "PG" : "SQLite")}: detached growth, journal-free ordinary admission, full-bag fallback, legacy replay, live death preservation and HP checkpoint.");
    }
    private static uint RawHp(BusinessDatabaseTarget target, long character)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", character); return checked((uint)Convert.ToInt64(command.ExecuteScalar()));
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
