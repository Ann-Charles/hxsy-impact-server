using Impact.Server.Domain;
using Impact.Persistence.Contracts;

namespace Impact.Server.Persistence;

public sealed record Character(long Id, long AccountId, int Slot, string Name, int ClassId, byte[] Appearance);

public sealed class CharacterStore
{
    public static int SchemaVersion => BusinessDatabase.SchemaVersion;
    public BusinessDatabaseTarget DatabasePath { get; }

    public CharacterStore(BusinessDatabaseTarget databasePath)
    {
        DatabasePath = databasePath;
    }

    public void Initialize() => BusinessDatabase.Initialize(DatabasePath);

    public long GetOrCreateLocalAccount(string login)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        if (login.Length > 64)
            throw new ArgumentOutOfRangeException(nameof(login));
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<long>(ArchiveBusinessOperation.LocalAccount, new { login });
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT INTO accounts(login) VALUES(@login) ON CONFLICT(login) DO NOTHING;";
        insert.Parameters.AddWithValue("@login", login);
        insert.ExecuteNonQuery();
        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT id FROM accounts WHERE login=@login;";
        select.Parameters.AddWithValue("@login", login);
        var id = (long)select.ExecuteScalar()!;
        transaction.Commit();
        return id;
    }

    public Character Create(long accountId, int slot, string name, int classId, byte[] appearance)
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<Character>(ArchiveBusinessOperation.CharacterCreate, new { slot, name, classId, appearance }, accountId);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var character = Create(connection, transaction, accountId, slot, name, classId, appearance);
        transaction.Commit();
        return character;
    }

    internal static Character Create(BusinessConnection connection, BusinessTransaction transaction,
        long accountId, int slot, string name, int classId, byte[] appearance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 16 || slot is < 0 or >= CharacterSlotPolicy.MaximumCharacters || classId < 0 || appearance.Length > 4096)
            throw new ArgumentOutOfRangeException(nameof(name), "Invalid local character fields.");
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO characters(account_id,slot,name,class_id,appearance)
            VALUES(@account,@slot,@name,@class,@appearance) RETURNING id;
            """;
        command.Parameters.AddWithValue("@account", accountId);
        command.Parameters.AddWithValue("@slot", slot);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@class", classId);
        command.Parameters.AddWithValue("@appearance", appearance);
        return new Character((long)command.ExecuteScalar()!, accountId, slot, name, classId, appearance.ToArray());
    }

    public IReadOnlyList<Character> List(long accountId)
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<Character[]>(ArchiveBusinessOperation.CharacterList, new { }, accountId);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id,slot,name,class_id,appearance FROM characters WHERE account_id=@account ORDER BY slot;";
        command.Parameters.AddWithValue("@account", accountId);
        using var reader = command.ExecuteReader();
        var result = new List<Character>();
        while (reader.Read())
            result.Add(new Character(reader.GetInt64(0), accountId, reader.GetInt32(1), reader.GetString(2),
                reader.GetInt32(3), (byte[])reader[4]));
        return result;
    }

    public bool NameExists(string name)
    {
        if (DatabasePath.Archive is { } archive)
            return archive.Invoke<bool>(ArchiveBusinessOperation.CharacterNameExists, new { name });
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM characters WHERE name=@name);";
        command.Parameters.AddWithValue("@name", name);
        return (long)command.ExecuteScalar()! != 0;
    }

    private BusinessConnection Open() => BusinessDatabase.Open(DatabasePath);
}
