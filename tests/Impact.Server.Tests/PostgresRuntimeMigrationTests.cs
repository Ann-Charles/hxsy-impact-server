using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Domain.Quests;
using Impact.Server.Persistence;
using Impact.Server.Persistence.Postgres;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;
using Npgsql;

internal static class PostgresRuntimeMigrationTests
{
    internal static async Task WithEmptyTarget(Func<BusinessDatabaseTarget, Task> action)
    {
        await using var fixture = await DevelopmentDatabaseTestFixture.CreateAsync("pg-regression");
        using var scope = fixture.Enter();
        await action(fixture.Target);
    }

    internal static async Task MigrationAndStores()
    {
        await WithEmptyTarget(async target =>
        {
            PostgresRuntimeSchema.RequireReady(target);
            var characters = new CharacterStore(target); characters.Initialize();
            var accounts = new LocalAccountStore(target);
            var registered = accounts.Register(DevelopmentDatabaseTestFixture.QualifyAccount("PGSynthetic"), "SyntheticPassword1");
            Require(registered.Status == AccountRegistrationStatus.Success && registered.AccountId > 0,
                "Migrated authentication identity sequence differs.");
            var account = registered.AccountId!.Value;
            Require(accounts.Authenticate(DevelopmentDatabaseTestFixture.QualifyAccount("PGSynthetic"), "SyntheticPassword1").AccountId == account
                && accounts.Register(DevelopmentDatabaseTestFixture.QualifyAccount("PGSynthetic"), "SyntheticPassword1").Status == AccountRegistrationStatus.DuplicateAccount,
                "PG password verification or duplicate isolation differs.");
            var first = characters.Create(account, 0, DevelopmentDatabaseTestFixture.Qualify("PgRuntimeOne"), 4, [1, 2, 3]);
            var second = characters.Create(account, 1, DevelopmentDatabaseTestFixture.Qualify("PgRuntimeTwo"), 4, []);
            Require(first.Id > 0 && characters.List(account).Count == 2 && characters.NameExists(first.Name),
                "Character identity or bytea appearance differs.");
            var progress = new CharacterProgressStore(target); var profile = progress.GetOrCreate(first);
            progress.GetOrCreate(second);
            ItemDefinition? Define(uint id) => id == 1001 ? new(id, 999, 0, null, null, "Synthetic potion/key") : null;
            var inventory = new InventoryStore(target, Define);
            inventory.EnsureInitial(account, first.Id, "pg", [new(0, 8)], [new(0, 0, 1001, 40)]);
            inventory.EnsureInitial(account, second.Id, "pg", [new(0, 8)], [new(0, 0, 1001, 1)]);
            inventory.Move(account, first.Id, new(0, 0), new(0, 1), 10);
            inventory.Move(account, first.Id, new(0, 1), new(0, 0));
            var currency = new CharacterCurrencyStore(target); currency.SetBalance(account, first.Id, 7, 400);
            var success = 0; var rejected = 0;
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                for (var index = 0; index < 10; index++)
                {
                    try
                    {
                        using var db = BusinessDatabase.Open(target); using var tx = db.BeginTransaction();
                        BusinessDatabase.RequireOwner(db, tx, account, first.Id);
                        CharacterCurrencyStore.Debit(db, tx, first.Id, 7, 10);
                        InventoryConsumptionStore.ConsumeByTemplate(db, tx, first.Id, 1001, 1, new HashSet<ushort> { 0 });
                        tx.Commit(); Interlocked.Increment(ref success);
                    }
                    catch (InvalidDataException) { Interlocked.Increment(ref rejected); }
                }
            })));
            Require(success == 40 && rejected == 40 && currency.GetBalance(account, first.Id, 7) == 0
                && inventory.Get(account, first.Id).Items.Count == 0, "Live PG Store assets overspent or lost quantities.");
            currency.SetBalance(account, first.Id, 7, ulong.MaxValue);
            Require(currency.GetBalance(account, first.Id, 7) == ulong.MaxValue, "Live currency width differs.");
            using (var db = BusinessDatabase.Open(target))
            using (var tx = db.BeginTransaction())
            {
                BusinessDatabase.RequireOwner(db, tx, account, first.Id);
                CharacterCurrencyStore.Debit(db, tx, first.Id, 7, 1);
                try { InventoryConsumptionStore.ConsumeByTemplate(db, tx, first.Id, 1001, 1, new HashSet<ushort> { 0 }); }
                catch (InvalidDataException) { }
                // No commit: both mutations must roll back together.
            }
            Require(currency.GetBalance(account, first.Id, 7) == ulong.MaxValue, "Partial asset failure committed debit.");
            var hotbar = new HotbarStore(target); hotbar.Save(account, first.Id, new(0, 1, ulong.MaxValue));
            Require(hotbar.Get(account, first.Id)[0][1] == ulong.MaxValue, "Hotbar bytea width differs.");
            var location = new CharacterLocationStore(target); var saved = new CharacterLocation(2, "S002", 0, new(1.25f, 2.5f), 1000);
            Require(location.Save(account, first.Id, saved) && location.Get(account, first.Id) == saved, "Location roundtrip differs.");
            using (var db = BusinessDatabase.Open(target))
            using (var command = db.CreateCommand())
            {
                command.CommandText = "UPDATE character_progress SET profile_json=profile_json || '{\"FutureField\":\"preserve\"}'::jsonb WHERE character_id=@id; UPDATE character_vitals SET current_hp=100 WHERE character_id=@id;";
                command.Parameters.AddWithValue("@id", first.Id); command.ExecuteNonQuery();
            }
            new CharacterCombatStore(target).CommitDamage(account, first.Id, 100, profile.MaxHp, 50);
            var use = new ItemUseStore(target, inventory, id => id == 1001 ? new(id, 0, 0, 1, 1000, [new(35001, 10, 2, 100)]) : null);
            using (var db = BusinessDatabase.Open(target))
            using (var tx = db.BeginTransaction())
            { BusinessDatabase.RequireOwner(db, tx, account, first.Id); inventory.AddItems(db, tx, first.Id, 1001, 3); tx.Commit(); }
            var used = use.Use(account, first.Id, new(0, 0), 1001, 1, 2000);
            Require(used.RecoveryCount == 1 && use.Advance(account, first.Id, 2300).ProcessedTicks == 2,
                "Recovery/Buff durable lifecycle differs.");
            Require(progress.GetOrCreate(first).CurrentHp == 70, "HP mutation differs.");
            var gm = new GmManagementStore(target);
            Require(gm.Accounts(DevelopmentDatabaseTestFixture.QualifyAccount("PGSynthetic")).Total == 1
                && gm.Characters(accountId: account).Total == 2 && gm.Characters().Total >= 2
                && gm.Character(first.Id)!.Profile!.CurrentHp == 70, "GM read-only projection/filter differs.");
            await using var config = new ServerRuntimeConfiguration(target, startPolling: false);
            var before = config.Current;
            var next = config.Update(new(before.Revision, before.Runtime, "PG trigger and revision fixture"));
            Require(next.Revision > before.Revision, "PG policy trigger failed.");
            var native = new EidolonStore(target, inventory, id => id == 2 ? new(id, "Synthetic", "Synthetic") : null,
                id => id == 1001 ? new(id, 2, 1, 0) : null, _ => null);
            var acquired = native.Acquire(account, second.Id, new(0, 0), 1001, 2400);
            Require(acquired.State.Owned.Count == 1 && native.SetTeam(account, second.Id, 0, 2, 2400).Team.Count == 1,
                "Account-shared source transactions differ.");
            var summon = native.Summon(account, second.Id, 0, Guid.NewGuid(), 2400);
            Require(summon.Active.Count == 1, "Native PG summon lease differs.");
            await VerifyQuestAndCheckpoint(target, account, characters, inventory);
            await VerifyMall(target, account, first, second, inventory);
            using var checkDb = BusinessDatabase.Open(target); using var check = checkDb.CreateCommand();
            check.CommandText = "SELECT profile_json->>'FutureField' FROM character_progress WHERE character_id=@id;";
            check.Parameters.AddWithValue("@id", first.Id);
            Require((string?)check.ExecuteScalar() == "preserve", "Native HP patch erased future fields.");
            Console.WriteLine("PG current development schema/store semantics verified; historical PG rebuild/import and reverse export are intentionally not executed.");
        });
    }

    private static async Task VerifyQuestAndCheckpoint(BusinessDatabaseTarget target, long account, CharacterStore characters, InventoryStore inventory)
    {
        var character = characters.Create(account, 2, DevelopmentDatabaseTestFixture.Qualify("PgQuestHealth"), 4, []);
        var progress = new CharacterProgressStore(target); var profile = progress.GetOrCreate(character);
        inventory.EnsureInitial(account, character.Id, "pg-quest", [new(0, 3)], []);
        var fields = Enumerable.Repeat("", 30).ToArray(); fields[0] = "4000000000"; fields[2] = "PG synthetic native quest";
        fields[11] = "#:If_CharLevel 1 1"; fields[14] = "#:AcceptInventoryItem 1001 9 2";
        fields[15] = "#:ItemCollect 1001 2 0 0 0"; fields[19] = "#:RewardGold 1 10:RewardItem 1001 1";
        var definition = QuestDefinition.Parse(fields);
        var native = new NativeQuestStore(target, id => id == definition.Id ? definition : null,
            QuestTransactionalEffects.ForInventoryRewards(inventory));
        Require(native.Execute(account, character.Id, definition.Id, QuestOperation.Accept).Progress?.Status == QuestStatus.Ready,
            "PG native acceptance did not include grants/goals in one transaction.");
        var deliveries = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            native.Execute(account, character.Id, definition.Id, QuestOperation.TurnIn))));
        Require(deliveries.Count(r => r.Planning.Success) == 1 && new CharacterCurrencyStore(target).GetBalance(account, character.Id, 1) == 10
            && inventory.Get(account, character.Id).Items.Single().Quantity == 1, "Native PG quest duplicated completion or lost recycling.");
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        using (var normalize = db.CreateCommand())
        {
            BusinessDatabase.RequireOwner(db, tx, account, character.Id);
            normalize.Transaction = tx;
            normalize.CommandText = "UPDATE character_vitals SET current_hp=100,max_hp=100 WHERE character_id=@id;";
            normalize.Parameters.AddWithValue("@id", character.Id); normalize.ExecuteNonQuery(); tx.Commit();
        }
        profile = progress.GetOrCreate(character);
        var combat = new CharacterCombatStore(target);
        Require(PlayerCombatCacheSnapshot.TryCreate(profile, out var cache), "PG HP fixture cache unavailable.");
        var actor = new SharedSceneActor(checked((uint)character.Id), SceneActorKind.Player, 0, 0, new(0, 0), 1,
            profile.CurrentHp, profile.MaxHp, false, CombatCache: cache) { CommittedMaxHp = profile.MaxHp };
        var health = combat.OpenRuntimeHealth(account, character.Id, profile);
        for (var count = 1u; count <= 10; count++) health.Observe(actor with { CurrentHp = profile.CurrentHp - count });
        Require(RawHp(target, character.Id) == profile.CurrentHp, "PG health observations wrote through synchronously.");
        Require(combat.FlushPendingHealth() == 0 && RawHp(target, character.Id) == profile.CurrentHp,
            "Online PG health flush persisted an active owner.");
        health.Observe(actor with { CurrentHp = profile.CurrentHp - 20 }); health.Retire();
        combat.FlushRuntimeHealth(account, character.Id);
        Require(RawHp(target, character.Id) == profile.CurrentHp - 20, "PG retired HP barrier failed.");
        // Real current resource algorithms exercise native JSONB save/rebuild with no individual-ID override.
        var path = Path.Combine(Directory.GetCurrentDirectory(), "work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        var resources = new ClientResourceCatalog(path, ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, inventory.GetDefinition, new ClientMainWeaponCatalog(resources));
        var experience = new CharacterExperienceStore(new ClientCharacterGrowthCatalog(resources), equipment);
        using (var db = BusinessDatabase.Open(target))
        using (var tx = db.BeginTransaction())
        {
            BusinessDatabase.RequireOwner(db, tx, account, character.Id);
            var receipt = experience.ApplyRewardInTransaction(db, tx, character.Id, 1);
            Require(receipt.Profile.Experience == profile.Experience + 1, "PG common experience save failed.");
            tx.Commit();
        }
        var road = new CharacterAdventureRoadStore(target, new ClientAdventureRoadCatalog(resources, new ClientParameterCatalog(resources)));
        Require(road.Reconcile(character).Profile.ClassMask == 4, "PG road snapshot failed.");
    }

    private static async Task VerifyMall(BusinessDatabaseTarget target, long account, Character first, Character second, InventoryStore inventory)
    {
        var mall = new ItemMallStore(target, inventory, new ItemMallCatalog(2, [new(101, 1, 1001, 1, 10)]), 100);
        var request = new ItemMallPurchaseRequest(101, 1, 1, 2);
        var purchases = await Task.WhenAll(Enumerable.Range(0, 20).Select(index => Task.Run(() =>
            mall.Purchase(account, index % 2 == 0 ? first.Id : second.Id, request))));
        Require(purchases.Count(p => p.Status == 0) == 10 && mall.GetBalance(account).Primary == 0 && mall.Pending(account).Count == 10,
            "Different characters overspent shared PG wallet.");
        var delivery = mall.Pending(account).First();
        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(() =>
            mall.Claim(account, index % 2 == 0 ? first.Id : second.Id, delivery.Id))));
        Require(claims.Count(c => c.Status == 0) == 1 && mall.Pending(account).Count == 9,
            "Cross-character PG claim duplicated a committed order.");
        var management = new ItemMallManagementStore(DevelopmentDatabaseTestFixture.CompanionMall(target));
        var snapshot = management.Snapshot();
        Require(snapshot.Revision > 0 && snapshot.Products.All(row => row.Product.TemplateId > 0),
            "Selected development mall catalog is not readable.");
    }
    private static uint RawHp(BusinessDatabaseTarget target, long character)
    {
        using var db = BusinessDatabase.Open(target, readOnly: true); using var command = db.CreateCommand();
        command.CommandText = "SELECT current_hp FROM character_vitals WHERE character_id=@id;";
        command.Parameters.AddWithValue("@id", character); return checked((uint)Convert.ToInt64(command.ExecuteScalar()));
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
