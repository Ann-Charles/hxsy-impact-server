using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Impact.Server.Persistence.ClientData;
using Microsoft.Data.Sqlite;

internal static class WeaponBaselinePersistenceTests
{
    internal static Task Run()
    {
        var canonical = "work/runtime/sqlite/impact_client_18_0_1_58.db";
        if (!File.Exists(canonical)) return Task.CompletedTask;
        var resources = new ClientResourceCatalog(canonical, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388");
        var items = new ClientItemCatalog(new ClientDataCatalog(canonical, PlayerCombatCacheSnapshot.ClientSha256,
            "0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388"), resources);
        using var directory = new SqliteTestDirectory("weapon-baseline");
        var path = Path.Combine(directory.Path, "business.db");
        var characters = new CharacterStore(path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount("weapon-baseline-test");
        var character = characters.Create(account, 0, "武器基线保存测试", 8, new byte[32]);
        new CharacterProgressStore(path).GetOrCreate(character);
        var inventory = new InventoryStore(path, items.GetItem);
        inventory.EnsureInitial(account, character.Id, "weapon-baseline-fixture",
            [new(0, 4), new(1, 32, InventoryContainerKind.Equipment)], [new(0, 0, 10003, 1)]);
        inventory.Move(account, character.Id, new(0, 0), new(1, 5));
        Execute(path, "UPDATE inventory_items SET durability=2; UPDATE character_progress SET profile_json=json_set(profile_json,'$.FutureWeaponField',73); INSERT OR REPLACE INTO character_currency_balances SELECT character_id,0,1,23,0 FROM character_progress;");

        // This explicit synthetic core tests the persistence contract only.
        // It is not a provider for a real account or an official class8 formula.
        var baseline = new PlayerEquipmentAttributeBaseline(8, 1, new(190, 4, 4, 341, 20, 49), 190,
            100, 0, 100, 20, CharacterInitialProfile.Create(8).Provenance,
            "Explicit isolated class8 test core; not an official or live gameplay baseline");
        ClientMainWeaponCatalog Catalog() => new(resources,
            new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem, _ => baseline));
        var store = new PlayerWeaponResourceStore(path, Catalog(), 100);
        var first = store.Recalculate(account, character.Id);
        Require(first.AttributesChanged && first.Profile.EquipmentAttributeBaseline == baseline &&
            first.Capability is { ActionId: 1420, EffectiveBaseRange: 25 },
            "An explicit non-axe core did not reach the source family/range or captured metadata.");
        var reopened = new PlayerWeaponResourceStore(path, Catalog(), 100);
        var current = reopened.Recalculate(account, character.Id);
        Require(!current.AttributesChanged && current.Profile.EquipmentAttributeBaseline == baseline &&
            PlayerOffensiveCacheSnapshot.TryCreate(current.Profile, out var offense) &&
            PlayerCombatCacheSnapshot.TryCreate(current.Profile, out _) && offense == current.Capability!.SourceCache,
            "A reopened weapon store lost its persisted baseline/cache qualification.");
        var permanentRates = current.Profile.DerivedAttributePercentages
            ?? throw new InvalidOperationException("A qualified equipment projection omitted its six-axis rate snapshot.");
        Require(ReadRates(path) == permanentRates,
            "The weapon store returned rates only in memory instead of persisting the complete profile.");

        // All axes change by less than one rounded stat point. Final numeric
        // caches alone cannot identify this different active-effect snapshot.
        var tinyActiveRates = new WeaponAttributePercentages(0.001f, 0.001f, 0.001f, 0.001f, 0.001f, 0.001f);
        var expectedRates = new WeaponAttributePercentages(permanentRates.Attack + tinyActiveRates.Attack,
            permanentRates.Critical + tinyActiveRates.Critical, permanentRates.Speed + tinyActiveRates.Speed,
            permanentRates.MaxHp + tinyActiveRates.MaxHp, permanentRates.Defence + tinyActiveRates.Defence,
            permanentRates.Dodge + tinyActiveRates.Dodge);
        var changedRates = reopened.Recalculate(account, character.Id, tinyActiveRates);
        Require(changedRates.AttributesChanged && changedRates.Profile.DerivedAttributePercentages == expectedRates &&
            changedRates.Capability!.SourceCache == current.Capability!.SourceCache &&
            PlayerCombatCacheSnapshot.TryCreate(current.Profile, out var oldDefense) &&
            PlayerCombatCacheSnapshot.TryCreate(changedRates.Profile, out var newDefense) && oldDefense == newDefense,
            "An unchanged final cache hid a changed six-axis equipment/effect rate snapshot.");
        reopened = new PlayerWeaponResourceStore(path, Catalog(), 100);
        var repeatedRates = reopened.Recalculate(account, character.Id, tinyActiveRates);
        Require(!repeatedRates.AttributesChanged && ReadRates(path) == expectedRates &&
            repeatedRates.Profile.DerivedAttributePercentages == expectedRates,
            "Reopening lost active rates or repeated composition accumulated them.");
        reopened.ValidateOrdinary(account, character.Id, repeatedRates.Capability!, tinyActiveRates);
        try
        {
            reopened.ValidateOrdinary(account, character.Id, current.Capability!);
            throw new InvalidOperationException("Identical final stats accepted a stale rate snapshot.");
        }
        catch (InvalidDataException) { }
        var staleRandom = new CountingRandom();
        try
        {
            reopened.CommitOrdinary(account, character.Id, current.Capability!, staleRandom);
            throw new InvalidOperationException("A stale rate snapshot reached durability commit.");
        }
        catch (InvalidDataException)
        {
            Require(staleRandom.Calls == 0 && inventory.Get(account, character.Id).Items.Single().Durability == 2 &&
                ReadRates(path) == expectedRates,
                "Rejected stale rates consumed randomness, changed wear or rewrote the qualified rate snapshot.");
        }

        // An old JSON profile lacks the field. Only a qualified rebuild may
        // replace that null with explicit permanent rates, clearing old active rates.
        Execute(path, "UPDATE character_progress SET profile_json=json_remove(profile_json,'$.DerivedAttributePercentages');");
        Require(ReadRates(path) is null, "The legacy JSON fixture did not omit the rate field.");
        var legacyRestored = reopened.Recalculate(account, character.Id);
        Require(legacyRestored.AttributesChanged && ReadRates(path) == permanentRates &&
            legacyRestored.Capability!.SourceCache == current.Capability!.SourceCache,
            "A legacy null rate snapshot was not persisted when final numeric stats stayed unchanged.");
        current = reopened.Recalculate(account, character.Id);
        Require(!current.AttributesChanged && current.Profile.DerivedAttributePercentages == permanentRates,
            "The cleared active rate snapshot was not stable after a repeat rebuild.");
        var worn = reopened.CommitOrdinary(account, character.Id, current.Capability!, new ZeroRandom());
        Require(worn.DurabilityChanged && worn.After.Items.Single().Durability == 1 &&
            worn.Profile.EquipmentAttributeBaseline == baseline,
            "The non-axe durability transaction lost captured baseline metadata.");
        var broken = reopened.CommitSkillHit(account, character.Id, worn.Capability!, new ZeroRandom(), null, 8);
        Require(broken.After.Items.Single().Durability == 0 &&
            broken.Capability is { ActionId: 1020, FinalMagicDamage: 190 } &&
            broken.Profile.EquipmentAttributeBaseline == baseline &&
            !broken.Capability.MeetsSkillWeapon(8, 1),
            "Non-axe first-hit wear did not atomically remove source weapon contributions.");
        Require(Scalar(path, "SELECT json_extract(profile_json,'$.FutureWeaponField') FROM character_progress;") == 73 &&
            Scalar(path, "SELECT balance FROM character_currency_balances WHERE ledger_kind=0 AND currency_key=1;") == 23,
            "A captured baseline save replaced unknown profile/currency fields.");
        Execute(path, "UPDATE character_progress SET profile_json=json_set(profile_json,'$.EquipmentAttributeBaseline.Provenance','Different source with unchanged final values');");
        try
        {
            reopened.ValidateOrdinary(account, character.Id, broken.Capability!);
            throw new InvalidOperationException("A changed core source accepted a stale weapon receipt.");
        }
        catch (InvalidDataException)
        {
            Require(inventory.Get(account, character.Id).Items.Single().Durability == 0,
                "A rejected stale core source changed weapon wear.");
        }
        directory.Complete();
        return Task.CompletedTask;
    }

    private sealed class CountingRandom : ICandidateOrdinaryMeleeRandom
    {
        internal int Calls { get; private set; }
        public int Next(int exclusiveMaximum) { Calls++; return 0; }
    }

    private sealed class ZeroRandom : ICandidateOrdinaryMeleeRandom
    {
        public int Next(int exclusiveMaximum) => 0;
    }

    private static void Execute(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static WeaponAttributePercentages? ReadRates(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT profile_json FROM character_profile_snapshots;";
        return JsonSerializer.Deserialize<CharacterInitialProfile>((string)command.ExecuteScalar()!)!
            .DerivedAttributePercentages;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
