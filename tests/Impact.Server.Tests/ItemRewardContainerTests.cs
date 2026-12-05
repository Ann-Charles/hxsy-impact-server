using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class ItemRewardContainerTests
{
    internal const string Canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
    internal const string Game = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2";
    internal const string Index = "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388";

    internal static async Task Run()
    {
        using var directory = new SqliteTestDirectory("item-container-tests");
        var resources = new ClientResourceCatalog(Canonical, Game, Index);
        var items = new ClientItemCatalog(new(Canonical, Game, Index), resources);
        var opPath = Path.Combine(directory.Path, "operational.db");
        var input = ClientFortuneBagCaptureLoader.Load("work/captures/20261007/official-initialization-222611-609", 2467, Game, Index);
        using (var db = new SqliteConnection($"Data Source={opPath};Pooling=False"))
        {
            db.Open(); using var sql = db.CreateCommand();
            sql.CommandText = "PRAGMA application_id=1213748036; PRAGMA user_version=5; CREATE TABLE dataset(singleton INTEGER PRIMARY KEY,game_sha256 TEXT,packageindex_sha256 TEXT); INSERT INTO dataset VALUES(1,$game,$index);";
            sql.Parameters.AddWithValue("$game", Game); sql.Parameters.AddWithValue("$index", Index); sql.ExecuteNonQuery();
        }
        // A read-only consumer can remain connected while a complete extension
        // is appended. The core row and native source provenance stay identical.
        using (var reader = new SqliteConnection($"Data Source={opPath};Mode=ReadOnly;Pooling=False"))
        {
            reader.Open();
            var imported = ClientFortuneBagResourceImporter.Append(opPath, Game, Index, input);
            Require(imported.Added == 1 && imported.Bags == 780 && imported.Entries == 8463, "Operational source counts differ.");
            var bytes = File.ReadAllBytes(opPath);
            Require(ClientFortuneBagResourceImporter.Append(opPath, Game, Index, input).Added == 0
                && bytes.SequenceEqual(File.ReadAllBytes(opPath)), "Additive publication is not byte-idempotent.");
            Reject<InvalidDataException>(() => ClientFortuneBagResourceImporter.Append(opPath, Game, Index,
                input with { Payload = input.Payload[..^1] }));
            Require(bytes.SequenceEqual(File.ReadAllBytes(opPath)), "Rejected source changed the extension.");
        }
        var fortune = new ClientFortuneBagCatalog(opPath, Game, Index);
        var catalog = new ClientItemUseCatalog(resources, fortune, items);
        var box = catalog.Plan(21599, ItemUseRequestKind.Batch).RewardContainer!;
        Require(box is { RequiresSelection: true, Source: "C_DropItem.ini" } && box.Rewards.Count == 19
            && box.Rewards.Count(r => r.Equipment!.Policy.QualityCode == 4) == 18
            && box.Rewards.Single(r => r.ItemId == 36369).Equipment!.Policy.QualityCode == 0,
            "Lv28 selector lost source rewards, quantity, or per-reward quality.");
        Require(catalog.Inspect(21599).Families == ItemUseFamily.OptionalRewardContainer, "Type104 was misclassified as random.");
        var random = catalog.Plan(61053, ItemUseRequestKind.Normal).RewardContainer!;
        Require(random is { RequiresSelection: false, Source: "S46230" } && random.Rewards.Count == 24
            && random.Rewards.All(r => r.Equipment!.Policy.QualityCode == 6), "Gold operational weapon box not qualified.");
        Require(!catalog.Plan(63306, ItemUseRequestKind.Batch).Supported, "Special group101 became an ordinary draw.");

        // Both Lv75 names, armor and accessories share the static capability;
        // source box quality must never replace the reward template quality.
        foreach (var id in new uint[] { 16489, 21598, 16491, 16493 })
        {
            var staticBox = catalog.Plan(id, ItemUseRequestKind.Normal).RewardContainer!;
            Require(staticBox is { RequiresSelection: false, Source: "C_DropItem.ini", Draw: not null }, $"Static equipment box {id} was denied.");
            using var f = new Fixture(directory.Path, items, catalog.Plan, id, 2, 2);
            f.Unchanged(() => f.Execute("11206,0"), ItemUseError.InvalidSelection);
            var result = f.Store.UseContainer(f.Account, f.Character.Id, new(0, 0), id, 2, 1000,
                staticBox, "", randomBelow: _ => 0, equipmentRandomBelow: _ => 0);
            var expected = staticBox.Rewards[0];
            Require(result.AwardedInstances == 2 && result.After.Items.Count == 2
                && result.After.Items.All(i => i.TemplateId == expected.ItemId && i.Quantity == 1
                    && i.QualityCode == expected.Equipment!.Policy.QualityCode && i.AttributeQuality is not null
                    && i.Field58 == (items.GetItem(i.TemplateId)!.WireUsesDurability ? i.Durability : 1))
                && result.After.Items.Select(i => i.InstanceId).Distinct().Count() == 2,
                $"Static box {id} did not create independent equipment using reward quality.");
        }
        using (var f = new Fixture(directory.Path, items, catalog.Plan, 16489, 2, 1))
            f.Unchanged(() => f.Store.UseContainer(f.Account, f.Character.Id, new(0, 0), 16489, 1, 1000,
                catalog.Plan(16489, ItemUseRequestKind.Normal).RewardContainer!, "", randomBelow: _ => 0), inventoryError: InventoryError.StackFull);
        using (var f = new Fixture(directory.Path, items, catalog.Plan, 16489, 1, 1))
        {
            var empty = f.Store.UseContainer(f.Account, f.Character.Id, new(0, 0), 16489, 1, 1000,
                catalog.Plan(16489, ItemUseRequestKind.Normal).RewardContainer!, "", randomBelow: range => range - 1);
            Require(empty.AwardedInstances == 0 && empty.After.Items.Count == 0,
                "Static native empty tail rerolled a reward or retained its consumed box.");
        }
        Require(CandidateWeightedRewards.Draw(new long[] { 5_000_000, 5_000_000 }, _ => 4_999_998) == 0
            && CandidateWeightedRewards.Draw(new long[] { 5_000_000, 5_000_000 }, _ => 4_999_999) == 1
            && CandidateWeightedRewards.Draw(new long[] { 5_000_000, 5_000_000 }, _ => 99_999_999) is null,
            "Static weighted selection lost strict native boundary or empty tail.");
        Require(!catalog.Plan(15390, ItemUseRequestKind.Normal).Supported,
            "An orange crafting box was admitted with ordinary generation.");

        using (var f = new Fixture(directory.Path, items, catalog.Plan, 21599, 1, 1))
        {
            foreach (var parameter in new[] { "", "11206", "11206$0", "11206,1", "1234,0", "11206,0,0", "-1,0" })
                f.Unchanged(() => f.Execute(parameter), ItemUseError.InvalidSelection);
            f.Unchanged(() => f.Store.Execute(f.Account, f.Character.Id, new(0, 0), 21600, 1, 1000,
                ItemUseRequestKind.Batch, parameter: $"{catalog.Plan(21600, ItemUseRequestKind.Batch).RewardContainer!.Rewards[0].ItemId},0"), ItemUseError.TemplateMismatch);
            var result = f.Execute("11206,0").Container!;
            var weapon = result.After.Items.Single();
            Require(result.AwardedInstances == 1 && weapon.TemplateId == 11206 && weapon.BindFlags == 4
                && weapon.Durability == 100 && weapon.Field58 == 100 && weapon.QualityCode == 4
                && weapon.AttributeQuality is { Attack: >= 110 and <= 120 } && weapon.QualityCombos is not null,
                "Selected weapon was not generated as an independent bound durable instance in the freed source slot.");
            f.Unchanged(() => f.Execute("11206,0"), ItemUseError.TemplateMismatch);
            var persisted = new InventoryStore(f.Path, items.GetItem).Get(f.Account, f.Character.Id).Items.Single();
            Require(persisted == weapon, "Reopening lost generated fields or consumed the source again.");
        }
        using (var f = new Fixture(directory.Path, items, catalog.Plan, 61053, 2, 1))
            f.Unchanged(() => f.Execute(""), inventoryError: InventoryError.StackFull);
        using (var f = new Fixture(directory.Path, items, catalog.Plan, 61053, 2, 2))
        {
            f.Unchanged(() => f.Execute("11206,0"), ItemUseError.InvalidSelection);
            var result = f.Store.UseContainer(f.Account, f.Character.Id, new(0, 0), 61053, 2, 1000, random, "",
                randomBelow: _ => 0, equipmentRandomBelow: _ => 0);
            Require(result.After.Items.Count == 2 && result.After.Items.All(i => i.Quantity == 1 && i.QualityCode == 6)
                && result.After.Items.Select(i => i.InstanceId).Distinct().Count() == 2,
                "Batch box use merged equipment, retained its source or rolled a box quality instead of the reward template.");
        }
        using (var f = new Fixture(directory.Path, items, catalog.Plan, 21599, 1, 2))
        {
            var before = JsonSerializer.Serialize(f.Snapshot());
            Reject<InvalidOperationException>(() => f.Store.UseContainer(f.Account, f.Character.Id, new(0, 0), 21599,
                1, 1000, box, "11206,0", equipmentRandomBelow: _ => throw new InvalidOperationException("Injected factory failure")));
            Require(JsonSerializer.Serialize(f.Snapshot()) == before, "Factory failure after deduction escaped rollback.");
            var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                try { f.Execute("11206,0"); return true; }
                catch (ItemUseOperationException e) when (e.Error == ItemUseError.TemplateMismatch) { return false; }
            })));
            Require(outcomes.Count(v => v) == 1 && f.Snapshot().Items.Count == 1, "Concurrent selection duplicated a reward.");
        }
        var drop = resources.GetByClientId("C_DropItem.ini", 21599).Single().Fields.ToArray();
        drop[9] = "11206$99";
        Require(ClientDropRewardCatalog.Read(drop, 21599).Normal[0].PropertyId == 99, "Composite property was silently discarded.");
        drop[9] = "11206$99$1";
        Reject<InvalidDataException>(() => ClientDropRewardCatalog.Read(drop, 21599));
        directory.Complete();
    }

    internal sealed class Fixture : IDisposable
    {
        internal string Path { get; }
        internal Character Character { get; }
        internal long Account { get; }
        internal CharacterProgressStore Progress { get; }
        internal InventoryStore Inventory { get; }
        internal ItemUseStore Store { get; }
        private readonly uint source;
        internal Fixture(string directory, ClientItemCatalog items, Func<uint, ItemUseRequestKind, ItemUsePlan> plan,
            uint source, int quantity, ushort capacity)
        {
            this.source = source;
            Path = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + ".db");
            var characters = new CharacterStore(Path); characters.Initialize();
            Account = characters.GetOrCreateLocalAccount("container-fixture");
            Character = characters.Create(Account, 0, "武器箱测试", 4, new byte[32]);
            Progress = new(Path); Progress.GetOrCreate(Character);
            Inventory = new(Path, items.GetItem);
            Inventory.EnsureInitial(Account, Character.Id, "Impact58ObservedClass4-v1", [new(0, capacity)],
                [new(0, 0, source, quantity, BindFlags: 4)]);
            Store = new(Path, Inventory, _ => null, plans: plan);
        }
        internal InventorySnapshot Snapshot() => Inventory.Get(Account, Character.Id);
        internal ItemUseExecutionResult Execute(string parameter) => Store.Execute(Account, Character.Id, new(0, 0), source,
            1, 1000, ItemUseRequestKind.Batch, parameter: parameter);
        internal void Unchanged(Action action, ItemUseError? error = null, InventoryError? inventoryError = null)
        {
            var before = JsonSerializer.Serialize(Snapshot());
            var rejected = false;
            try { action(); }
            catch (ItemUseOperationException e) when (e.Error == error) { rejected = true; }
            catch (InventoryOperationException e) when (e.Error == inventoryError) { rejected = true; }
            Require(rejected && before == JsonSerializer.Serialize(Snapshot()), "Rejection mutated source or reward state.");
        }
        public void Dispose() { }
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Reject<T>(Action action) where T : Exception
    { try { action(); } catch (T) { return; } throw new InvalidOperationException($"Expected {typeof(T).Name}."); }
}
