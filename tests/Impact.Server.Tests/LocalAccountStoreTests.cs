using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Server.Persistence;
using Microsoft.Data.Sqlite;

internal static class LocalAccountStoreTests
{
    internal static async Task Run()
    {
        TestValidationAndPersistence();
        TestLegacyMigrationAndOwnership();
        await TestConcurrentRegistration();
    }

    private static void TestValidationAndPersistence()
    {
        var fixture = new Fixture();
        fixture.Store.Initialize();
        Require(fixture.Scalar("PRAGMA user_version;") == CharacterStore.SchemaVersion, "Local credential schema was not initialized.");
        var untouched = fixture.State();
        foreach (var account in new[] { "", " ", "User Name", "_User", "User-1", "中文账号", "a';DROP TABLE accounts;--", "User\0", new string('a', 33), null! })
        {
            Require(fixture.Store.Register(account, "ValidPassword8").Status == AccountRegistrationStatus.InvalidAccount,
                "Invalid account was registered.");
            Require(fixture.Store.Authenticate(account, "ValidPassword8").Status == AccountLoginStatus.InvalidAccount,
                "Invalid account passed authentication validation.");
        }
        foreach (var invalidPassword in new[] { "", "1234567", new string('p', 129), "Valid\0Password8", "Valid\nPassword8", "Valid\u007fPassword8", "Valid\uD800Password8", "Valid\uDC00Password8", null! })
        {
            Require(fixture.Store.Register("ValidUser", invalidPassword).Status == AccountRegistrationStatus.InvalidPassword,
                "Invalid password was registered.");
            Require(fixture.Store.Authenticate("ValidUser", invalidPassword).Status == AccountLoginStatus.InvalidPassword,
                "Invalid password passed authentication validation.");
        }
        Require(fixture.Store.Authenticate("Unknown", "ValidPassword8").Status == AccountLoginStatus.InvalidCredentials,
            "Unknown login did not return a credential failure.");
        Require(fixture.State() == untouched, "Validation or unknown authentication created an account.");

        const string password = " a';DROP TABLE accounts;--中文😀 ";
        var first = fixture.Store.Register("CaseUser", password);
        var second = fixture.Store.Register("caseUser", password);
        Require(first.Status == AccountRegistrationStatus.Success && first.AccountId is > 0 && !first.ExistingAccount &&
            second.Status == AccountRegistrationStatus.Success && second.AccountId != first.AccountId && !second.ExistingAccount,
            "Case-sensitive accounts were merged or marked as legacy accounts.");
        var expectedLogin = "local-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("CaseUser")))[..16];
        Require(LocalAccountStore.LegacyLogin("test") == "local-9F86D081884C7D65" &&
            LocalAccountStore.LegacyLogin("CaseUser") == expectedLogin &&
            fixture.AccountLogin(first.AccountId!.Value) == expectedLogin,
            "Registration changed the previous account ownership mapping.");

        var credential1 = fixture.Credential("CaseUser");
        var credential2 = fixture.Credential("caseUser");
        Require(credential1.Salt.Length == 16 && credential1.Hash.Length == 32 &&
            credential1.Iterations == 600_000 && credential1.Scheme == "PBKDF2-SHA256" && credential1.CreatedUtc.Length > 0,
            "Password derivation parameters were not persisted correctly.");
        Require(!credential1.Salt.SequenceEqual(credential2.Salt) && !credential1.Hash.SequenceEqual(credential2.Hash),
            "Equal passwords reused a salt or password hash.");
        var independentlyDerived = Rfc2898DeriveBytes.Pbkdf2(password, credential1.Salt,
            600_000, HashAlgorithmName.SHA256, 32);
        Require(independentlyDerived.SequenceEqual(credential1.Hash) &&
            !Encoding.UTF8.GetBytes(password).SequenceEqual(credential1.Hash),
            "The stored credential is not the specified salted derivation.");
        var beforeDuplicate = fixture.State();
        Require(fixture.Store.Register("CaseUser", "ReplacementPassword9").Status == AccountRegistrationStatus.DuplicateAccount &&
            fixture.State() == beforeDuplicate, "Duplicate registration changed credentials or account data.");

        var reopened = new LocalAccountStore(fixture.Path);
        reopened.Initialize();
        Require(reopened.Authenticate("CaseUser", password) == new AccountLoginResult(AccountLoginStatus.Success, first.AccountId) &&
            reopened.Authenticate("caseUser", password) == new AccountLoginResult(AccountLoginStatus.Success, second.AccountId),
            "Reopening lost case-sensitive authentication or its owner ID.");
        foreach (var wrong in new[] { password.Trim(), "ReplacementPassword9", "IncorrectPassword8" })
            Require(reopened.Authenticate("CaseUser", wrong) == new AccountLoginResult(AccountLoginStatus.InvalidCredentials),
                "Incorrect or trimmed password authenticated.");
        Require(reopened.Authenticate("CASEUSER", password).Status == AccountLoginStatus.InvalidCredentials &&
            fixture.State() == beforeDuplicate, "Authentication changed state or treated account names as case-insensitive.");
        Require(fixture.Store.Register("A", "12345678").Status == AccountRegistrationStatus.Success &&
            fixture.Store.Register(new string('Z', 32), new string('x', 128)).Status == AccountRegistrationStatus.Success,
            "Account or password length boundaries were rejected.");

        // Unsupported persisted derivation parameters must fail without unbounded key work.
        fixture.Sql("UPDATE local_account_credentials SET password_iterations=2147483648 WHERE login_name='CaseUser';");
        Require(reopened.Authenticate("CaseUser", password).Status == AccountLoginStatus.InvalidCredentials,
            "Untrusted iteration parameters were accepted.");
        fixture.Sql("UPDATE local_account_credentials SET password_iterations=600000,password_scheme='Unknown' WHERE login_name='CaseUser';");
        Require(reopened.Authenticate("CaseUser", password).Status == AccountLoginStatus.InvalidCredentials,
            "An unsupported persisted scheme was accepted.");
    }

    private static void TestLegacyMigrationAndOwnership()
    {
        var fixture = new Fixture();
        var characters = new CharacterStore(fixture.Path);
        characters.Initialize();
        var account = characters.GetOrCreateLocalAccount(LocalAccountStore.LegacyLogin("LegacyUser"));
        var character = characters.Create(account, 0, "旧角色保留", 4, [1, 2, 3, 4]);
        using (var connection = fixture.Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO character_progress VALUES($character,'{"CurrentHp":321,"FutureField":7}');
                INSERT INTO inventory_containers VALUES($character,0,8,0,0);
                INSERT INTO inventory_items(character_id,container_id,slot,template_id,quantity,durability,bind_flags,field58)
                    VALUES($character,0,2,13377,3,12,1,19);
                INSERT INTO inventory_initialization(character_id,profile_key) VALUES($character,'legacy-initialized');
                INSERT INTO item_mall_wallets VALUES($account,1234,5678);
                INSERT INTO item_mall_orders(account_id,catalog_version,category,position,template_id,quantity,total_price)
                    VALUES($account,1,0,0,13377,1,50);
                INSERT INTO character_quests VALUES($character,7,1,2);
                INSERT INTO character_item_cooldowns VALUES($character,7,100000);
                INSERT INTO character_item_recoveries(character_id,source_template_id,effect_id,hp_per_tick,remaining_ticks,tick_interval_ms,next_tick_utc_ms)
                    VALUES($character,13377,35001,50,10,1000,200000);
                DROP TABLE local_account_credentials;
                PRAGMA user_version=5;
                """;
            command.Parameters.AddWithValue("$account", account);
            command.Parameters.AddWithValue("$character", character.Id);
            command.ExecuteNonQuery();
        }
        var preserved = fixture.BusinessState();
        using (var connection = fixture.Open()) MigrationTestSupport.RemoveModulesAfterVersion6(connection);
        fixture.Store.Initialize();
        Require(fixture.Scalar("PRAGMA user_version;") == CharacterStore.SchemaVersion && fixture.BusinessState() == preserved,
            "Schema 5 migration modified existing business records.");
        Require(fixture.Store.Authenticate("LegacyUser", "UnclaimedPassword8") == new AccountLoginResult(AccountLoginStatus.PasswordNotSet) &&
            fixture.Store.Authenticate("AbsentUser", "UnclaimedPassword8") == new AccountLoginResult(AccountLoginStatus.InvalidCredentials) &&
            fixture.Scalar("SELECT count(*) FROM local_account_credentials;") == 0,
            "A legacy login implicitly set a password or an unknown account authenticated.");
        var claimed = fixture.Store.Register("LegacyUser", "NewLocalPassword8");
        Require(claimed == new AccountRegistrationResult(AccountRegistrationStatus.Success, account, true) &&
            fixture.BusinessState() == preserved, "Legacy registration changed the account ID or its owned records.");
        fixture.Store.Initialize();
        var reopened = new LocalAccountStore(fixture.Path);
        Require(reopened.Authenticate("LegacyUser", "NewLocalPassword8") == new AccountLoginResult(AccountLoginStatus.Success, account),
            "Claimed legacy credentials were not durable.");
        var retainedCharacter = new CharacterStore(fixture.Path).List(account).Single();
        Require(retainedCharacter.Id == character.Id && retainedCharacter.Name == character.Name &&
            retainedCharacter.Appearance.SequenceEqual(character.Appearance) && fixture.BusinessState() == preserved,
            "Legacy authentication lost character ownership or existing state.");
        Require(fixture.Scalar("SELECT count(*) FROM pragma_foreign_key_check;") == 0,
            "Credentials migration introduced an ownership reference error.");
    }

    private static async Task TestConcurrentRegistration()
    {
        var fixture = new Fixture();
        fixture.Store.Initialize();
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => Task.Run(() =>
            (index, Result: new LocalAccountStore(fixture.Path).Register("ConcurrentUser", $"ConcurrentPassword{index}")))));
        var winner = outcomes.Single(outcome => outcome.Result.Status == AccountRegistrationStatus.Success);
        Require(outcomes.Count(outcome => outcome.Result.Status == AccountRegistrationStatus.DuplicateAccount) == 3 &&
            fixture.Scalar("SELECT count(*) FROM accounts;") == 1 &&
            fixture.Scalar("SELECT count(*) FROM local_account_credentials;") == 1,
            "Concurrent registration created multiple accounts or returned an inconsistent duplicate result.");
        foreach (var outcome in outcomes)
        {
            var login = new LocalAccountStore(fixture.Path).Authenticate("ConcurrentUser", $"ConcurrentPassword{outcome.index}");
            Require(login == (outcome.index == winner.index
                ? new AccountLoginResult(AccountLoginStatus.Success, winner.Result.AccountId)
                : new AccountLoginResult(AccountLoginStatus.InvalidCredentials)),
                "A losing concurrent registration replaced the winning password.");
        }
    }

    private sealed record CredentialState(byte[] Salt, byte[] Hash, long Iterations, string Scheme, string CreatedUtc);

    private sealed class Fixture
    {
        internal string Path { get; }
        internal LocalAccountStore Store { get; }

        internal Fixture()
        {
            var directory = System.IO.Path.Combine(Directory.GetCurrentDirectory(), "work", "tmp", "tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Path = System.IO.Path.Combine(directory, "local-accounts.db");
            Store = new LocalAccountStore(Path);
        }

        internal SqliteConnection Open()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, ForeignKeys = true }.ToString());
            connection.Open();
            return connection;
        }

        internal CredentialState Credential(string name)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT password_salt,password_hash,password_iterations,password_scheme,created_utc FROM local_account_credentials WHERE login_name=$name;";
            command.Parameters.AddWithValue("$name", name);
            using var reader = command.ExecuteReader();
            Require(reader.Read(), "Registered credential is missing.");
            return new((byte[])reader[0], (byte[])reader[1], reader.GetInt64(2), reader.GetString(3), reader.GetString(4));
        }

        internal string AccountLogin(long accountId)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT login FROM accounts WHERE id=$id;";
            command.Parameters.AddWithValue("$id", accountId);
            return (string)command.ExecuteScalar()!;
        }

        internal long Scalar(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return (long)command.ExecuteScalar()!;
        }

        internal void Sql(string sql)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        internal string BusinessState() => Snapshot("accounts", "characters", "character_progress", "inventory_containers",
            "inventory_items", "inventory_initialization", "item_mall_wallets", "item_mall_orders", "character_quests",
            "character_item_cooldowns", "character_item_recoveries");

        internal string State() => BusinessState() + Snapshot("local_account_credentials");

        private string Snapshot(params string[] tables)
        {
            using var connection = Open();
            var output = new StringBuilder();
            foreach (var table in tables)
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT * FROM {table} ORDER BY rowid;";
                using var reader = command.ExecuteReader();
                output.Append(table).Append(':');
                while (reader.Read())
                {
                    for (var column = 0; column < reader.FieldCount; column++)
                    {
                        var value = reader[column];
                        var encoded = value is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(value) ?? "";
                        output.Append(encoded.Length).Append(':').Append(encoded).Append('|');
                    }
                    output.Append(';');
                }
            }
            return output.ToString();
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
