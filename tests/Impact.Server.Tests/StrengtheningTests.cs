using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Impact.Server.Protocol;
using Microsoft.Data.Sqlite;

internal static class StrengtheningTests
{
    internal static async Task Run()
    {
        var fixture = new Fixture();
        await using var configuration = new StrengtheningConfiguration(fixture.Path, log: _ => { });
        fixture.Sql("UPDATE strengthening_levels SET success_basis_points=0,potential_gain=50,potential_threshold=100,gold_cost=3;");
        Require(configuration.Reload(), "Configuration edits did not advance revision.");
        var policy = configuration.Current;
        var store = fixture.Store(configuration, () => 9999);
        var profile = store.EnsureInitialGold(fixture.Account, fixture.Character.Id);
        Require(profile.ExtendedProperties[(ushort)1] == 10000000, "Initial local gold was not granted.");
        Require(store.EnsureInitialGold(fixture.Account, fixture.Character.Id).ExtendedProperties[(ushort)1] == 10000000,
            "Re-login duplicated initial gold.");
        var first = store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1);
        Require(first.Equipment is { StrengthLevel: 0, StrengthPotential: 50, BindFlags: 16 } &&
            first.Attempts == 1 && first.Promotions == 0 && first.GoldSpent == 3 && fixture.MaterialQuantity() == 99,
            "Failed attempt did not commit material, gold, binding and potential atomically.");
        var second = store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1);
        var pending = new PacketReader(InventoryPackets.SlotUpdate(new(1, 0, 2), first.Equipment, Fixture.Define));
        pending.Raw(8); pending.U32(); pending.U16(); pending.U16(); pending.String(); pending.Byte();
        Require(pending.Raw(7).SequenceEqual(new byte[] { 1, 0, 0, 0xC0, 0, 0, 0 }) &&
            pending.U32() == uint.MaxValue && pending.U16() == 1 && pending.U32() == 50,
            "Failed equipment potential was not encoded after the default optional fields.");
        pending.End();
        Require(second.Equipment is { StrengthLevel: 1, StrengthPotential: 0 } && second.Promotions == 1 &&
            Math.Abs(second.Equipment.StrengthMultiplier - 1.02f) < 0.00001f, "Potential guarantee did not promote and reset.");
        CheckWire(second);
        var persisted = fixture.Inventory.Get(fixture.Account, fixture.Character.Id);
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 1), 1));
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 101));
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1, 1));
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1, 11));
        Expect<InvalidDataException>(() => store.Strengthen(fixture.Account + 99, fixture.Character.Id, new(1, 2), new(0, 0), 1));
        Require(fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.SequenceEqual(persisted.Items),
            "Rejected strengthening changed inventory.");
        fixture.Sql("UPDATE strengthening_levels SET success_basis_points=10000,gold_cost=7; UPDATE strengthening_levels SET multiplier_basis_points=15000 WHERE target_level=2;");
        Require(configuration.Reload() && policy.Levels[2].SuccessBasisPoints == 0,
            "Hot reload mutated the previous immutable snapshot.");
        var success = store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1);
        Require(success.Equipment is { StrengthLevel: 2, StrengthMultiplier: 1.5f } && success.GoldSpent == 7,
            "New probability/cost/multiplier did not affect the next operation.");
        var batch = store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 100, 10);
        Require(batch.Attempts == 8 && batch.Promotions == 8 && batch.Equipment.StrengthLevel == 10 && batch.GoldSpent == 56,
            "Target batch continued past its target or charged unused attempts.");
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1));

        // A broken committed configuration never replaces the previous usable snapshot.
        fixture.Sql("DELETE FROM strengthening_levels WHERE target_level=30;");
        var revision = configuration.Current.Revision;
        Expect<InvalidDataException>(() => configuration.Reload());
        Require(configuration.Current.Revision == revision, "Invalid config replaced the last known good snapshot.");
        fixture.Sql("INSERT INTO strengthening_levels VALUES(30,100,50,1000,3000,16000); UPDATE strengthening_settings SET enabled=0;");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (configuration.Current.Enabled && DateTime.UtcNow < deadline) await Task.Delay(100);
        Require(!configuration.Current.Enabled, "Background two-second hot reload did not observe a committed edit.");
        Reject(() => store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1));
        fixture.Sql("UPDATE strengthening_settings SET enabled=1;");
        configuration.Reload();
        var guaranteed = store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 2), 1);
        Require(guaranteed.Equipment.StrengthLevel == 30 && guaranteed.Attempts == 1 && guaranteed.Promotions == 1,
            "Apprentice dedicated scroll did not perform one guaranteed upgrade.");
        fixture.Characters.Initialize();
        Require(fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.Single(i => i.InstanceId == guaranteed.Equipment.InstanceId)
            == guaranteed.Equipment, "Migration/reconnect lost strengthening instance state.");
        Require(fixture.Scalar("SELECT count(*) FROM strengthening_operations;") == 5, "Operation audit differs from committed operations.");

        // Rollback after a later draw fails must restore all earlier attempted steps.
        var rollback = new Fixture();
        await using var rollbackConfig = new StrengtheningConfiguration(rollback.Path, false);
        var calls = 0;
        var brokenRandom = rollback.Store(rollbackConfig, () => ++calls == 1 ? 9999 : 10000);
        brokenRandom.EnsureInitialGold(rollback.Account, rollback.Character.Id);
        var beforeRollback = rollback.Inventory.Get(rollback.Account, rollback.Character.Id);
        Expect<InvalidDataException>(() => brokenRandom.Strengthen(rollback.Account, rollback.Character.Id, new(1, 2), new(0, 0), 2));
        Require(rollback.Inventory.Get(rollback.Account, rollback.Character.Id).Items.SequenceEqual(beforeRollback.Items) &&
            rollback.Scalar("SELECT count(*) FROM strengthening_operations;") == 0,
            "Partial batch survived a transactional failure.");
        rollback.Sql("UPDATE strengthening_levels SET gold_cost=2147483647;");
        rollbackConfig.Reload();
        Reject(() => brokenRandom.Strengthen(rollback.Account, rollback.Character.Id, new(1, 2), new(0, 0), 1));
        Require(rollback.Inventory.Get(rollback.Account, rollback.Character.Id).Items.SequenceEqual(beforeRollback.Items),
            "Insufficient currency consumed a scroll.");
        await CheckConcurrency();
        await CheckConfigurationCommand();
        CheckMigration();
        await CheckCatalog();
        CheckCurrentCatalog();
        var countGear = new Fixture(countBased: true);
        var qualities = new ItemAttributeQuality(110, 111, 112, 113, 114, 115);
        var combos = new ItemQualityCombos(new(10, 110), new(20, 111), new(30, 112), new(40, 113));
        countGear.Sql($"UPDATE inventory_items SET quality_code=4,attribute_quality={qualities.Packed}," +
            $"quality_combo0={combos.Slot0.Packed},quality_combo1={combos.Slot1.Packed}," +
            $"quality_combo2={combos.Slot2.Packed},quality_combo3={combos.Slot3.Packed} WHERE template_id=900001;");
        await using var countConfig = new StrengtheningConfiguration(countGear.Path, false);
        var countStore = countGear.Store(countConfig, () => 0);
        countStore.EnsureInitialGold(countGear.Account, countGear.Character.Id);
        var qualityResult = countStore.Strengthen(countGear.Account, countGear.Character.Id, new(1, 2), new(0, 0), 1);
        Require(qualityResult.Equipment is { StrengthLevel: 1, QualityCode: 4 }
            && qualityResult.Equipment.AttributeQuality == qualities && qualityResult.Equipment.QualityCombos == combos
            && countGear.Inventory.Get(countGear.Account, countGear.Character.Id).Items.Single(i => i.TemplateId == 900001)
                == qualityResult.Equipment,
            "Count-based strengthening lost independent qualities/combinations or reconnect state.");
        countGear.Sql("UPDATE strengthening_levels SET success_basis_points=0 WHERE target_level=2;");
        countConfig.Reload();
        var qualityFailure = countGear.Store(countConfig, () => 9999)
            .Strengthen(countGear.Account, countGear.Character.Id, new(1, 2), new(0, 0), 1);
        Require(qualityFailure.Equipment is { StrengthLevel: 1, StrengthPotential: > 0, QualityCode: 4 }
            && qualityFailure.Equipment.AttributeQuality == qualities && qualityFailure.Equipment.QualityCombos == combos,
            "Failed strengthening/potential or forced binding replaced independent quality state.");
    }

    private static void CheckWire(StrengtheningResult result)
    {
        var reader = new PacketReader(InventoryPackets.SlotUpdate(new(1, 0, 2), result.Equipment, Fixture.Define));
        Require(reader.U16() == 17962 && reader.U16() == 1 && reader.U16() == 0 && reader.U16() == 2, "Wrong authority address.");
        reader.U32(); reader.U16(); reader.U16(); reader.String(); reader.Byte();
        Require(reader.Raw(7).SequenceEqual(new byte[] { 1, 0, 1, 0x48, 0, 0, 0 }), "Strength optional mask differs.");
        Require(reader.U32() == uint.MaxValue && reader.U32() == 2052 && reader.U32() == 0x64646464 && reader.U32() == 0x00006464 && reader.U16() == 1,
            "Packed strengthening level or percentage bytes differ.");
        reader.End();
        var slotPacket = InventoryPackets.SlotUpdate(new(1, 0, 2), result.Equipment, Fixture.Define);
        var initialization = new PacketReader(InventoryPackets.EquipmentState(new(
            [new(result.Equipment.ContainerId, 32, InventoryContainerKind.Equipment)], [result.Equipment]), Fixture.Define));
        Require(initialization.U16() == 4480 && initialization.Byte() == 2 && initialization.Byte() == 0
            && initialization.U32() == 4, "Reconnect equipment group/bitmap differs.");
        Require(initialization.Raw(slotPacket.Length - 8).AsSpan().SequenceEqual(slotPacket.AsSpan(8)),
            "SlotUpdate and reconnect use different strengthening instance encodings.");
        var reply = new PacketReader(StrengtheningPackets.Result(result));
        Require(reply.U16() == 28001 && reply.U16() == 7 && reply.U32() == 1 && reply.U16() == 1 && reply.U16() == 1,
            "Native processing result shape differs.");
        Require(reply.U16() == 0 && reply.U16() == 0 && reply.U16() == 0 && reply.U16() == 0, "Result reserved/potential fields differ.");
        reply.End();
        var body = new PacketWriter(64136).U16(7).U32(6).U16(0).U16(2).U16(0).U16(0).U16(2)
            .U16(65535).U16(65535).U16(65535).U16(65535).U16(1).U16(0).Build()[2..];
        var request = StrengtheningPackets.Parse(new(body));
        Require(StrengtheningPackets.Supported(request) && StrengtheningPackets.EquipmentAddress(request) == new InventoryAddress(1, 0, 2),
            "CTFS was confused with inventory kind or group/slot.");
        Expect<InvalidDataException>(() => StrengtheningPackets.Parse(new(body[..^1])));
        Require(!StrengtheningPackets.Supported(request with { EquipmentCtfs = 2 }) &&
            !StrengtheningPackets.Supported(request with { Pairs = [(0, 0), (65535, 65535)] }), "Unsupported context accepted.");
    }

    private static async Task CheckConcurrency()
    {
        var fixture = new Fixture();
        fixture.Sql("UPDATE inventory_items SET quantity=1 WHERE template_id=900002;");
        await using var config = new StrengtheningConfiguration(fixture.Path, false);
        var store = fixture.Store(config, () => 0);
        store.EnsureInitialGold(fixture.Account, fixture.Character.Id);
        async Task<bool> Try() => await Task.Run(() =>
        {
            try { store.Strengthen(fixture.Account, fixture.Character.Id, new(1, 2), new(0, 0), 1); return true; }
            catch (StrengtheningOperationException) { return false; }
        });
        Require((await Task.WhenAll(Try(), Try())).Count(ok => ok) == 1 &&
            fixture.Scalar("SELECT count(*) FROM strengthening_operations;") == 1, "Concurrent calls spent the last scroll twice.");
    }

    private static async Task CheckConfigurationCommand()
    {
        var fixture = new Fixture();
        var output = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            await StrengtheningConfigurationCommand.RunAsync(fixture.Path, ["level", "1", "200", "25", "500", "500", "12500"]);
            await using var config = new StrengtheningConfiguration(fixture.Path, false);
            Require(config.Current.Levels[1] is
            {
                SuccessBasisPoints: 200, PotentialGain: 25, PotentialThreshold: 500,
                GoldCost: 500, MultiplierBasisPoints: 12500
            }, "Operator command did not persist all rule fields.");
            var revision = config.Current.Revision;
            try
            {
                await StrengtheningConfigurationCommand.RunAsync(fixture.Path, ["level", "1", "10001", "25", "500", "500", "12500"]);
                throw new InvalidOperationException("Invalid operator probability committed.");
            }
            catch (SqliteException) { }
            Require(!config.Reload() && config.Current.Revision == revision, "Invalid operator edit advanced config revision.");
            await StrengtheningConfigurationCommand.RunAsync(fixture.Path, ["settings", "0", "20", "50", "1000"]);
            config.Reload();
            Require(!config.Current.Enabled && config.Current.MaximumLevel == 20 && config.Current.MaximumBatch == 50 &&
                config.Current.InitialGold == 1000, "Operator settings command lost policy fields.");
        }
        finally { Console.SetOut(output); }
    }

    private static void CheckMigration()
    {
        var fixture = new Fixture();
        var before = fixture.Inventory.Get(fixture.Account, fixture.Character.Id);
        fixture.Sql(MigrationTestSupport.DropModulesAfterVersion11Sql);
        fixture.Sql("""
            DROP TABLE strengthening_operations;
            DROP TABLE character_strengthening_initialization;
            DROP TABLE strengthening_settings;
            DROP TABLE strengthening_levels;
            DROP TABLE strengthening_config_revision;
            ALTER TABLE inventory_items DROP COLUMN strength_level;
            ALTER TABLE inventory_items DROP COLUMN strength_potential;
            ALTER TABLE inventory_items DROP COLUMN strength_multiplier;
            ALTER TABLE inventory_items DROP COLUMN quality_code;
            ALTER TABLE inventory_items DROP COLUMN attribute_quality;
            ALTER TABLE inventory_items DROP COLUMN quality_combo0;
            ALTER TABLE inventory_items DROP COLUMN quality_combo1;
            ALTER TABLE inventory_items DROP COLUMN quality_combo2;
            ALTER TABLE inventory_items DROP COLUMN quality_combo3;
            DROP TABLE character_hotbar_slots;
            DROP TABLE character_locations;
            PRAGMA user_version=7;
            """);
        // Simulate a fresh server process after constructing an old database layout.
        // Existing pooled handles still remember the schema8 columns just dropped above.
        SqliteConnection.ClearAllPools();
        fixture.Characters.Initialize();
        Require(fixture.Scalar("PRAGMA user_version;") == CharacterStore.SchemaVersion &&
            fixture.Inventory.Get(fixture.Account, fixture.Character.Id).Items.SequenceEqual(before.Items) &&
            fixture.Scalar("SELECT count(*) FROM strengthening_levels;") == 30,
            "Schema7 upgrade changed existing inventory or omitted policy defaults.");
        fixture.Sql("UPDATE strengthening_levels SET success_basis_points=2345 WHERE target_level=1;");
        fixture.Characters.Initialize();
        Require(fixture.Scalar("SELECT success_basis_points FROM strengthening_levels WHERE target_level=1;") == 2345,
            "Repeated initialization overwrote operator policy.");
    }

    private static Task CheckCatalog()
    {
        var root = Path.Combine("work", "tmp", "tests", "strength-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "reference.db");
        string[] Fields(int count, string id) { var f = Enumerable.Repeat("", count).ToArray(); f[0] = id; return f; }
        var ordinary = Fields(63, "700001"); ordinary[6] = "防具强化"; ordinary[9] = "8004"; ordinary[13] = "9";
        var overrideEffect = ordinary.ToArray(); overrideEffect[13] = "19";
        var apprentice = Fields(63, "700003"); apprentice[6] = "学徒武器"; apprentice[9] = "8038";
        apprentice[10] = "30"; apprentice[12] = "900001"; apprentice[13] = "900099";
        var potential = Fields(63, "700004"); potential[9] = "8007";
        var target = Fields(16, "900001"); target[1] = "Current armor";
        ClientResourceSource Source(string name, int columns, string[][] rows, int hash)
        {
            var bytes = Encoding.UTF8.GetBytes("V.1|" + columns + "|" + string.Join('|', rows.SelectMany(r => r)) + "|");
            return new(name, "data", "data/db/" + name, hash.ToString("x16"), ClientDatasetLoader.Hash(bytes),
                "utf-8-sig", null, bytes, ClientResourceDatasetLoader.Parse(name, "data", bytes));
        }
        var dataset = new ClientResourceDataset("strength-synthetic", new string('a', 64), new string('b', 64), "{}",
            [Source("C_StrengthEnchant.ini", 16, [target], 1),
                Source("C_Enchant.ini", 63, [ordinary, apprentice, potential], 2),
                Source("C_ItemMallEnchant.ini", 63, [overrideEffect], 3)], []);
        ClientResourceImporter.Publish(path, dataset);
        var hash = ClientDatasetLoader.Hash(File.ReadAllBytes(path));
        var resources = new ClientResourceCatalog(path, dataset.GameSha256, dataset.PackageIndexSha256);
        var catalog = new ClientStrengtheningCatalog(resources, Fixture.Define);
        Require(catalog.GetEquipment(900001)?.Kind == StrengthEquipmentKind.Armor && catalog.GetEquipment(999999) is null,
            "Catalog confused source IDs or accepted missing equipment.");
        Require(catalog.GetMaterial(900002) is { MaximumLevel: 19, EquipmentKind: StrengthEquipmentKind.Armor } &&
            catalog.GetMaterial(900004) is { GuaranteedLevel: 30, MinimumItemId: 900001, MaximumItemId: 900099 } &&
            catalog.GetMaterial(900005) is null, "Effect precedence, dedicated range or unsupported potential family differs.");
        Require(hash == ClientDatasetLoader.Hash(File.ReadAllBytes(path)), "Catalog modified the resource database.");
        return Task.CompletedTask;
    }

    private static void CheckCurrentCatalog()
    {
        var path = System.IO.Path.Combine("work", "runtime", "sqlite", "impact_client_18_0_1_58.db");
        if (!File.Exists(path)) return; // Local sample is intentionally not a repository dependency.
        var resources = new ClientResourceCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(path,
            "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2",
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"), resources);
        var catalog = new ClientStrengtheningCatalog(resources, items.GetItem);
        Require(catalog.GetEquipment(110177)?.Kind == StrengthEquipmentKind.Weapon &&
            catalog.GetEquipment(10067)?.Kind == StrengthEquipmentKind.Armor &&
            catalog.GetEquipment(10068)?.Kind == StrengthEquipmentKind.Armor,
            "Current sample's observed starter equipment was excluded from strengthening.");
        foreach (var id in new uint[] { 11027, 11028, 11664, 11665, 110290, 110291, 110292, 110293, 130015 })
            Require(catalog.GetMaterial(id) is not null, $"Current sample's verified strengthening material {id} was excluded.");
        Require(catalog.GetMaterial(130015) is { GuaranteedLevel: 30, MinimumItemId: 110177, MaximumItemId: 110200 },
            "Current apprentice dedicated material lost its native client ID range.");
    }

    internal sealed class Fixture
    {
        internal string Path { get; } = System.IO.Path.Combine("work", "tmp", "tests", "strength-" + Guid.NewGuid().ToString("N"), "business.db");
        internal CharacterStore Characters { get; }
        internal InventoryStore Inventory { get; }
        internal long Account { get; }
        internal Character Character { get; }
        internal Fixture(bool countBased = false)
        {
            Characters = new(Path); Characters.Initialize();
            Account = Characters.GetOrCreateLocalAccount("strength");
            Character = Characters.Create(Account, 0, "强化测试", 4, new byte[32]);
            new CharacterProgressStore(Path).GetOrCreate(Character);
            Inventory = new(Path, id => id == 900001 && countBased
                ? Define(id)! with { WireUsesDurability = false } : Define(id));
            Inventory.EnsureInitial(Account, Character.Id, "strength-test", [new(0, 30), new(1, 32, InventoryContainerKind.Equipment)],
                [new(1, 2, 900001, 1, Field58: countBased ? (ushort)1 : (ushort)0), new(0, 0, 900002, 100), new(0, 1, 900003, 10), new(0, 2, 900004, 1)]);
        }
        internal static ItemDefinition? Define(uint id) => id switch
        {
            900001 => new(id, 1, 100, 2, null, "Armor") { WireUsesDurability = true, ItemType = 2 },
            >= 900002 and <= 900005 => new(id, 9999, 0, null, null, "Material") { ItemType = 60, EffectIds = [700000 + id - 900001] },
            _ => null
        };
        internal StrengtheningStore Store(StrengtheningConfiguration config, Func<int> roll) => new(Path, Inventory,
            id => id == 900001 ? new(id, StrengthEquipmentKind.Armor) : null,
            id => id switch
            {
                900002 => new(id, StrengthMaterialKind.Ordinary, StrengthEquipmentKind.Armor, 0, 9),
                900003 => new(id, StrengthMaterialKind.Ordinary, StrengthEquipmentKind.Weapon, 0, 19),
                900004 => new(id, StrengthMaterialKind.Apprentice, StrengthEquipmentKind.Armor, 0, 29, 30, 900001, 900001),
                _ => null
            }, config, roll);
        internal int MaterialQuantity() => Inventory.Get(Account, Character.Id).Items.Single(i => i.TemplateId == 900002).Quantity;
        internal void Sql(string sql) { using var c = new SqliteConnection($"Data Source={Path}"); c.Open(); using var q = c.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }
        internal long Scalar(string sql) { using var c = new SqliteConnection($"Data Source={Path}"); c.Open(); using var q = c.CreateCommand(); q.CommandText = sql; return (long)q.ExecuteScalar()!; }
    }
    private static void Reject(Action action) => Expect<StrengtheningOperationException>(action);
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
