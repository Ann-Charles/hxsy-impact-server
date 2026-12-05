using System.Text.Json;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class GmManagementTests
{
    internal static Task Run()
    {
        var directory = Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", "gm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); var path = Path.Combine(directory, "business.db");
        var accounts = new LocalAccountStore(path); accounts.Initialize();
        var first = accounts.Register("GmAlice", "SyntheticPassword1").AccountId!.Value;
        var other = accounts.Register("GmBob", "SyntheticPassword2").AccountId!.Value;
        var characters = new CharacterStore(path);
        var c1 = characters.Create(first, 0, "测试角色甲", 4, []);
        var c2 = characters.Create(other, 0, "测试角色乙", 4, []);
        var legacy = characters.GetOrCreateLocalAccount("legacy-test");
        var empty = characters.Create(legacy, 0, "未初始化", 4, []);
        var progress = new CharacterProgressStore(path); var profile = progress.GetOrCreate(c1);
        var inventory = new InventoryStore(path, id => new ItemDefinition(id, 99, 100, null, null, "Test"));
        _ = inventory.EnsureInitial(first, c1.Id, "synthetic", [new(100, 10, InventoryContainerKind.Bag, 0)], [new(100, 0, 101, 2)]);
        var gm = new GmManagementStore(path);
        var before = Snapshot(path);
        Require(gm.Accounts().Total == 3 && gm.Accounts("gmalice").Items.Single().AccountId == first.ToString(), "Account query differs.");
        Require(gm.Accounts("测试角色甲").Items.Single().AccountId == first.ToString(), "Character-name account search lost ownership.");
        Require(gm.Accounts("%';DROP TABLE accounts;--").Total == 0 && gm.Characters("%_").Total == 0, "Search was not literal/parameterized.");
        Require(gm.Accounts("", 500, 2).Page == 2 && gm.Accounts("", 500, 2).Items.Count == 1, "Pagination not clamped.");
        Require(gm.Characters(accountId: first).Items.Single().CharacterId == c1.Id.ToString(), "Account filter crossed character ownership.");
        Require(gm.Characters("测试角色乙").Items.Single().AccountId == other.ToString(), "Character search failed.");
        Require(gm.Characters("missing", page: 999).Page == 1 && gm.Characters("missing").Total == 0, "Empty page invalid.");
        var detail = gm.Character(c1.Id)!;
        Require(detail.Profile == profile || JsonSerializer.Serialize(detail.Profile) == JsonSerializer.Serialize(profile), "Stored profile differs.");
        Require(detail.Items.Single().Quantity == 2 && detail.Containers.Single().Capacity == 10, "Inventory details lost state.");
        Require(gm.Character(empty.Id) is { Profile: null, Items.Count: 0, Containers.Count: 0 } && gm.Character(long.MaxValue) is null,
            "Query created a profile or initial inventory / fabricated missing character.");
        Require(Snapshot(path) == before, "GM query changed business data.");
        Require(!JsonSerializer.Serialize(gm.Accounts()).Contains("password_hash", StringComparison.OrdinalIgnoreCase), "Credential material exposed.");
        foreach (var bad in new[] { "short", "With\nControl8", new string('x', 129), null! })
            Require(accounts.ResetPassword(first, bad) == AccountPasswordResetStatus.InvalidPassword, "Invalid reset password accepted.");
        Require(accounts.ResetPassword(long.MaxValue, "ValidSynthetic8") == AccountPasswordResetStatus.NotFound, "Unknown reset created account.");
        Require(accounts.ResetPassword(legacy, "ValidSynthetic8") == AccountPasswordResetStatus.PasswordNotSet, "Legacy ownership silently adopted.");
        Require(Snapshot(path) == before, "Rejected reset mutated business state.");
        Require(accounts.ResetPassword(first, "ChangedSynthetic8") == AccountPasswordResetStatus.Success, "Valid password reset failed.");
        Require(accounts.Authenticate("GmAlice", "SyntheticPassword1").Status == AccountLoginStatus.InvalidCredentials &&
            accounts.Authenticate("GmAlice", "ChangedSynthetic8").AccountId == first &&
            accounts.Authenticate("GmBob", "SyntheticPassword2").AccountId == other, "Reset failed isolation or authentication.");
        Require(Snapshot(path, false) == SnapshotWithoutCredentials(before), "Reset changed character or other business data.");
        foreach (var invalid in new Action[] { () => gm.Accounts(new string('x', 101)), () => gm.Characters(page: 0), () => gm.Characters(accountId: 0), () => gm.Character(0), () => gm.Accounts(pageSize: 101) })
        {
            try { invalid(); throw new InvalidOperationException("Invalid GM query accepted."); } catch (ArgumentException) { }
        }
        var absent = Path.Combine(directory, "absent.db");
        try { _ = new GmManagementStore(absent).Accounts(); throw new InvalidOperationException("Missing DB read accepted."); } catch (SqliteException) { }
        Require(!File.Exists(absent), "Read-only GM created a new database.");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
        {
            connection.Open(); using var command = connection.CreateCommand();
            command.CommandText = """
                ALTER TABLE inventory_items DROP COLUMN strength_level;
                ALTER TABLE inventory_items DROP COLUMN strength_potential;
                ALTER TABLE inventory_items DROP COLUMN strength_multiplier;
                PRAGMA user_version=6;
                """;
            command.ExecuteNonQuery();
        }
        Require(gm.Accounts().Total == 3 && gm.Character(c1.Id)!.Items.Single().Quantity == 2,
            "Schema6 reads require strengthening columns or silently migrate the database.");
        return Task.CompletedTask;
    }

    private static string Snapshot(string path, bool credentials = true)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ToString()); connection.Open();
        var rows = new List<string>();
        foreach (var table in new[] { "accounts", "characters", "character_progress", "inventory_containers", "inventory_items", "inventory_initialization", "local_account_credentials" })
        {
            if (!credentials && table == "local_account_credentials") continue;
            using var command = connection.CreateCommand(); command.CommandText = $"SELECT * FROM {table} ORDER BY rowid;";
            using var reader = command.ExecuteReader(); var values = new List<object?[]>();
            while (reader.Read()) { var row = new object[reader.FieldCount]; reader.GetValues(row); values.Add(row); }
            rows.Add(table + ":" + JsonSerializer.Serialize(values));
        }
        return string.Join('\n', rows);
    }
    private static string SnapshotWithoutCredentials(string snapshot) => string.Join('\n', snapshot.Split('\n').Where(l => !l.StartsWith("local_account_credentials:", StringComparison.Ordinal)));
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
