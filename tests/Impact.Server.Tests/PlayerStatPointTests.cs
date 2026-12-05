using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class PlayerStatPointTests
{
    internal static Task Run()
    {
        var resources = new ClientResourceCatalog("work/runtime/sqlite/impact_client_18_0_1_58.db",
            ClientPlayerAttributeCatalog.CurrentGameSha256, ClientPlayerAttributeCatalog.CurrentPackageIndexSha256);
        var growth = new ClientCharacterGrowthCatalog(resources);
        using var temporary = new SqliteTestDirectory("stat-points");
        var path = Path.Combine(temporary.Path, "business.db");
        var characters = new CharacterStore(path); characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("point-test");
        var character = characters.Create(account, 0, "属性点事务测试", 1 << 20, new byte[32]);
        var progress = new CharacterProgressStore(path); progress.GetOrCreate(character);
        var items = new ClientItemCatalog(new ClientDataCatalog(resources.DatabasePath,
            resources.GameSha256, resources.PackageIndexSha256), resources);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "point-fixture", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
            [new(1, 5, 110196, 1, Field58: 100)]);
        var equipment = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, new(resources));
        var adapter = new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem);
        var weapons = new PlayerWeaponResourceStore(path, new(resources, adapter));
        weapons.Recalculate(account, character.Id);
        var xp = new CharacterExperienceStore(growth, equipment, adapter);
        void SetLevel(ushort level)
        {
            using var db = new SqliteConnection($"Data Source={path};Pooling=False"); db.Open();
            using var tx = db.BeginTransaction(); xp.SetLevelInTransaction(db, tx, character.Id, level); tx.Commit();
        }
        SetLevel(4);
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var cmd = db.CreateCommand();
            cmd.CommandText = "UPDATE character_stat_points SET earned_attack=0,earned_defence=0,damage=0,critical=0,speed=0,hp=0,defence=0,dodge=0; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FuturePointField',73);";
            cmd.ExecuteNonQuery();
        }
        var store = new CharacterStatPointStore(path, growth, resources, weapons);
        var before = store.Reconcile(character);
        Require(before.StatPoints == new PlayerStatPoints(3, 0) && store.Reconcile(character).StatPoints == before.StatPoints,
            "Old level-four profile was not reconciled once into 3 attack/0 defence points.");
        void Commit(StatPointCommit proposed, Action commit) { proposed.Profile.StatPoints.Validate(); commit(); }
        var allocated = store.Allocate(character, 0, 3, 0, 0, Commit, null).Profile;
        Require(allocated.StatPoints.AttackRemaining == 0 && allocated.StatPoints.Damage == 3
            && allocated.DerivedField72 > before.DerivedField72, "Damage allocation did not enter the common equipment calculation.");
        Reject(() => store.Allocate(character, 0, 1, 0, 0, Commit, null));
        Reject(() => store.Allocate(character, 1, 1, 0, 0, Commit, null));
        Reject(() => store.Reset(character, 2, Commit, null));
        Require(store.Reconcile(character).StatPoints == allocated.StatPoints, "A rejected request spent points.");
        Require(weapons.Recalculate(account, character.Id).Profile.DerivedField72 == allocated.DerivedField72,
            "A second rebuild doubled point damage.");
        var combat = new ClientMainWeaponCatalog(resources, adapter);
        Require(combat.TryCreate(allocated, inventory.Get(account, character.Id), out var capability, out var combatReason),
            combatReason ?? "Allocated weapon combat capability was rejected.");
        Require(ClientMainWeaponCatalog.ComposeSkillAttacker(capability!).FinalMagicDamage == allocated.DerivedField72
            && capability!.AttackComposition!.DamagePointBasisPoints == 105,
            "The skill consumer lost the precompiled damage point contribution.");
        var money = new CharacterCurrencyStore(path); money.SetBalance(account, character.Id, 1, 9);
        Reject(() => store.Reset(character, 0, (_, _) => throw new InvalidDataException("scene-preflight"), null));
        Require(money.GetBalance(account, character.Id, 1) == 9 && progress.GetOrCreate(character).StatPoints.Damage == 3,
            "Preflight failure committed the debit or allocation reset.");
        money.SetBalance(account, character.Id, 1, 0); Reject(() => store.Reset(character, 0, Commit, null));
        money.SetBalance(account, character.Id, 1, 9);
        var reset = store.Reset(character, 0, Commit, null);
        Require(reset.GoldAfter == 8 && reset.Profile.StatPoints.AttackRemaining == 3
            && reset.Profile.DerivedField72 == before.DerivedField72, "Reset was not an atomic debit and complete point removal.");
        Require(store.Reset(character, 0, Commit, null).GoldAfter is null && money.GetBalance(account, character.Id, 1) == 8,
            "An empty reset charged twice.");
        var split = store.Allocate(character, 0, 1, 1, 1, Commit, null).Profile;
        Require(split.DerivedField32 > before.DerivedField32 && split.DerivedField80 > before.DerivedField80,
            "Critical/Speed point ratings were omitted.");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT json_extract(profile_json,'$.FuturePointField') FROM character_progress;";
            Require(Convert.ToInt64(cmd.ExecuteScalar()) == 73, "Point mutation replaced an unknown JSON field.");
        }
        SetLevel(10);
        var level10 = progress.GetOrCreate(character);
        Require(level10.StatPoints.EarnedAttack == 9 && level10.StatPoints.EarnedDefence == 1,
            "The first defence point did not arrive at level10.");
        var hp = store.Allocate(character, 1, 1, 0, 0, Commit, null).Profile;
        Require(hp.MaxHp > level10.MaxHp && hp.CurrentHp == level10.CurrentHp, "HP points healed during allocation.");
        store.Reset(character, 1, Commit, null);
        SetLevel(58);
        var base58 = progress.GetOrCreate(character);
        var defensive = store.Allocate(character, 1, 0, 1, 1, Commit, null).Profile;
        Require(defensive.DerivedField36 > base58.DerivedField36 && defensive.DerivedField40 > base58.DerivedField40,
            "Defence/Dodge allocations were omitted from compiled defensive attributes.");
        base58 = defensive;
        var threshold = growth.GetNormalExperienceRequired(58);
        var quarter = growth.ReconcileStatPoints(base58 with { Experience = (threshold + 3) / 4 });
        var half = growth.ReconcileStatPoints(base58 with { Experience = (threshold + 1) / 2 });
        Require(quarter.StatPoints.EarnedAttack == base58.StatPoints.EarnedAttack
            && quarter.StatPoints.EarnedDefence == base58.StatPoints.EarnedDefence + 1
            && half.StatPoints.EarnedAttack == base58.StatPoints.EarnedAttack + 1
            && half.StatPoints.EarnedDefence == base58.StatPoints.EarnedDefence + 2,
            "Separate quarter/half XP milestones did not use rowLevel+1.");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var tx = db.BeginTransaction();
            var reward = xp.ApplyRewardInTransaction(db, tx, character.Id, (threshold + 3) / 4); tx.Commit();
            Require(!reward.Advance.LeveledUp && reward.Profile.StatPoints == quarter.StatPoints,
                "A below-level experience reward did not persist the defence milestone.");
        }
        Require(store.Reconcile(character).StatPoints == quarter.StatPoints, "Reconnect duplicated an earned XP milestone.");
        SetLevel(100);
        var contribution = new ClientStatPointAttributeCatalog(resources).Get(progress.GetOrCreate(character) with
            { StatPoints = new(100, 100, Critical: 3, Speed: 3, Defence: 3, Dodge: 3) });
        Require(growth.GetDefinition(4).StatPointDemandDivisor == 10 && growth.GetDefinition(100).StatPointDemandDivisor == 9
            && contribution.Critical == 836 && contribution.Speed == 1003 && contribution.Defence == 669 && contribution.Dodge == 1170,
            "Current source demand divisor or unclamped point ratings were ignored.");
        Require(new PlayerStatPoints(110, 1, Damage: 99).Reconcile(3, 1, administrative: true).Damage == 0,
            "Administrative level decrease retained overspent allocation.");
        Reject(() => new PlayerStatPoints(110).Allocate(0, 100, 0, 0));
        Reject(() => growth.ReconcileStatPoints(base58 with { Experience = threshold }));
        var bytes = PlayerStatPointPackets.State(new(7, 2, 1, 2, 3), 0);
        Require(bytes.SequenceEqual(new byte[] { 38, 233, 0, 1, 0, 2, 0, 3, 0, 1, 0 }), "Native state side/WORD/signed-short encoding changed.");
        Require(PlayerStatPointPackets.ReadAllocation(new(new byte[] { 0, 1, 2, 3 })) == (0, 1, 2, 3), "Allocation request width changed.");
        Reject(() => PlayerStatPointPackets.ReadAllocation(new(new byte[] { 0, 1, 2 })));
        Reject(() => PlayerStatPointPackets.ReadAllocation(new(new byte[] { 0, 1, 2, 3, 4 })));
        Reject(() => PlayerStatPointPackets.ReadReset(new(new byte[] { 2 })));
        VerifyFieldMigration(resources, Path.Combine(temporary.Path, "level-reference.db"));
        temporary.Complete(); return Task.CompletedTask;
    }

    private static void VerifyFieldMigration(ClientResourceCatalog resources, string path)
    {
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open(); using var command = db.CreateCommand();
            command.CommandText = "ATTACH DATABASE $path AS reference;";
            command.Parameters.AddWithValue("$path", Path.GetFullPath(resources.DatabasePath));
            command.ExecuteNonQuery(); command.Parameters.Clear();
            command.CommandText = """
                CREATE TABLE dataset AS SELECT * FROM reference.dataset;
                CREATE TABLE source_tables AS SELECT * FROM reference.source_tables WHERE table_name='C_Level.ini';
                CREATE TABLE source_payloads AS SELECT * FROM reference.source_payloads WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE source_layouts AS SELECT * FROM reference.source_layouts WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE field_dictionary AS SELECT * FROM reference.field_dictionary WHERE source_id IN (SELECT id FROM source_tables);
                CREATE TABLE data_level AS SELECT * FROM reference.data_level;
                PRAGMA user_version=5;
                PRAGMA application_id=1213748036;
                """;
            command.ExecuteNonQuery();
            foreach (var column in new[] { 10, 11, 66 })
            {
                command.CommandText = "SELECT sql_column FROM field_dictionary WHERE source_table='C_Level.ini' AND source_column=$column;";
                command.Parameters.AddWithValue("$column", column);
                var old = (string)command.ExecuteScalar()!; command.Parameters.Clear();
                if (old != $"field_{column:000}")
                {
                    command.CommandText = $"ALTER TABLE data_level RENAME COLUMN \"{old}\" TO \"field_{column:000}\";";
                    command.ExecuteNonQuery();
                }
                command.CommandText = "UPDATE field_dictionary SET sql_column=$name,meaning_status='unverified',evidence=NULL WHERE source_table='C_Level.ini' AND source_column=$column;";
                command.Parameters.AddWithValue("$name", $"field_{column:000}"); command.Parameters.AddWithValue("$column", column);
                command.ExecuteNonQuery(); command.Parameters.Clear();
            }
        }
        string[] Rows() => new ClientResourceCatalog(path, resources.GameSha256, resources.PackageIndexSha256)
            .GetAll("C_Level.ini").Select(r => JsonSerializer.Serialize(new { r.Id, r.ClientId, r.ClientKey, r.SourceRow, r.Fields, r.RawText })).ToArray();
        var before = Rows();
        Require(ClientSemanticFieldNames.RefreshSources(path, resources.GameSha256, resources.PackageIndexSha256, ["C_Level.ini"]) == 3
            && before.SequenceEqual(Rows()), "Scoped point field migration changed original data or did not name all three columns.");
        Require(ClientSemanticFieldNames.RefreshSources(path, resources.GameSha256, resources.PackageIndexSha256, ["C_Level.ini"]) == 0,
            "Scoped point field migration was not idempotent.");
    }

    private static void Require(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
    private static void Reject(Action action)
    {
        try { action(); } catch (Exception e) when (e is InvalidDataException or OverflowException) { return; }
        throw new InvalidOperationException("Invalid point operation was accepted.");
    }
}
