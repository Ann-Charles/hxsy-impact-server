using System.Security.Cryptography;
using System.Text;
using Impact.Server.Domain;
using Impact.Persistence.Contracts;
using Impact.Service.Contracts;

namespace Impact.Server.Persistence;

public sealed class LocalAccountStore
{
    private const int PasswordIterations = 600_000;
    private const int PasswordSaltBytes = 16;
    private const int PasswordHashBytes = 32;
    private const string PasswordScheme = "PBKDF2-SHA256";

    public BusinessDatabaseTarget DatabasePath { get; }

    public LocalAccountStore(BusinessDatabaseTarget databasePath) => DatabasePath = databasePath;

    public void Initialize()
    {
        if (!DatabasePath.IsArchive) BusinessDatabase.Initialize(DatabasePath);
    }

    // Keep existing character ownership: LocalServer previously used this exact mapping.
    public static string LegacyLogin(string account) =>
        "local-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account)))[..16];

    public AccountRegistrationResult Register(string account, string password)
    {
        if (!ValidAccount(account)) return new(AccountRegistrationStatus.InvalidAccount);
        if (!ValidPassword(password)) return new(AccountRegistrationStatus.InvalidPassword);
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<AccountRegistrationResult>(ArchiveBusinessOperation.AccountRegister, new { account, password });

        // Expensive preparation happens before acquiring SQLite's write transaction.
        var salt = RandomNumberGenerator.GetBytes(PasswordSaltBytes);
        var hash = HashPassword(password, salt, PasswordIterations);
        try
        {
            using var connection = BusinessDatabase.Open(DatabasePath);
            using var transaction = connection.BeginTransaction();
            if (FindCredentialAccount(connection, transaction, account) is not null)
                return new(AccountRegistrationStatus.DuplicateAccount);

            var legacyLogin = LegacyLogin(account);
            var accountId = FindLegacyAccount(connection, transaction, legacyLogin);
            var existingAccount = accountId is not null;
            if (accountId is null)
            {
                using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = "INSERT INTO accounts(login) VALUES(@login) RETURNING id;";
                insert.Parameters.AddWithValue("@login", legacyLogin);
                accountId = (long)insert.ExecuteScalar()!;
            }
            else if (HasCredentials(connection, transaction, accountId.Value))
            {
                // A legacy digest collision must never replace another login's password.
                return new(AccountRegistrationStatus.DuplicateAccount);
            }

            using var credential = connection.CreateCommand();
            credential.Transaction = transaction;
            credential.CommandText = """
                INSERT INTO local_account_credentials
                    (account_id,login_name,password_hash,password_salt,password_iterations,password_scheme)
                VALUES(@account,@name,@hash,@salt,@iterations,@scheme);
                """;
            credential.Parameters.AddWithValue("@account", accountId.Value);
            credential.Parameters.AddWithValue("@name", account);
            credential.Parameters.AddWithValue("@hash", hash);
            credential.Parameters.AddWithValue("@salt", salt);
            credential.Parameters.AddWithValue("@iterations", PasswordIterations);
            credential.Parameters.AddWithValue("@scheme", PasswordScheme);
            credential.ExecuteNonQuery();
            transaction.Commit();
            return new(AccountRegistrationStatus.Success, accountId, existingAccount);
        }
        catch (Exception error) when (StorageFailure.IsUnique(error))
        { return new(AccountRegistrationStatus.DuplicateAccount); }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
        }
    }

    public AccountLoginResult Authenticate(string account, string password)
    {
        if (!ValidAccount(account)) return new(AccountLoginStatus.InvalidAccount);
        if (!ValidPassword(password)) return new(AccountLoginStatus.InvalidPassword);
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<AccountLoginResult>(ArchiveBusinessOperation.AccountAuthenticate, new { account, password });

        long accountId;
        byte[] salt;
        byte[] expectedHash;
        int iterations;
        string scheme;
        // Read all verification material and release the reader before deriving the key.
        using (var connection = BusinessDatabase.Open(DatabasePath))
        {
            using var select = connection.CreateCommand();
            select.CommandText = """
                SELECT account_id,password_salt,password_hash,password_iterations,password_scheme
                FROM local_account_credentials WHERE login_name=@name;
                """;
            select.Parameters.AddWithValue("@name", account);
            using var reader = select.ExecuteReader();
            if (!reader.Read())
            {
                reader.Close();
                var legacyAccount = FindLegacyAccount(connection, null, LegacyLogin(account));
                return legacyAccount is not null && !HasCredentials(connection, null, legacyAccount.Value)
                    ? new(AccountLoginStatus.PasswordNotSet)
                    : new(AccountLoginStatus.InvalidCredentials);
            }
            accountId = reader.GetInt64(0);
            salt = (byte[])reader[1];
            expectedHash = (byte[])reader[2];
            var storedIterations = reader.GetInt64(3);
            if (storedIterations != PasswordIterations || salt.Length != PasswordSaltBytes || expectedHash.Length != PasswordHashBytes)
                return new(AccountLoginStatus.InvalidCredentials);
            iterations = (int)storedIterations;
            scheme = reader.GetString(4);
        }
        if (scheme != PasswordScheme) return new(AccountLoginStatus.InvalidCredentials);

        var suppliedHash = HashPassword(password, salt, iterations);
        try
        {
            return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash)
                ? new(AccountLoginStatus.Success, accountId)
                : new(AccountLoginStatus.InvalidCredentials);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(suppliedHash);
        }
    }

    public AccountPasswordResetStatus ResetPassword(long accountId, string password)
    {
        if (!ValidPassword(password)) return AccountPasswordResetStatus.InvalidPassword;
        if (accountId <= 0) return AccountPasswordResetStatus.NotFound;
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<AccountPasswordResetStatus>(ArchiveBusinessOperation.AccountResetPassword,
                new { accountId, password }, accountId);
        var salt = RandomNumberGenerator.GetBytes(PasswordSaltBytes);
        var hash = HashPassword(password, salt, PasswordIterations);
        try
        {
            using var connection = BusinessDatabase.Open(DatabasePath);
            using var transaction = connection.BeginTransaction();
            using var exists = connection.CreateCommand();
            exists.Transaction = transaction;
            exists.CommandText = "SELECT EXISTS(SELECT 1 FROM accounts WHERE id=@id);";
            exists.Parameters.AddWithValue("@id", accountId);
            if ((long)exists.ExecuteScalar()! == 0) return AccountPasswordResetStatus.NotFound;
            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE local_account_credentials SET password_hash=@hash,password_salt=@salt,
                    password_iterations=@iterations,password_scheme=@scheme WHERE account_id=@id;
                """;
            update.Parameters.AddWithValue("@id", accountId);
            update.Parameters.AddWithValue("@hash", hash);
            update.Parameters.AddWithValue("@salt", salt);
            update.Parameters.AddWithValue("@iterations", PasswordIterations);
            update.Parameters.AddWithValue("@scheme", PasswordScheme);
            if (update.ExecuteNonQuery() != 1) return AccountPasswordResetStatus.PasswordNotSet;
            transaction.Commit();
            return AccountPasswordResetStatus.Success;
        }
        finally { CryptographicOperations.ZeroMemory(hash); }
    }

    private static byte[] HashPassword(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, PasswordHashBytes);

    private static bool ValidAccount(string? account) => AccountCredentialPolicy.ValidAccount(account);

    private static bool ValidPassword(string? password)
    {
        return AccountCredentialPolicy.ValidPassword(password);
    }

    private static long? FindCredentialAccount(BusinessConnection connection, BusinessTransaction? transaction, string account)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT account_id FROM local_account_credentials WHERE login_name=@name;";
        command.Parameters.AddWithValue("@name", account);
        return command.ExecuteScalar() is long id ? id : null;
    }

    private static long? FindLegacyAccount(BusinessConnection connection, BusinessTransaction? transaction, string login)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id FROM accounts WHERE login=@login;";
        command.Parameters.AddWithValue("@login", login);
        return command.ExecuteScalar() is long id ? id : null;
    }

    private static bool HasCredentials(BusinessConnection connection, BusinessTransaction? transaction, long accountId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM local_account_credentials WHERE account_id=@id);";
        command.Parameters.AddWithValue("@id", accountId);
        return (long)command.ExecuteScalar()! != 0;
    }
}
